# 替代核心（Windows 0.8.26）

OfflineExample.cs 是独立的离线协议示例，使用 .NET Framework 标准库。它用固定回复验证路由，记忆保存在自己的文件中。可在公开工程根目录用 PowerShell 编译示例到一个新目录，再构建桌宠。

```powershell
$example = New-Item -ItemType Directory -Force local-core
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
& $compiler /nologo /codepage:65001 /r:System.Web.Extensions.dll ("/out:" + (Join-Path $example.FullName 'So1MateCore.exe')) (Resolve-Path UnityProject/CoreSdk/OfflineExample.cs).Path
if ($LASTEXITCODE) { throw '示例核心编译失败' }
$env:SO1MATE_CORE_BINARY = Join-Path $example.FullName 'So1MateCore.exe'
.\build.ps1
```

也可将自己编译的 So1MateCore.exe 放在公开工程 build.ps1 同级，直接执行脚本。替换已安装的核心前请先退出正在运行的桌宠。

## 离线对话

常驻进程收到 hello 后回复同版本、同 id 的 ready，可附加 selfManagedChat 和 memoryImport 两个布尔值。省略时按 false 处理，兼容 0.8.16 核心。

selfManagedChat 为 true 时，宿主将普通文本交给 --model，即使模型设置未启用或未保存网址、密钥。请求的 profile.provider 为 core，baseUrl 为空。核心返回 ModelWireResult；正文、历史、动作、选项、取消和回执走现有链路。明确的宿主操作命令、相处约定和“陪我聊聊”的选项入口仍保留原路由。

## 对话表演计划

`--model` 的 v1 回复可附加 `reply.performance`。示例把现有候选动作绑到第二句：

```json
{
  "text": "我记住啦。晚点见！",
  "actionId": "gesture.seated-wave",
  "actionIntent": "greet",
  "performance": {
    "version": 1,
    "segments": [
      {"id": "ack", "text": "我记住啦。"},
      {"id": "farewell", "text": "晚点见！"}
    ],
    "actionSegmentId": "farewell"
  }
}
```

每轮最多 12 段，段 ID 在该轮内唯一。各段正文依次拼接应等于 `reply.text`。动作和表情仍从宿主随请求提供的候选中选择。宿主负责呈现段落、校验动作能否执行和处理中断。没有计划字段的核心仍可使用 `actionAnchor` 或常规回话。无效计划也走兼容路径。

宿主管理快照中的 `ChatLine.response` 同一条记录包含 `plan` 和 `effects`。回执由本机播放与能力执行器更新。动作和插件操作分别记录状态，`relatedOperationId` 可引用之前的操作结果。正文和台词段本身只代表计划，实际执行状态以回执为准。

## 自愿迁移

在旧核心下导出 .morimemory，在新核心下预览并选择是否导入。正式档案只在确认后改变。导出文件格式为 mori.portable-memory / version 1，包含 preferences、experiences、relationships。人格 ID、记忆 ID 和 localOnly 跟随记录；正在执行的任务留在目标核心。目标记录优先，重复导入跳过已有项，容量不足时整批拒绝。

支持导入的核心声明 memoryImport=true。宿主在确认时发送单个 --memory 请求，operation 为 import。revision 和 expectedMemories 对应预览时的目标状态。seed 是合并完成的偏好，life 是合并后的经历、关系及目标当前任务。核心须在同一次提交中核对目标状态、写入全部变更并递增 revision，返回完整 MemorySnapshot。冲突须返回 error 并保留旧档案。未声明导入能力的核心仍可参与导出。

仅本地标记约束模型召回。用户手动导出的文件是本地明文档案，导入相当于将这些记录交给所选核心。

新宿主优先加载 `So1MateCore.exe`，缺少时兼容旧文件名 `so1petCore.exe` 和 `MoriCore.exe`。构建时也兼容原环境变量 `MORI_CORE_BINARY`。协议版本与记忆格式沿用 v1。

## 身体请求、相处约定与回执

对话回复可选填 `bodyScope`。用户明确把表现形式交给角色时填 `free`，指定行为时填 `intent` 并提供 `actionIntent`。普通对话可省略。旧核心可以继续使用原有回复格式。其他请求涉及的权限及确认流程仍由宿主管理。

