# 守一桌伴 · 动作资源包 1.2.0

## 玩家使用

解压完整程序目录后打开「管理 → 动作与行为 → 动作库」。分类中的「随包 · 原创」「随包 · CC0」按来源选，「随包 · 日常」「随包 · 场景」按用途选。这两种统计会交叉。搜索支持中文名和动作说明。推荐先试掩嘴偷笑、抱臂偷偷看、叉腰得意、地坐·坐下再起身。

全新档案含基础目录 19 项、随包日常 227 项、随包场景 27 项，共 273 项。专注小跑和「前向慢跑·通一」共用文件。作业甲、乙、丙的单段与连续版共 6 项，升级时关闭自主行为，仅在点名时使用。已在对话中停用的动作继续停用。扩展权限与本机自主行为独立。

## 场景选装包

退出程序，解压 So1Mate-Scenes-1.1.0.zip，把整个 So1Mate-Scenes 目录放到 So1Mate.exe 同级。检查 So1Mate-Scenes/manifest.json 存在，重新打开。全新档案增加到 420 项，新增 147 项默认仅点名。卸载时退出程序，把这个目录移走即可。换安装目录时可带上同版本选装目录。不要单独导入其中的 VRMA 文件。

选装内容为武器盾牌、格斗、战术、道具、劳动、种植、钓鱼、施法和登退场等情景动作。程序逐项校验，版本不符或文件损坏时仅加载基础包。升级将 25 项退役动作和未安装的选装动作移出活动目录，原动作设置收在本地档案 shelvedMotions 中。重新安装选装包会恢复原编号及设置。保留本地 VRMA 原件。额外导入的个人动作另计。

## 原创与素材来源

守一原创「日常演出 01」20 项与 P8 聊天动作 18 项，共 38 项，由自制 Blender 关键帧导出，仅含动作轨道。随宿主使用，商业授权见工程 LICENSE.md。清单中的 So1Mate 表示守一原创来源。下列第三方素材按各自的原始 CC0 声明使用，详情见 [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/) 与随附 CC0-1.0.txt。

| 新增来源 | 发布条目 | 核查记录 |
|---|---:|---|
| [長生万屋](https://booth.pm/ja/items/9262554) | 110 | 77 条原始素材及部分聊天短版。作者标注生成式 AI 制作、CC0。 |
| [fumi2kick / rerofumi](https://booth.pm/en/items/5527394) | 10 | 8 条原始素材及部分短版，作者允许改编与再分发。 |
| [kinkuman](https://blogger.kinkuman.net/p/vrma.html) | 2 | 以手でハート与一休两种姿势编排进出。 |
| [Quaternius](https://quaternius.com/packs/universalanimationlibrary.html) 经 [KinemIQ](https://kinemiq.app/animations/celebration/) | 13 | 核对原文件的 Quaternius 和 CC0 标记。各条下载页见清单。 |
| [Sanami / open-vrma](https://huggingface.co/datasets/Sanami/open-vrma/tree/9c72828e908cc314200a9abff7e2dffcc7a47208) | 77 | 只收录数据集中逐条标注为 CC0-1.0 的 Quaternius 和 [KayKit](https://kaylousberg.itch.io/kaykit-character-animations) 文件。转为浮点旋转轨道以兼容 UniVRM。 |
| [KayKit](https://kaylousberg.itch.io/kaykit-character-animations) 组合片段 | 4 | 椅坐、分段跳、地坐和躺下的完整序列。 |

默认包合计 216 个新增 CC0 条目，另有 147 个选装 CC0 条目（open-vrma 144 个、KinemIQ 2 个、fumi2kick 1 个），含重剪和组合版本。没有将整个混合授权数据集认定为 CC0。未纳入 MateEngine 试用、宅舞、CMU、Hanami 或个人档案。原基础文件来源为 Quaternius 和 KayKit。

## 版本维护与升级

运行目录下 So1Mate_Data/StreamingAssets/So1MatePacks/manifest.json 记录稳定 ID、来源、原名、授权、默认配置、SHA-256 和部分原始文件的兼容哈希。变更中文标签时保留原 ID。新增版本先核对作者、许可和原件，再校验导出文件、登记清单、更新版本并运行两个工程各自的 build.ps1。Test-MotionPack.ps1 会检查输出目录中的资源数量、唯一性、来源、校验值和权限。

首次运行按稳定标识和文件内容匹配旧档。已导入的相同片段复用原 ID、名称、速度和行为引用。上文列出的六项权限调整只迁移一次。已知旧格式使用兼容版播放，旧文件原样保留。只同名的不同文件均保留。已有重复项不做破坏性清理。随包文件从安装目录读取，升级请整体解压，保留用户档案。清单变动时重查内容，正常重启复用匹配。缺失资源请恢复完整安装目录。

