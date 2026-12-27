# 守一桌伴扩展 SDK v1

[连接 DeepSeek Harness](DSH.md) · 安装独立的 dsh-so1mate 组合包，关联指定会话并在桌面接收任务提醒、简报和选择题。

扩展通过清单声明用途、权限、事件和行为。Unity 决定什么时候播放动作、显示表情或弹出气泡。开发者可以用任意能连接 Windows 命名管道的语言编写本机程序。

0.7.2 随附支持真实账号绑定的 QQ 机器人和邮箱未读查询。Windows 构建内置运行连接器所需的组件，Unity 负责启动和停止连接器，通过原有 API v1 为它们分派工作。第三方仍可通过导出配对文件使用公共接口。[QQ 与邮箱连接器使用说明](QQ与邮箱.md)

## 智能体桌宠接口

0.8.0 提供 stdio MCP 桥，可在支持本机 MCP 工具的智能体中使用。Unity 和普通桌宠用户无需安装 MCP 依赖。外部客户端通过独立 Python 环境启动桥。

1. 在「扩展 → 浏览示例」安装并启用「智能体桌宠接口」，允许自动回应。在「开发者」选择同名扩展，导出配对文件保存在自己的用户目录。
2. 为桥准备 Python 3.12 环境，例如 `py -3.12 -m venv .mori-mcp`，用 `.mori-mcp\Scripts\python.exe -m pip install mcp==1.30.0` 安装本版测试使用的 SDK。
3. 在客户端的本机 MCP 服务器设置里选择 stdio。命令填写上一步 Python 的绝对路径，参数依次填写构建中 `So1Mate_Data/StreamingAssets/MoriExtensions/pet_mcp.py` 的绝对路径、配对文件的绝对路径。桥与桌宠在同一 Windows 用户下运行。配对令牌保留在文件中。
4. 先调用 `pet_state`。用 `pet_present` 发起问候，例如参数 `{"request_key":"greeting-001","intent":"wave","bubble":"你好！"}`。用返回的 `id` 作为 `pet_receipt` 的 `operation_id` 查看执行情况。每个新的逻辑请求使用新键，重试沿用原键和参数。

在 v1 的 `pet.state.get` 传入 `includePresentation: true` 即可读取附加状态，MCP 桥会自动请求。

`presentation.gesture` 和 `presentation.bubble` 是调用当时该扩展的可用性提示，最终结果以回执为准。手动循环时可能只显示气泡；状态为「部分执行」。新的表现请求键在回复前与回执一起落盘。宿主保留最近 320 个去重键及最近 96 条扩展活动，同一键在保留窗口内只接收一次。重启后不重播待处理的表现，回执为「已中断」。协议 v1 的旧客户端仍可继续使用。[示例清单](samples/agent/manifest.json) · [MCP 桥源码](samples/agent/pet_mcp.py)

## 让桌宠调用连接包提供的能力

从桌宠 0.7.0 起，API v1 的 `host.info.features` 会公布能力执行方法。连接包可以在清单申请 `tools.provide`，并用 `tools` 数组声明包含 `id`、`name`、`description` 的无参数能力。能力说明描述只读用途，连接器自身的 Windows 权限由运行环境决定。

1. 在「浏览示例」安装并启用「本机能力示例」，到「开发者」为它导出配对文件。
2. 在示例目录运行 `python .\clock_client.py "C:\path\to\mori.clock.pairing.json"`。
3. 到「能力与授权」，选中「读取本机时间」，授权后点「调用测试」。接入对话模型后，也可以说「读取本机时间」，确认桌宠提出的建议。

桌宠只向对话模型提供在线且已逐项授权的能力。清单里的能力说明只作为工具描述。模型只能提出当前公开的能力 ID，宿主校验授权、连接状态和提议时记录的授权标识后执行。连接器返回的摘要只作为本地结果展示。

| 方法 | 参数与结果 |
| --- | --- |
| `capabilities.poll` | 需要 `tools.provide`。传入连接器本次运行的稳定 `workerId`，返回 `job` 或 `null`。任务包含 `id`、短 `toolId`、`lease`、`arguments`、UTC 截止时间。同一个 worker 在任务完成前轮询会取回相同租约。 |
| `capabilities.complete` | 需要 `tools.provide`。提交 `operationId`、`lease`、布尔 `ok` 和最长 200 字符的 `summary`。重试时复用相同参数。超时、撤销或结束后的相异结果会被拒绝。 |
| `operations.get` | 读取当前连接包自己的能力回执。已写入的结果重启后仍可在保留窗口内查询。 |

能力档案最多保留 256 条记录。重启将尚未完成的能力执行标为中断，重新发起时重新检查授权。从 0.7.5 起，扩展执行记录和已接收的待提醒通知保存在本机。事件订阅的游标仍属于当前运行。复用同一个事件 ID 或表现请求键时，参数必须相同。

- [本机能力清单](samples/tool/manifest.json)
- [时间连接器](samples/tool/clock_client.py)

## 先跑通两个示例

1. 启动桌宠，在「管理 → 扩展 → 浏览示例」安装「专注结束」。回到「已安装」，勾选「已启用」和「自动回应」，保存设置。
2. 在管理页「概览」进入专注，再结束专注。桌宠空闲后会抬头并提示休息。也可点「试用」或开启「桌面快捷入口」，从大肥鱼的右键菜单试用。
3. 安装并启用「外部番茄钟」。在「开发者」选中它，点击「导出配对文件」，保存到只有自己能访问的目录。
4. 点「打开示例目录」，在该目录运行下列命令。示例只使用 Python 标准库。

