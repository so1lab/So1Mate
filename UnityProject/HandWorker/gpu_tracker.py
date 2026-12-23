"""Hybrid MediaPipe tracker. Native detectors reacquire, DirectML tracks landmarks."""
from types import SimpleNamespace as Record
import math
import numpy as np
import cv2


def _session(path):
    import onnxruntime as ort
    if 'DmlExecutionProvider' not in ort.get_available_providers():
        raise RuntimeError('No DirectML')
    opt = ort.SessionOptions()
    opt.enable_mem_pattern = False
    opt.execution_mode = ort.ExecutionMode.ORT_SEQUENTIAL
    opt.intra_op_num_threads = 1
    opt.add_session_config_entry('session.disable_cpu_ep_fallback', '1')
    session = ort.InferenceSession(str(path), sess_options=opt, providers=['DmlExecutionProvider'])
    session.disable_fallback()
    if session.get_providers()[0] != 'DmlExecutionProvider':
        raise RuntimeError('DirectML unavailable')
    return session


def _crop(image, center, size, angle, pixels):
    # Pixel-space affine basis shared by image sampling and reprojection.
    c,s = math.cos(angle),math.sin(angle)
    basis = np.array([[c,-s],[s,c]], np.float32) * (size/pixels)
    origin = center - basis.sum(axis=1)*(pixels/2)
    affine = np.column_stack((basis,origin))
    tile = cv2.warpAffine(image, affine, (pixels,pixels), flags=cv2.INTER_LINEAR|cv2.WARP_INVERSE_MAP)
    return cv2.dnn.blobFromImage(tile,1/255), basis, origin


def _axis(v):
    return math.atan2(float(v[0]),float(-v[1]))


def _hand_roi(p):
    a = _axis((p[5]+2*p[9]+p[13])/4-p[0])
    c,s = math.cos(a),math.sin(a)
    rot = np.array([[c,-s],[s,c]])
    local = p[[0,1,2,3,5,6,9,10,13,14,17,18]] @ rot
    lo,hi = local.min(0),local.max(0)
    center = (lo+hi)/2
    center[1] -= .1*(hi-lo)[1]
    return center @ rot.T, 2*max(hi-lo), a


