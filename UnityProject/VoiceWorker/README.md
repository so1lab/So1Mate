# 守一桌伴语音模块 v1

## 构建

在仓库根目录配置本机的 `.so1mate-storage`，运行 `.\UnityProject\VoiceWorker\Setup-Voice.ps1`，再运行 `.\build.ps1`。安装脚本只准备引擎依赖、语音活动检测和许可文件。构建会把工作进程和这些依赖放在 `Windows\Voice` 下。没有准备依赖时仍可构建，仅含 Windows 听写和外部模块接口。

识别模型由用户按需安装，更新程序时不必重新下载。离线包请保持原样。

| 模型 | 获取原包 | 用途 |
| --- | --- | --- |
| X-ASR | [160 ms 中英文带标点版](https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models/sherpa-onnx-x-asr-160ms-streaming-zipformer-transducer-zh-en-punct-int8-2026-06-05.tar.bz2) | 中英混说，自动标点 |
| Zipformer | [小型中文 CTC](https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models/sherpa-onnx-streaming-zipformer-small-ctc-zh-int8-2025-04-01.tar.bz2) | 普通话，较少占用 |

`NativeManager/VoiceModel.cs` 固定了包名、长度、摘要和提取清单。更换版本时需同步发布新版目录信息。安装器只导入清单里的模型数据。Windows 的 curl 和 tar 用于下载和解压，失败时可使用离线导入。内置识别采用 [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx)、[X-ASR](https://github.com/Gilgamesh-J/X-ASR)、[Silero VAD](https://github.com/snakers4/silero-vad) 和 [NAudio](https://github.com/naudio/NAudio)。

## 接入其他引擎

在 `So1Mate.exe` 的同级目录创建 `VoiceEngines\my-engine`。目录名使用 1 到 32 位小写英文字母、数字、下划线或连字符。放入 `VoiceWorker.exe`、空的 `so1mate-voice-v1.txt` 和引擎自己的运行库。重新进入语音交互页后在下拉框选择「外部 · my-engine」。这是一项本机可执行程序接口，拥有当前用户的系统权限，没有沙箱。仅安装可信来源的模块。不要通过模型包分发可执行文件。移除时先换回内置识别，再删除对应模块目录。

每轮听写单独启动一个进程，工作目录为模块目录。生产模式不传命令行参数。在程序标准输入收到 `START` 后才允许打开麦克风。收到 `STOP` 后停止采集并交付最后文字。标准输入关闭或收到 `CANCEL` 时立即释放麦克风并退出。不要往标准输出写日志。

| 标准输出，每条独占一行并刷新 | 含义 |
| --- | --- |
| `READY` | 麦克风准备好，启动限时 8 秒 |
| `LEVEL 45` | 音量 0 到 100，可选 |
| `DRAFT <base64>` | 当前整段 UTF-8 文字转 Base64，覆盖上次预览 |
| `FINAL <base64>` | 最终整段文字，仅一次。外部引擎必须手动发送 |
| `LIMIT <base64>` | 到达上限，保留文字供核对 |
| `SILENT` 或 `MIC` 或 `ERROR reason` | 无有效语音、设备异常或其他失败 |

宿主使用 `SO1MATE_VOICE_DEVICE` 传入 WinMM 设备序号，-1 代表默认麦克风。`SO1MATE_VOICE_HOLD` 等于 1 时等待用户松键，其他情形可根据停顿主动结束。最长 45 秒，收到停止请求后需在 9 秒内交付结果。外部模块自行管理模型目录，不读取桌伴档案。测试时可用独立的 `MORI_TEST_PROFILE` 隔离设置。参考实现见 [内置工作进程](Program.cs) 和 [输入框协议处理](../NativeManager/DesktopInputForm.Voice.cs)。
