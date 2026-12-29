# 守一桌伴（So1Mate）

![守一大肥鱼 · 守一桌伴 Windows 版实机角色](Notices/so1mate-cover.png)

**当前源码 · 动作包 1.2.0**　全新档案含 273 项动作。本次发行只提供主包。另有 147 项 CC0 场景动作可选装，已持有选装包的用户可将 So1Mate-Scenes 文件夹与 So1Mate.exe 放在一起，重启生效。升级保留本地动作文件。[来源、许可与升级说明](LICENSES/MOTION-PACK.md) · [逐项清单](UnityProject/Assets/StreamingAssets/So1MatePacks/manifest.json)

官方行为决策核心为 **So1Mate Core**，Windows 程序为 `So1MateCore.exe`。


**1.0.2 · Windows x64 · 公开宿主工程。** 这是一个 Unity 3D 桌宠。Unity 宿主负责鼠标交互、角色表现、桌面对话、插件授权与执行回执。根目录的 `So1MateCore.exe` 是唯一随工程提供的预编译程序，负责情绪决策、长期记忆和模型对话。可以直接使用它，也可以接入自己的核心。

## 下载 Windows 版

[最新正式发行版](https://github.com/so1lab/So1Mate/releases/latest) · [全部版本](https://github.com/so1lab/So1Mate/releases)

在正式发布页下载 So1Mate-Windows-x64.zip，完整解压到新目录后运行 So1Mate.exe。请以发布页的版本和说明为准。官方程序仅内置守一大肥鱼，表情目录含 16 项原生表情和 10 项简化表情。定制角色仅随官方程序提供，公开工程不含角色模型。官方核心只提供预编译 EXE。

## 1.0.2 新功能

这次换个模型，守一大肥鱼还能接着聊，也能继续用你授权的工具。

- **选择模型**　在「管理 → AI 与连接」选择 DeepSeek 官方、智算方舟、Ollama 本机或自定义兼容服务，主智能体选择「DSH 独立（预览）」。智算方舟预设默认选用 DeepSeek-V4.1-Flash。
- **测试连接**　保存后点「测试已保存设置」，查看结构化回复、工具调用和上下文信息。能聊天的模型不一定能调用工具。兼容服务需要支持流式 Chat Completions，工具调用还需要函数调用支持。
- **切换后保留设置**　同一角色档案沿用记忆开关和已有的 MCP 权限，模型会话按服务和模型分开，密钥按接口地址保存。切换前请确认新服务可信，启用的相关记忆和工具结果可能发送给所选模型。
- **制作演示文稿**　按要求核对总页数，纯创作可以省略参考资料和尾页。

官方搜索依赖 DeepSeek 官方连接。其他服务可通过已授权的浏览器 MCP 读取指定公开网址。方舟预设已做离线协议检查，实际可用性取决于账号和模型。

## 初次见面与档案

第一次见面，可以先告诉她怎么称呼你。已经在用守一桌伴的朋友，升级后可以接着聊。

- **首次引导**　选择称呼、对话服务、可用能力和相处节奏。可以先离线试试，也能从「管理 → 概览」继续。
- **档案与数据**　查看对话、经历、反思和明确记忆。支持本机备份、恢复、更改位置和换机导出。新版先校验档案，再切换到可用副本。
- **权限按需开启**　联网、工作区、计算分别选择。支持仅本轮联网和在已授权工作区的基础上临时导出。摄像头和麦克风由你在设置里开启。
- **表情和口型**　守一大肥鱼保留 16 项原生表情和 10 项简化表情。调整了说话时的嘴部变化和聊天选表情的方式。

### 怎样升级

请先从托盘退出旧版，备份后将完整 ZIP 解压到新目录，保留 So1Mate.distribution，运行 So1Mate.exe。同一 Windows 用户下的旧正式版档案会自动接续，旧目录保留。不要让两版同时运行。不同预览或测试档案不会自动合并。

换机包包含私人内容，未加密，请自行保管。密钥、设备授权、工作区和扩展不随换机包迁移。仅导入自己的档案。

## 日常玩法

- **边聊边做事**　在「管理 → AI 与连接」选择服务并按需填写密钥，把主智能体切换到「DSH 独立（预览）」并保存。官方 Windows 版随附运行环境，不需要单独安装办公版 DSH。云端模型需要联网并可能计费。
- **看她怎么记住你**　打开相关记忆，告诉她一件偏好，再换个话题。要改正或忘记某件事，到「性格与记忆 → 记忆与知识」检查长期记忆。本地向量检索在电脑上运行，参与回答的相关上下文仍可能发给所选模型。
- **一起找资料**　按需要开启联网和工作区权限，在「MCP 工具服务」安装并启用网页、文件或 PPT 工具。试试让她整理一份旅行提纲。任务等待时可以看到她拿出电脑工作。保存到桌面需要单独授权。第三方服务只添加自己信任的本机程序。
- **让她玩一局**　在「能力与扩展」安装并启用「桌伴扫雷」。右键打开扩展，或者到「显示与性能 → 直播模式」打开独立画面。直播窗口可供 OBS 捕获，打开窗口不会自动开播。


## 另行连接办公版 DeepSeek Harness（可选）

[下载插件](https://github.com/so1lab/dsh-so1mate/releases/latest/download/dsh-so1mate.zip) · [安装与配对教程](https://github.com/so1lab/dsh-so1mate/blob/main/GUIDE.zh.md)

1. 在 DSH 安装独立插件 dsh-so1mate，在桌伴「管理 → 能力与扩展 → 扩展管理 → 浏览扩展」安装 DeepSeek Harness 并启用自动回应，点「配对 DSH」。
2. 在 DSH 的空白会话说「请把这个会话连接到守一桌伴」，确认后请她在桌面问你去书店还是公园。
3. 想从桌伴发起文字委派，请先配置 DeepSeek 对话。默认逐次确认，委派内容和修订材料会进入所选 DSH 会话及其模型服务。桌面选项不能批准文件或命令操作。请勿分享配对文件。

[开发者协议说明](UnityProject/PluginSdk/DSH.md) · 独立插件使用 Apache-2.0，宿主与官方核心保留各自许可。

## 内置角色与角色设定

- 官方程序仅内置守一大肥鱼，待机与动作播放共用内置角色资源。公开工程仅提供宿主代码、官方核心程序和配套资源，编译时请[自备角色](#编译并启动)。
- 自述最多 5000 字，角色设定最多 10000 字，编辑时显示实时字数。
- 升级时将新版完整解压到新目录，保留本机已有的角色和个人档案。

## 0.8.24 · 守一大肥鱼登场

- 官方 Windows 包改用守一工作室委托 JPXxxxxx 制作的守一大肥鱼，当时提供 82 项表情与组合。角色模型仅供在守一桌伴内个人非商业使用，详见随包的 LICENSE-current-model.txt。发行标识只与正式包一同提供，用于沿用旧发行版的 Distribution 档案。源码构建仍使用独立的 Public 档案。
- 关闭「保存本地对话」会清除当前档案已保存的聊天。重新开启后只保存新消息。长期记忆在「性格与记忆」中单独管理。
- 从 0.8.23 升级请先退出旧版，备份档案后将新包解压到另一个文件夹。已有用户角色和自定义设置会保留。

## 0.8.23 · 手势抓取与弹指

- 右键打开「说明书」查看上手步骤。打开「手势交互」并授权摄像头后，启用张掌唤醒，单手张开五指约 0.35 秒。两只手入镜时，请只张开操作的那只手。
- 掌心光圈移到角色身上，变橙后用食指和拇指捏合抓取。已经捏住也可以保持片刻补抓，松开两指放下。改善了侧手捏合、手掌小幅漂移和短暂丢帧后的恢复。
- 弹指用中指抵住拇指，食指分开，光圈由紫变金后快速弹开中指。调整向后弹飞、跌坐、起身和跑回来的表现。隔空摸头与戳脸默认关闭，可以单独开启。
- 更新官方核心，改进自主活动、对话和任务被打断后的衔接，以及手势经历与角色反应。摄像头画面在本机处理，在线对话需自行配置模型服务。

## 0.8.22 · 手势交互与能力中心

- 右键角色点「手势交互」，直达「隔空互动」。选择摄像头并授权后，可以隔空抓取、摸头、戳脸、弹走桌伴，也可以打开实时预览练习或校准。镜像模仿支持头部、上身、双臂与手指。请将上半身和双手保持在镜头内。
- 「管理 → 能力与扩展」分为能力中心、语音交互、扩展管理、权限与记录。八张卡片展示当前状态。调整小窗口布局、底部滚动和聊天刷新。
- 支持角色体型自动适配和表情重新分析。优化聊天动作、眼神与语音的配合，增强桌面指认、目标追踪和多步骤任务的执行反馈。
- Windows 包含手势引擎与手部、姿态模型。摄像头需手动授权，画面在本机处理。关闭预览会退出模仿，要停止识别请关闭摄像头开关。
- 小星等本地语音输出需另装 Qwen3-TTS 环境和权重，未安装仍可文字聊天。在线对话需自行配置模型服务。

### 可选模块

- 构建手势模块需要 Windows x64 与 Python 3.12。配置本机存储目录后先运行 `.\UnityProject\HandWorker\build.ps1`，再运行根目录的 `.\build.ps1`。首次准备会下载 MediaPipe 手部与姿态模型并验证 SHA-256。跳过手势模块仍可编译宿主。
- 语音输出使用 Qwen3-TTS 与 uLipSync。准备 Python 3.12 x64 和适配 PyTorch CUDA 12.8 的 NVIDIA 环境，执行 `.\UnityProject\VoiceWorker\Setup-QwenSpeech.ps1 -Root "D:\So1Voice"`，启动前在同一 PowerShell 中设置 `$env:SO1MATE_QWEN_ROOT="D:\So1Voice"`。可自行选择存放目录。语音输入和输出分别配置。

## 0.8.21 · 动作选择与自主陪伴

- **聊天动作更丰富。** 角色会结合语气和最近实际播放的动作，在吃醋、害羞、解释、庆祝等场景中选用不同的手势，减少连续使用同一动作或相似变体。
- **安静陪伴时偶尔动一动。** 站立陪伴时，角色可以轻轻换重心。导入合适的动作后，还能歪头托腮、侧头倾听。这类陪伴动作之间至少间隔 90 秒，保留全屏静默和「先别动」。
- **动作权限分开设置。** 打开「管理 → 动作与行为 → 动作库」，用「自主行为」控制本机行为规则，用「扩展调用」单独授权插件。聊天选动作仍由「对话用法」控制。升级不会自动给插件新增动作授权。

旧版 v0.8.23 发行包仍采用原有动作目录。上方数量对应本分支构建，实际可选动作取决于姿态、权限和已安装内容。

## 全屏视觉与对话演出

- **看屏回答**。在「管理 → AI 与连接」启用支持图片的对话模型，已验证 `deepseek-flash`。试着问「看屏，桌面上两条鱼分别穿着什么？」。图标数量和布局仍可在本机查询。
- **逐次确认**。点「仅这次发送」后，当前桌面所有显示器的完整截图会发给所选模型，包括可见窗口、通知和任务栏。请先隐藏隐私内容。截图不在本机保存，回答文字按聊天记录设置处理。远程模型可能计费。可在「管理 → 能力与扩展 → 全屏视觉」关闭。
- **对话演出**。角色会配合台词分段安排眼神、表情和手势。动作可以等到对应的那句话再开始，被打断后会取消后续表演。

[全屏视觉使用说明](UnityProject/Docs/全屏视觉.md)

## 语音接话与趣味交互

- 右键角色打开「趣味交互」。可以让角色凑近屏幕说话、坐到窗边、试演弹窗，或走进自己的小房间。
- 小剧场「我养你啊」由你说两句。点「语音接话」，聊聊上班挣钱的烦恼，核对识别文字后按 Enter。等她提议炒股，再说自己的追问。她会按剧情回应，停顿、表情和动作跟着台词走。无需背词，也不会进行交易。想换话题时先点 × 退出。
- 小剧场「没听清」保留可点击的接话选项。两个小剧场都使用字幕和口型，无需配置大模型，不含配音。
- 在「管理 → 能力与扩展 → 语音交互」设置听写。默认快捷键是 Ctrl + Alt + 空格。可用 Windows 中文听写，也可单独下载 X-ASR 或轻量 Zipformer 模型。识别文字可编辑，默认手动发送。

## 自主生活与聊天

角色可以根据经历安排小活动，积累跨天兴趣，主动和你聊起她好奇的事情。她会根据话题、心情和当前角色能做的动作选表情与手势。

- 在「管理 → 性格与记忆 → 她的生活」调整自主行为和分享方式。在「成长与手记」查看兴趣依据，也能让她重新学习。
- 需要主动提问时，在「AI 与连接」配置自己的 DeepSeek，启用模型对话、相关记忆和桌面回复，并按页面提示打开手记与主动分享。允许保存对话后，含候选兴趣词的短消息可能另行发送给模型核对，产生额外用量。
- [了解兴趣来源、权限与打扰频率](UnityProject/Docs/P1-A17-兴趣来源与主动表现.md)

## 使用与商业授权

个人陪伴、学习、修改和非商业分享免费。个人在工作电脑上养桌宠、直播时桌宠自然入镜也可以。你可以单独销售原创插件，由用户自行安装。分享社区版时请附上对应许可，并确认角色、动作等素材允许该种分发或展示。

出售桌宠或换皮版本、将它捆绑进收费产品，或用它运营收费服务，请事先联系守一取得书面授权。官方核心可随非商业版本免费分发原版 EXE，须附核心条款。涉及第三方素材的商业使用还需取得相应授权。

[宿主许可与 SDK 适用范围](LICENSE.md) · [官方核心条款](CORE-LICENSE.md) · [联系守一](https://github.com/so1lab)

## 目录导航

~~~text
So1Mate/
├── README.md
├── .gitignore
├── BuildStorage.ps1            本机输出位置与缓存管理
├── build.ps1                   Windows 构建入口
├── So1MateCore.exe                官方闭源核心
├── Notices/                    模型原始说明及第三方许可
└── UnityProject/
    ├── Assets/                 宿主 C#、场景、材质、内置模型与动作
    ├── Packages/               Unity 包配置与内嵌 UniVRM 源码
    ├── ProjectSettings/        Unity 版本、渲染与平台设置
    ├── NativeManager/          原生管理页、桌面输入、托盘
    ├── VoiceWorker/            可选本地语音识别工作进程与安装脚本
    ├── CapabilityWorker/       授权目录检查执行器
    ├── PluginSdk/              扩展清单、示例客户端、连接器源码
    ├── CoreSdk/                替代核心接入说明和离线 C# 示例
    └── Docs/                   运行架构与情绪核心协议
~~~

修改桌面交互从 [Unity 主程序](UnityProject/Assets/So1Mate/Scripts/So1MateApp.cs) 进入。要看一次对话如何经过宿主、核心和插件，见[运行架构](UnityProject/Docs/运行架构.md)。

## 编译并启动

源码构建默认提供宿主和预编译的官方 Core。角色模型、官方专属参考声线以及独立智能体的大型运行组件随官方程序提供。自编译版本可以使用内置对话。要启用独立 DSH、向量检索与技能工具，请先从 [v1.0.2 发行页](https://github.com/so1lab/So1Mate/releases/tag/v1.0.2) 下载并校验完整包，把环境变量 `SO1MATE_RUNTIME_ROOT` 指向解压后含 So1Mate.exe 的目录，再运行下方构建命令。脚本会核对 Core 版本，仅复制 DshRuntime、LocalEncoder 和 SkillKit 目录。不要混用其他版本的 Node 或库。

公开工程需要自备有权使用的 Humanoid VRM（0.x 或 1.0）。将本地文件放到 `UnityProject/Assets/Resources/Companion.vrm`，或在 PowerShell 中指定路径。脚本不会联网获取角色，也不会覆盖已有的不同模型。

~~~powershell
$env:SO1MATE_AVATAR_PATH = "D:\Models\MyAvatar.vrm"
.\Prepare-Companion.ps1
~~~

用 Unity 编辑器打开前请先准备好角色。运行 `.\build.ps1` 时会自动执行这项检查。自备模型仅在本地参与 Unity 构建，Git 默认忽略 VRM 文件。发布自己的构建前，请确认模型及预览图的许可并替换相应素材和署名。

在 Windows x64 上安装并激活 Unity `6000.0.62f1`，通过 Unity Hub 安装 Windows Build Support（Mono）。准备 Python 3.12（`python`、`venv`、`pip`）和 Windows .NET Framework 4.x 编译器。首次构建需要能访问 Unity 与 Python 的包源，或具备相应缓存。

未配置本机构建盘时，在含有本 README 的目录打开 PowerShell，依次运行以下两条命令。

~~~powershell
.\build.ps1
.\Windows\So1Mate.exe
~~~

默认构建读取同级 `So1MateCore.exe`，从源码编译 `So1MateManager.exe` 和 `So1MateCapability.exe`，并打包 QQ、邮箱连接器。请保留整个 `Windows\` 输出目录。首次启动后，把鼠标移到角色附近，点击脚下的聊天入口；右键角色或通过托盘可打开管理页。构建诊断见根目录生成的 `unity-build.log`。

### 可选的本地语音识别

默认编译支持 Windows 中文听写。需要与发行包相同的本地识别模块时，先按下节配置构建盘，再执行 `.\UnityProject\VoiceWorker\Setup-Voice.ps1`，然后重新运行 `.\build.ps1`。语音识别模型在运行时按需安装。详见[语音模块协议与构建](UnityProject/VoiceWorker/README.md)。

### 本机指定构建盘

在工程根目录新建不提交到 Git 的 `.so1mate-storage`，用 UTF-8 写一行已存在的本地绝对目录。每份工程使用独立目录。省略这个文件时沿用原来的输出位置。配置的目录不可访问时脚本会报错并退出。

直接运行 `.\build.ps1`，Unity 的工作副本、导入缓存和连接器环境会放到 `Cache`，构建日志放到 `Logs`，自检报告放到 `Tests`。每次生成独立的 `History\<时间及编号>\Windows`，成功后 `Builds\Windows.lnk` 指向这个文件夹，`Builds\latest.txt` 记录完整路径。可用 `MORI_BUILD_OUTPUT` 显式指定其他输出位置，此时不会改写最新版入口。打包时只取成功构建的 `Windows` 目录。

Unity 菜单的 Windows 构建也会读取本机配置。直接在编辑器打开源码工程时，Unity 仍会在源码旁维护自己的项目缓存。推荐用脚本构建。

| 可选环境变量 | 用途 |
|---|---|
| `MORI_UNITY_EDITOR` | Unity 安装在其他位置时，指向 `Unity.exe` 的完整路径 |
| `MORI_BUILD_OUTPUT` | 指定 Windows 成品输出目录 |
| `SO1MATE_CORE_BINARY` | 指定本次要打包的兼容核心 EXE |
| `MORI_CONNECTOR_BUILD` | 指定连接器虚拟环境与打包缓存的位置 |

## 开发插件

**行为包**可以只用清单订阅事件、触发预设表现。**能力插件**由清单和独立客户端组成。下面用时钟能力走一遍从打包到执行回执的流程。

1. 构建并启动桌宠。在根目录运行下面的命令，生成一个 ZIP。`manifest.json` 应位于 ZIP 根目录。
2. 打开「管理 → 扩展」，从本地 ZIP 安装并启用，到「开发者」选择该扩展，导出配对文件。将文件保存到个人配置目录，里面的令牌供该客户端使用。
3. 启动下面的时钟客户端，把示例路径换成实际配对文件位置。构建目录中已经放好了它依赖的 `timer_client.py`。
4. 打开「能力与授权」，授权「读取本机时间」并点击「调用测试」。客户端领取租约、读取时间、提交结果；在执行记录里可以看到该次调用的回执。

~~~powershell
New-Item -ItemType Directory -Force .\local-plugin | Out-Null
Compress-Archive -Path .\UnityProject\PluginSdk\samples\tool\manifest.json -DestinationPath .\local-plugin\clock.zip -Force

# 完成安装与配对后运行
python .\Windows\So1Mate_Data\StreamingAssets\MoriExtensions\clock_client.py "$env:USERPROFILE\Documents\mori.clock.pairing.json"
~~~

开发自己的工具时，复制示例清单，更换扩展 ID、作者、工具 ID、名称和用途，在独立客户端中实现处理逻辑。接入点是 `capabilities.poll` 和 `capabilities.complete`；桌宠按清单授权，收到真实回执后才展示结果。[插件 SDK 与协议](UnityProject/PluginSdk/README.md) · [时钟清单](UnityProject/PluginSdk/samples/tool/manifest.json) · [客户端源码](UnityProject/PluginSdk/samples/tool/clock_client.py)

## 接入自己的核心

可以先把独立的离线示例编译为 EXE，再把它打进另一个输出目录。示例使用 .NET Framework 标准库，适合验证对话路由和记忆读写。

~~~powershell
$example = New-Item -ItemType Directory -Force .\local-core
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$binary = Join-Path $example.FullName 'So1MateCore.exe'
& $compiler /nologo /codepage:65001 /r:System.Web.Extensions.dll ("/out:" + $binary) (Resolve-Path .\UnityProject\CoreSdk\OfflineExample.cs).Path
if ($LASTEXITCODE) { throw '离线核心编译失败' }
$env:SO1MATE_CORE_BINARY = $binary
$env:MORI_BUILD_OUTPUT = Join-Path $PWD 'Windows-offline'
.\build.ps1
~~~

退出当前桌宠，启动 `.\Windows-offline\So1Mate.exe`，输入「今天天气怎么样」一类普通消息。示例会返回带“替代模型回应”的固定文本，无需填写模型网址或密钥。重新打开 PowerShell 后，默认构建会再次选用工程根目录的官方核心。

| 核心入口 | 需要实现的行为 |
|---|---|
| 常驻进程（无参数） | 标准输入输出交换 UTF-8 JSON Lines，响应 `hello` 为 `ready`。声明 `selfManagedChat: true` 可接管普通对话 |
| `--model` | 接收一次模型任务，返回结构化正文、选项或表现建议；自管对话时 `provider` 为 `core` |
| `--memory` | 加载、写入、删除记忆并返回快照；支持可选导入时声明 `memoryImport: true` |

用户可以在「管理 → 性格与记忆 → 换核心时带上记忆」导出 `.morimemory`，更换核心后预览并确认导入。文件包含人格关联和“仅本地”标记，属于用户的明文档案。[核心接入指南](UnityProject/CoreSdk/README.md) · [握手与行为协议](UnityProject/Docs/情绪核心接口.md) · [工作进程数据定义](UnityProject/Assets/So1Mate/Scripts/ServiceProtocol.cs)

## 公开版素材

守一大肥鱼由守一工作室委托 JPXxxxxx 制作。角色、预览与实机截图适用[角色使用许可](LICENSE-current-model.txt)，请勿单独分发或将其用于其他产品。公开版使用独立的 Windows 用户档案和托盘实例，可以与自用版并存。

基础目录使用 Quaternius 和 KayKit 的 20 个 VRMA 文件，其中一个与新增动作包共享。逐文件来源、许可和校验值见[素材清单](Notices/ASSETS.md)。构建会将 Notices 一并放入 Windows 输出目录。宿主和官方核心的授权范围见上文「使用与商业授权」。

## 匿名使用统计

桌宠会向 `https://so1lab.com/api/so1mate/metrics` 上报两项计数。

| 项目 | 计数时机 |
|---|---|
| 首次运行 | 同一个 Windows 用户第一次启动带统计功能的桌宠且托盘启动后计一次。日常启动、解压到新位置或覆盖升级沿用本地标记。旧版用户第一次运行新版也计一次。 |
| 算力推荐页打开 | 从右键「投喂」或管理页「查看套餐」实际展示弹窗时计一次。关闭后重开再计一次。扫码、复制推广码和外链跳转不单独计数。 |

上报只含事件类别和随机重试编号。每次打开推荐页都生成独立编号。服务端保存类别和编号摘要用于去重，此接口关闭访问日志；数据库不保存 IP、时间、设备标识或账号。联网时服务器仍需处理连接来源 IP。聊天、文件、API 密钥和用量不参与统计。

本地状态位于 `%LOCALAPPDATA%\So1Mate\Metrics`。断网时事件留在本机，下次启动或托盘运行期间重试；删除本地标记会导致首次运行重新计数。如需停用，设用户环境变量 `SO1MATE_DISABLE_METRICS=1` 并重启桌宠。

## 检查更新

在「管理 → 关于守一桌伴」点击「检查更新」，有新版时可查看说明并打开 GitHub 发布页。正式发布使用 v主版本.次版本.修订号 标签，并附上名为 So1Mate-Windows-x64.zip 的完整运行包。

GitHub API 返回 403 或 429 时，应用通过同一网络设置读取 so1lab.com 的官方发布列表缓存。备用源每 15 分钟尝试刷新一次。超过 24 小时的缓存会显示检查失败。