class Tracker:
    def __init__(self, root):
        self.root = root
        self.models = {}
        self.scans = 0
        self.no_palm_until = 0
        self.failed = set()
        self.counts = {'hand':0,'pose':0}
        self.reset()

    def reset(self):
        self.rois = []
        self.body = None
        self.next_hand = self.next_pose = 0
        self.last_hand = self.last_pose = -1
        self.no_palm_until = 0

    def run(self, kind, data):
        if kind not in self.models:
            self.models[kind] = _session(self.root/(kind+'.onnx' if kind=='palm_scores' else kind+'_landmarks.onnx'))
        sess = self.models[kind]
        result = sess.run(None,{sess.get_inputs()[0].name:data})
        self.counts['hand' if kind=='palm_scores' else kind] += 1
        return result

    def disable(self, kind, exc):
        self.models.pop(kind,None)
        self.failed.add(kind)
        import sys
        print(kind+' DirectML unavailable: '+type(exc).__name__,file=sys.stderr,flush=True)

    def status(self, mirror):
        kinds = ('hand','pose') if mirror else ('hand',)
        return '/'.join('cpu' if k in self.failed else 'gpu' if self.counts[k] else 'wait' for k in kinds)

    def hands(self, detector, image, stamp, minimum):
        if 'hand' not in self.failed:
            try:
                if not self.rois:
                    rgb=image.numpy_view()
                    tile,_,_=_crop(rgb,np.array([image.width,image.height])*.5,
                                   max(image.width,image.height),0,192)
                    self.scans+=1
                    # Only skip the native search when even a weak palm is absent.
                    # Regular full scans cover small hands, padding and low light.
                    if self.run('palm_scores',tile)[0].max() < -1.5 and stamp<self.no_palm_until:
                        return Record(hand_landmarks=[],hand_world_landmarks=[],handedness=[])
                    self.no_palm_until=stamp+380
                if self.rois and stamp<self.next_hand and 0<stamp-self.last_hand<160:
                    result = self._hands(image.numpy_view(),minimum)
                    if result:
                        self.last_hand=stamp
                        return result
            except Exception as exc:
                self.disable('hand',exc)
        result = detector.detect_for_video(image,stamp)
        self.rois = []
        if 'hand' not in self.failed:
            for pts,side in zip(result.hand_landmarks,result.handedness):
                points = np.array([(p.x*image.width,p.y*image.height) for p in pts])
                self.rois.append((_hand_roi(points),side))
        self.last_hand=stamp
        self.next_hand=stamp+ (240 if len(self.rois)==1 else 400)
        return result

    def _hands(self, rgb, minimum):
        h,w = rgb.shape[:2]
        hands,world,sides,rois = [],[],[],[]
        for (center,size,angle),side in self.rois:
            if not 30<size<2*max(w,h):
                return
            data,basis,origin = _crop(rgb,center,size,angle,224)
            raw,confidence,_,metric = self.run('hand',data)
            if not confidence.item()>=minimum or not np.isfinite(raw).all():
                return
            coords = raw.reshape(-1,3)
            xy = coords[:,:2] @ basis.T + origin
            if rois and np.linalg.norm(xy[0]-rois[0][2])<.18*size:
                return  # overlapping crops may have converged onto the same hand
            roi = _hand_roi(xy)
            if not .58<roi[1]/size<1.6 or np.linalg.norm(roi[0]-center)>.38*size:
                return
            rois.append((roi,side,xy[0]))
            hands.append([Record(x=float(x/w),y=float(y/h),z=float(z*size/(224*.4*w)))
                          for (x,y),z in zip(xy,coords[:,2])])
            world.append([Record(x=float(x),y=float(y),z=float(z)) for x,y,z in metric.reshape(-1,3)])
            sides.append(side)
        self.rois = [(roi,side) for roi,side,_ in rois]
        return Record(hand_landmarks=hands,hand_world_landmarks=world,handedness=sides)

    def pose(self, detector, image, stamp):
        if 'pose' not in self.failed:
            try:
                if self.body is not None and stamp<self.next_pose and 0<stamp-self.last_pose<160:
                    pose = self._pose(image.numpy_view())
                    if pose:
                        self.last_pose=stamp
                        return pose
            except Exception as exc:
                self.disable('pose',exc)
        result = detector.detect_for_video(image,stamp)
        self.body=None
        if not result.pose_landmarks:
            return None
        pts = result.pose_landmarks[0]
        p = np.array([(pt.x*image.width,pt.y*image.height) for pt in pts])
        center = (p[23]+p[24])/2
        vec = p[0]-center
        self.body=(center,3.05*np.linalg.norm(vec),_axis(vec))
        self.last_pose=stamp
        self.next_pose=stamp+530
        return pts

    def _pose(self, rgb):
        h,w=rgb.shape[:2]
        center,size,angle=self.body
        if not .3*h<size<6*h:
            return
        data,basis,origin=_crop(rgb,center,size,angle,256)
        raw,score,heatmap=self.run('pose',data)
        if not score.item()>=.6 or not np.isfinite(raw).all():
            return
        coords=raw.reshape(-1,5)
        # Local heatmap refinement for face, arms and auxiliary tracking points.
        for i in (*range(25),33,34):
            x,y=(coords[i,:2]/4).astype(int)
            l,t=max(0,x-3),max(0,y-3)
            if not 0<=x<64 or not 0<=y<64:
                continue
            patch=heatmap[0,i,t:y+4,l:x+4]
            if patch.max()<0:
                continue
            weights=1/(1+np.exp(-np.clip(patch,-50,50)))
            moments=cv2.moments(weights)
            coords[i,:2]=[(l+moments['m10']/moments['m00'])*4,(t+moments['m01']/moments['m00'])*4]
        xy=coords[:,:2] @ basis.T+origin
        vec=xy[34]-xy[33]
        new_size=2.5*np.linalg.norm(vec)
        if not .6<new_size/size<1.55 or np.linalg.norm(xy[33]-center)>.25*size:
            return
        self.body=(.65*center+.35*xy[33],.65*size+.35*new_size,_axis(vec))
        visible=1/(1+np.exp(-np.clip(coords[:,3],-50,50)))
        return [Record(x=float(x/w),y=float(y/h),z=float(z*size/(256*w)),visibility=float(v))
                for (x,y),z,v in zip(xy[:33],coords[:,2],visible)]
