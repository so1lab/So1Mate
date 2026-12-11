# Windows 桌面感知

宿主管理快照。Unity 使用本地窗口和指针数据，核心从 `CoreEvent.observation` 读取带 UTC 时间的版本 1 摘要。收到旧核心或旧宿主时，调用方允许缺失该字段。对话模型上下文使用相同摘要。

插件在清单声明 `perception.read`，安装时由用户审批。通过现有 JSON-RPC 调用 `perception.snapshot`，无需参数。可用快照提供 `observedUtc`、`monitorCount`、`session`、`petFocus`、`fullscreen`、`power`、`network`。宿主尚未取得数据时返回 `status: unavailable`。系统会话为 `unknown` 时表示尚未收到会话事件。`fullscreen` 基于前台窗口覆盖所在屏幕的几何条件。`network` 表示本机网卡可用性，访问邮箱和模型是否成功以各自的请求结果为准。

当前快照约每半秒更新，显示布局和电源、网络约每两秒更新。管理管道的 `snapshot` 另带各屏物理边界和工作区。桌宠的覆盖窗口目前仍在主屏。插件快照仅提供环境状态，不含窗口标题、鼠标坐标、输入空闲时长或桌面内容。

实施顺序为桌面状态和互动、图标与媒体等扩展、需要目标和授权范围的 UI Automation、通知及窗口捕获。订阅和内容捕获将在相应来源接入时定义。

## 媒体、设备和文件变化

在管理页「能力」启用对应感知后，核心快照提供 `playback`、`track`、`artist`、`audio` 和 `audioOutput`。音乐源来自 Windows 当前媒体会话。文件夹监听复用宿主的目录授权，随本次运行启停，并在撤回或更换目录时终止。`folderWatching` 和 `folderChanges` 表示监听状态和本次收到的文件系统事件数量，多条事件可能来自同一个文件；它们不代表导出已完成。拖到管理页投递区的文件先进入聊天草稿，发送时才进入该轮对话。