宿主把判断写入响应记录的 `plan.body`。其中 `successCondition` 为达成条件，`requestedTarget` 为目标，`substitution` 可为 `none`、`same_intent` 或 `any_ready`，`basis` 记录来源。直接点名素材按 ID 执行。按行为请求时可以使用同意图坐姿版本。自由邀请可以选择只说话，决定表演且首选版本不可用时可以采用当前可用版本。

`agreements` 表示当前角色有效的约定。每项有 `scope`、`source`、`ends`，限时约定另附剩余秒数，目录任务约定附带任务 ID。角色的身体停止指令和后台任务各有生命周期。模型可从 `recentInteractions` 读取近期结果和中断原因。核对实际表现请读取响应的 `effects`、`actionResult` 和 `bodyReason`。已排队是待执行，已开始和已完成应分别处理。

### 聊天中提到的桌面同伴

宿主把先前交谈中能确定身份的同伴放在 `conversationActor`。其中 `id` 是角色标识，`name` 是同伴资料里的名字，`alias` 是对话里的称呼，`source=previous_dialogue` 表明信息来自先前对话。这个对象与当前人格关联，供核心理解跨轮指代。它不证明对方此刻仍在桌面上。

当用户希望移动到该同伴身边时，核心返回 `bodyRequest=move`、`moveId=move.peer`、`moveDirection=peer` 和 `targetActor=conversationActor.id`。宿主核对桌面、窗口和角色，再从同伴实际显示的区域计算落脚位置。响应的 `movementResult` 依次反映定位、出发和终态。只有 `arrived` 可以用于报告已经抵达。`peerBounds` 记录定位用的屏幕像素矩形，`moveToX/Y` 和 `moveTargetX/Y` 使用宿主布局坐标。当前支持能够唯一匹配的 DSH 桌面同伴。

### 同伴重逢

宿主按当前人格和 DSH 角色 ID 跟踪同伴。短暂隐藏窗口不会结束一次见面；确认离开后，同一角色再次稳定可见，宿主才安排重逢。重逢可在安静、输入或其他交互结束后呈现。接收台词时宿主再次核对身份与窗口，并为这次返回只写入一条 `greet_returning_peer` 回执。

兼容核心可在模型工作进程的 `ModelJob.reunion` 为真时读取 `context` 中的角色风格、对方档案名、自用称呼和上次已确认的主观态度。返回简短台词即可。这是桌面事件，不需要模拟用户发言，也不应把招呼当成一次新的态度写入。模型不可用时宿主用已知称呼打招呼。

## 可选的情绪步态接口

核心在 `hello` 回复中声明 `gaitVersion=1`。宿主已经决定要移动时，每趟发送一次 `kind=gait`。此请求不给核心新增走动权限，也不传聊天原文、屏幕或文件路径。

- `persona`、`avatar` 指明当前角色和外观。顶层 `quiet` 表示需要克制，`distance` 为估算的桌面逻辑距离。
- `gait.scene` 覆盖日常走动 ambient、对话 dialogue、靠近 closer、退开 away、桌面图标 icon、引导 guide、同伴 peer、任务 task、专注往返 focus_in / focus_out 和弹指返回 flick。
- `gait.running` 由宿主确定。只可从 `gait.styles` 里选一项。步行可用 small、stroll、swing、brisk、shy、sway，小跑可用 jog、bounce、quick、knees、sprint、prance。动作库里取消「参与移动」并保存后，下一趟起移出候选。聊天、原地自主表演和扩展调用仍使用各自的开关。
- 回复沿用同一个 `id`，`version=1`、`kind=gait`、`intent` 为所选标识。可附 `gaitMood` 和 0.85 至 1.15 的 `gaitPace`。核心不支持、无可用结果或约 120 毫秒内未收到结果，宿主按可用性回退到日常走跑或基础动画。
- 动画成功开始后，宿主发送 `kind=gait_started`，其 `parentId` 指向原请求，`selection` 为实际开始的步态。此时可更新近期使用记录。到达、打断仍以移动回执为准。一次行程不会因后来的心情变化临时换步。

## 可选的 DeepSeek Harness 连接

接收会话通知和文字委派需要相应的版本声明。详见[连接协议、任务回执与权限边界](../PluginSdk/DSH.md)。不使用这项功能的核心可以省略这些声明。