```powershell
python .\timer_client.py "C:\path\to\mori.timer.pairing.json" --seconds 5
```

终端会显示服务版本和事件回读结果。桌面会给出计时结束回应，「执行记录」会显示行为是已执行、等候还是到期。配对文件含有令牌，交给对应的本机客户端即可。重新导出、停用扩展、更新、撤销配对或卸载，都会使旧令牌失效。

## 清单与安装

ZIP 根目录包含一个 UTF-8 编码的 `manifest.json`。ZIP 上限为 256 KB，清单上限为 32 KB。扩展 ID 采用 `作者.扩展名`，每段以小写字母开头，可用小写字母、数字和连字符。版本为 `主.次.修订` 三段整数。更新包沿用同一个 ID，并提高版本号。安装预览会显示作者、许可证、权限和事件。来自 ZIP 的内容由宿主按清单执行预设行为，外部客户端作为独立程序运行。

| 字段 | 内容 |
| --- | --- |
| `manifestVersion`、`apiVersion` | 首版均为 1 |
| `id`、`name`、`version`、`author`、`description`、`license` | 列表、详情和安装预览使用 |
| `kind` | `behavior` 为离线行为包，`bridge` 为本机连接包 |
| `permissions` | 本机连接包请求的公共接口权限 |
| `subscriptions` | 可订阅的完整主题。支持宿主事件和本包发布的事件 |
| `publishes` | 本机连接包声明的短事件名。宿主添加 `plugin.<id>.` 前缀 |
| `rules` | `on` 触发主题，`intent` 预设意图，`bubble` 气泡文案，`cooldownSeconds` 冷却秒数。意图和气泡可任选或组合 |

宿主事件为 `focus.ended`、`task.completed` 和 `avatar.changed`。规则还可以用 `command.invoked` 声明手动快捷动作。可用意图为 `attentive`、`wave`、`celebrate`，由桌宠映射到自己的姿势。规则可以直接使用宿主事件，即使行为包没有申请 API 订阅权限。

- [离线行为包清单](samples/focus/manifest.json)
- [本机连接包清单](samples/timer/manifest.json)
- [Python 客户端](samples/timer/timer_client.py)

## 公共接口

读取配对文件中的 `pipe`、`pluginId`、`token` 和 `apiVersion`。使用 `\\.\pipe\<pipe>` 连接本机命名管道。管道访问范围是桌宠所在的 Windows 用户。每次连接发送一个以换行结束的 UTF-8 JSON-RPC 2.0 帧，单帧小于 16 KiB。请求 `params` 为对象，每次携带扩展自己的 `pluginId` 和 `token`，响应后重建连接。批量帧最多 12 项，需要回执的请求应带 `id`。

```json
{"jsonrpc":"2.0","id":1,"method":"host.info","params":{"pluginId":"mori.timer","token":"从配对文件读取"}}
```

| 方法 | 额外权限 | 请求参数与结果 |
| --- | --- | --- |
| `host.info` | 配对 | API 和应用版本、扩展 ID、授权列表、自动回应开关 |
| `pet.state.get` | `pet.read` | 当前角色、是否专注、是否在循环试播、可自主使用的动作、表情和意图 |
| `events.subscribe` | `events.read` | 返回已声明的主题和起始 `cursor` |
| `events.poll` | `events.read` | 传入上次的 `cursor`，返回事件、下一游标和 `missed`。桌宠重启或游标失效后重新订阅 |
| `events.publish` | `events.publish` | 传入清单声明的 `name`、稳定的 `eventId`，可附 `summary`。宿主生成事件 ID，自动添加发布者。摘要仅随事件传递 |
| `pet.present`（场景） | `pet.present` 和自动回应 | 单独传入 `scene: "greeting"` 与 requestKey。宿主应用当前角色的本机约定。用回执查看已完成、已中断或未执行。原话仅在本机展示。 |
| `pet.present` | `pet.present` 和自动回应 | 传入 `requestKey`，可选择 `intent` 或 `actionId`，还可带 `expressionId` 和 `bubble`。返回表现回执 ID |
| `operations.get` | 配对 | 传入 `operationId`，返回本扩展的回执 |

自动回应会等待拖动、右键菜单、专注或安静时段等状态结束。手动循环有优先权，桌宠可能只显示气泡。表现请求 24 秒内没有可用时机就过期。回执的「已执行」表示宿主接受并发起了表现，「部分执行」表示播放部分受当前桌面状态限制。回执、事件游标和去重记录都有窗口，退出桌宠后重新订阅。推荐每个逻辑事件和请求各自生成唯一键，重试时复用该键。

常见错误包括 `-32001` 配对无效、`-32003` 权限不足、`-32004` 回执或表情不可用、`-32601` 方法不存在、`-32602` 参数无效。接口只提供表中能力。桌宠的聊天、用户记忆、模型密钥和 Windows 文件能力由原有管理入口管理。

示例清单与 Python 示例以 CC0-1.0 提供。桌宠本体、角色及动作资产遵循各自的授权。


## 用对话制作本机行为包

[制作、核验、试用与导出](DSH-行为扩展.md) 介绍如何与已配对的 DSH 协作生成一条无额外权限的行为规则。

[本地技能开发预览与 V2 数值接口](技能开发-V2.md) 说明开发专用会话、双重确认、编译验收及调用方法。
