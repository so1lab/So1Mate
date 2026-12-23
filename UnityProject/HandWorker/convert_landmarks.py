"""Build-time conversion for the pinned MediaPipe networks only."""
from pathlib import Path
from zipfile import ZipFile
import sys
import tflite as tf
import onnx
import numpy as np
from onnx import helper as h, numpy_helper as nh


def convert(task, name, target):
    with ZipFile(task) as archive:
        model = tf.Model.GetRootAsModel(archive.read(name), 0)
    g = model.Subgraphs(0)
    ops = {v:k for k,v in vars(tf.BuiltinOperator).items() if not k.startswith('_')}
    data, nodes, weights = {}, [], []
    tensor = g.Tensors
    def shape(i):
        return tensor(i).ShapeAsNumpy().tolist()
    def value(i):
        if i not in data:
            dtype = {0:np.float32,1:np.float16,2:np.int32}[tensor(i).Type()]
            buf = model.Buffers(tensor(i).Buffer()).DataAsNumpy()
            data[i] = np.frombuffer(buf, dtype=dtype).reshape(shape(i))
        return data[i]
    def const(a):
        key = 'w'+str(len(weights))
        weights.append(nh.from_array(np.asarray(a), key))
        return key
    def key(i):
        return 'x'+str(i)
    def add(kind, inputs, output, **attrs):
        nodes.append(h.make_node(kind, inputs, [output], **attrs))
    for i in range(g.OperatorsLength()):
        op = g.Operators(i)
        kind = ops[model.OperatorCodes(op.OpcodeIndex()).BuiltinCode()]
        inp = op.InputsAsNumpy()
        j = op.Outputs(0)
        x,y = key(inp[0]),key(j)
        def options(cls):
            obj = cls()
            b = op.BuiltinOptions()
            obj.Init(b.Bytes,b.Pos)
            return obj
        activation = 0
        if kind=='DEQUANTIZE':
            data[j] = value(inp[0]).astype('float32')
            continue
        if kind in ('CONV_2D','DEPTHWISE_CONV_2D','MAX_POOL_2D'):
            pool = kind=='MAX_POOL_2D'
            depth = kind=='DEPTHWISE_CONV_2D'
            opts = options(tf.Pool2DOptions if pool else tf.DepthwiseConv2DOptions if depth else tf.Conv2DOptions)
            strides = [opts.StrideH(),opts.StrideW()]
            activation = opts.FusedActivationFunction()
            if pool:
                kernel = [opts.FilterHeight(),opts.FilterWidth()]
            else:
                assert opts.DilationHFactor()==opts.DilationWFactor()==1
                w = value(inp[1]).transpose((3,0,1,2) if depth else (0,3,1,2))
                kernel = list(w.shape[2:])
            pads = [0,0,0,0]
            if opts.Padding()==tf.Padding.SAME:
                total = [max(0,(b-1)*s+k-a) for a,b,k,s in zip(shape(inp[0])[1:3],shape(j)[1:3],kernel,strides)]
                pads = [v//2 for v in total]+[(v+1)//2 for v in total]
            if pool:
                add('MaxPool',[x],y,kernel_shape=kernel,pads=pads,strides=strides)
            else:
                add('Conv',[x,const(w),const(value(inp[2]))],y,pads=pads,strides=strides,group=w.shape[0] if depth else 1)
        elif kind=='ADD':
            add('Add',[x,key(inp[1])],y)
            activation = options(tf.AddOptions).FusedActivationFunction()
        elif kind=='MEAN':
            assert list(value(inp[1]))==[1,2]
            add('ReduceMean',[x],y,axes=[2,3],keepdims=0)
        elif kind=='LOGISTIC':
            add('Sigmoid',[x],y)
        elif kind=='FULLY_CONNECTED':
            add('Gemm',[x,const(value(inp[1])),const(value(inp[2]))],y,transB=1)
            activation = options(tf.FullyConnectedOptions).FusedActivationFunction()
        elif kind=='PAD':
            add('Pad',[x,const(value(inp[1])[[0,3,1,2]].T.flatten().astype('int64'))],y)
        elif kind=='RESIZE_BILINEAR':
            assert options(tf.ResizeBilinearOptions).HalfPixelCenters()
            add('Resize',[x,'',const(np.array([1,1,2,2],dtype='float32'))],y,mode='linear',coordinate_transformation_mode='half_pixel')
        elif kind=='PRELU':
            add('PRelu',[x,const(value(inp[1]).transpose(2,0,1))],y)
        elif kind=='CONCATENATION':
            add('Concat',[key(k) for k in inp],y,axis=1)
        elif kind=='RESHAPE' and name=='hand_detector.tflite':
            add('Transpose',[x],y+'t',perm=[0,2,3,1])
            add('Reshape',[y+'t',const(np.array(shape(j),dtype='int64'))],y)
        elif kind=='RESHAPE':
            assert shape(inp[0])[1:3]==[1,1]
            add('Flatten',[x],y)
        else:
            raise ValueError(kind)
        if activation:
            nodes[-1].output[0]=y+'a'
            if activation==tf.ActivationFunctionType.RELU6:
                add('Clip',[y+'a',const(np.float32(0)),const(np.float32(6))],y)
            elif activation==tf.ActivationFunctionType.RELU:
                add('Relu',[y+'a'],y)
            else:
                raise ValueError(activation)
    def info(i):
        dims=shape(i)
        if len(dims)==4:
            dims=[dims[k] for k in [0,3,1,2]]
        return h.make_tensor_value_info(key(i),onnx.TensorProto.FLOAT,dims)
    # Body segmentation and metric body coordinates are unused in mirror mode.
    out=list(g.OutputsAsNumpy())
    if name=='hand_detector.tflite':
        out=out[1:]
    if 'pose' in name:
        out=[out[i] for i in [0,1,3]]
    needed=set(map(key,out))
    live=[]
    for node in reversed(nodes):
        if node.output[0] in needed:
            live.append(node)
            needed.update(node.input)
    graph=h.make_graph(live[::-1],name,[info(g.Inputs(0))],list(map(info,out)),[w for w in weights if w.name in needed])
    artifact=h.make_model(graph,opset_imports=[h.make_opsetid('',13)],ir_version=8)
    onnx.checker.check_model(artifact,full_check=True)
    onnx.save(artifact,target)


if __name__=='__main__':
    root=Path(sys.argv[1])
    for part,stem in [('hand','hand_landmarker'),('pose','pose_landmarker_lite')]:
        convert(root/(stem+'.task'),part+'_landmarks_detector.tflite',root/(part+'_landmarks.onnx'))
    convert(root/'hand_landmarker.task','hand_detector.tflite',root/'palm_scores.onnx')
