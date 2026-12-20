# 架构与第一批决策

## 架构目标

方向 B 以可扩展的策略塔防为边界。玩家能够组合地块、路线、波次和单位规则。首版先验证从数据到战斗结果的整条路径。单进程、离线优先，尚不引入联机同步、独立服务器或通用脚本运行时。

<a id="modules"></a>
## 七个运行时程序集

```mermaid
flowchart TD
    Player[Hxls.Player] --> Studio[Hxls.Studio]
    Player --> View[Hxls.BattleView]
    Player --> Storage[Hxls.Storage]
    Player --> Sim[Hxls.Simulation]
    Player --> Shared[Hxls.SharedUI]
    Player --> Content[Hxls.Content]
    Studio --> Storage
    Studio --> Shared
    Studio --> Content
    View --> Sim
    View --> Shared
    View --> Content
    Storage --> Content
    Sim --> Content
    Shared --> Content
```

箭头表示项目内的直接引用。[运行时清单](../tools/acceptance/runtime.json)同时用于检查程序集、提取构建摘要和筛选打包文件。[验收工具](../tools/acceptance/workspace.py)检查引用方向与本地包路径。

- [Content](../src/Core/Content)定义地图、单位、校验和单份编辑历史。[Simulation](../src/Core/Simulation)维护当局与结算次序。[Storage](../src/Host/Storage)读取调用方指定的目录，生成启动包快照，管理草稿、修订、目录索引与解析缓存。三者均禁用引擎引用。文件路径留在宿主侧。
- [Studio](../unity/Assets/_Project/Runtime/Studio)只交出已校验的 `Stage`，由入口启动试玩。[BattleView](../unity/Assets/_Project/Runtime/BattleView)显示当局，绑定当局允许的操作。两套界面可分别编译，只共用内容定义和 [SharedUI](../unity/Assets/_Project/Runtime/SharedUI) 的文字、字体、绘图与投影工具。
- [Player](../unity/Assets/_Project/Runtime/TidewayPlayer.cs)组合场景资产、两套界面、对局和存储。玩家运行时无需 Editor。验证入口留在 Player，冒烟流程通过控件和只读查询观察工坊。内部测试访问只授予 EditMode 测试程序集。

共享源码通过 [UPM 清单](../unity/Packages/manifest.json) 的相对路径与 [独立项目](../dotnet)的 Compile 引用进入两个构建系统。构建中间文件留在 UPM 源包外。[Sim](../tools/Sim) 与独立测试通过项目引用使用 Storage。[回放记录器](../unity/Assets/_Project/Runtime/MoonhookTrace.cs)仍由两端编入同一源文件，只记录传入的模拟结果。两端独立发出操作。

## 决策 001 · 固定步长

`Battle` 独占战斗状态。主机通过 v1 的 `ToggleTower` 或路网的 `Deploy`、`Withdraw` 部署，再用 `Start`、`Step` 驱动。每秒 30 个逻辑帧，位置用路径段和整数进度表示。Unity 根据未消耗的时间做浮点插值，暂停只停止推进逻辑时间。下列顺序用于 v1，路网见决策 007。

1. 第 0 帧开始按间隔生成目标。
2. 信标按放置顺序行动，在周围八格中按出发先后选取尚未被友方待命中攻击覆盖的目标。前摇 2 帧，起手间隔 17 帧。命中时扣 1 点生命，发出 `Shot` 和 `Hit`。
3. 存活单位推进一帧，抵达终点扣除一点基地生命。已被击退的目标不扣血。
4. 核心生命耗尽立即失败。全部生成且无在途单位则胜利。终局不再推进。

当前协议保证样例可重复。散列编队已有内容种子，见决策 013。还未实现通用指令队列、战斗随机流、可恢复的对局快照、跨版本回放或多人同步。未来需要战斗随机性时由战斗实例持有显式种子，不能读取系统时间。

## 决策 002 · 运行时与资源

`TidewayPlayer` 保持场景脚本身份与序列化字段，接入启动、对局与输入。v1 用鼠标射线与水平面求交，转为行优先的格子编号。路网在屏幕空间检查鼠标与各部署位底座、塔身的距离，返回对应的站位索引。表现适配器 `BoardView` 创建几何体，渲染信标、路径及移动目标。HUD 使用 UI Toolkit，输入使用 Input System，渲染使用 URP。棋盘无需物理判定。

内置关卡与潮湾截击的单位包随场景引用的 TextAsset 打包。玩家单位包从本地目录读取，见决策 024。Addressables 已锁定依赖，尚未制作资源目录或远程加载。开发期的 UPM 包用于共享文件，玩家无需安装包管理器。

## 决策 003 · 统一内容与扩展

JSON 由 `StageDraft.Parse` 读取并校验，`Stage.Parse` 和工坊试玩均通过 `new Stage(draft)` 检查路线是否完整。模拟器只接受 `Stage`。JSON Schema 提供编辑器提示，路径相邻、引用与跨字段限制以 C# 校验为准。Unity 使用随包提供的 Newtonsoft.Json，.NET 独立锁定 NuGet 依赖，两个环境均运行标准关卡回归。

新增功能时根据实际边界拆分应用服务、玩家进度、持久化、内容包管理。玩法模块不读取 Unity 资源路径。玩家内容不运行任意代码。未来如增加脚本，只开放版本化能力接口和明确的执行预算。

## 决策 004 · 工坊与战斗的生命周期

工坊使用 Unity 运行时 UI Toolkit。画布用 Painter2D 根据草稿重绘格子、方向、入口、核心和错误位置。v1 的工坊、命令行和 3D 战斗使用同一套行优先编号。路网的地图坐标与网格吸附分离。界面尝试加载系统中文字体，缺少时回退到英文，仓库不分发本机字体。

- `StageDraft` 是不可变的单个修订版本。v1 允许零格和单格。路网既保留完整关卡的显式路线和编队，也支持保存未完成的自由路网。编辑后的新版本不会改变已经创建的战斗。
- `DraftEditor` 维护当前版本、保存点和最多 128 步撤销历史。每次拖动只记录一次。跨过多个格子的直线拖动会补全路径，遇到冲突拒绝这一段。无效操作不会清除重做记录。
- [StageStudio](../unity/Assets/_Project/Runtime/Studio/StageStudio.cs)协调目录、编辑和试玩返回。[StudioDocument](../unity/Assets/_Project/Runtime/Studio/StudioDocument.cs)持有当前编辑器、已打开的修订和放弃修改时的恢复点。[StudioTools](../unity/Assets/_Project/Runtime/Studio/StudioTools.cs)与[输入字段](../unity/Assets/_Project/Runtime/Studio/StudioFields.cs)协调快捷键、未完成手势与表单提交。进入编辑时只为示例或外部导入生成新本地 ID。历史只存在于当前编辑会话内。切换到其他文档或另存副本会开始新历史。
- [地图目录](../unity/Assets/_Project/Runtime/Studio/MapCatalog.cs)先枚举文件名，读前十张和选中项，其余位置留空以允许滚动。界面线程每批最多补四张，优先可见区域。换目录、编辑或退出会停止旧批次。返回时[预览缓存](../src/Host/Storage/CatalogCache.cs)只复用同一包快照和相同源文本下的有效草稿，最多 512 份且源文本合计不超过 4,194,304 个 UTF-16 代码单元。未命中缓存仍可读图。直接试玩前重读文件，内容改变时先让玩家核对。编辑和保存经原草稿库复核归属与修订。
- 工坊和 [Sim](../tools/Sim/Program.cs) 的 `--preflight` 共用[文件读入](../src/Host/Storage/DraftText.cs)，先按原始字节数核对 64 KiB 上限，再用严格 UTF-8 解码。文件名、链接、目录权限、外部修改和首次升级备份由 Storage 处理。`--validate` 只检查完整关卡的语义。
- 进入工坊后停止推进原战斗。[PlaySession](../unity/Assets/_Project/Runtime/PlaySession.cs)在首次试玩时挂起原局与时间余量，保留目录或编辑页来源。重试只换试玩局。返回工坊时恢复原实例，退出工坊才按原暂停状态继续。[BattleDriver](../unity/Assets/_Project/Runtime/BattleDriver.cs)逐局接管时间余量、输入和部署订阅。已提交的步即使遇到观察者异常也只扣一次。切局后旧驱动不能再次绑定或推进。[BattleHud](../unity/Assets/_Project/Runtime/BattleView/BattleHud.cs)重绑棋盘和面板，试玩部署不会写回地图。
- Windows 版在 `Application.wantsToQuit` 中先拦下关窗请求。编辑或试玩中的未保存改动由 `StageStudio` 确认，取消时保留编辑会话。允许关闭后，[PlayerLifetime](../unity/Assets/_Project/Runtime/PlayerLifetime.cs) 合并重复请求，入口在下一次 `Update` 中调用一次 `Application.Quit()`。这样可避开 Unity 6000.3.30f1 在窗口消息回调中清理 `PlatformAccessibilityManager::NotifyUIADestroy` 时的崩溃。升级引擎后，除工坊自动回归外，还要在可见窗口点 X，核对进程退出码和崩溃记录。

## 决策 005 · 本地草稿边界

`DraftLibrary` 属于 Storage，由 Unity 入口提供用户目录和安装根目录。默认位置为 `Application.persistentDataPath/Drafts`，拒绝安装目录和链接路径。每个草稿为一个 UTF-8 JSON 文件，上限 64 KiB。工坊只更新与本地 ID 匹配的 `map-<32位标识>.json`，文件名不使用标题。其他 JSON 以副本导入。遇到错误文件时可继续浏览其余地图。

地图管理使用独立的 `Drafts/folders.hxls` 版本 1 索引。`MapFolders` 用稳定 ID、父 ID 和数组中的同级顺序构建目录，用 JSON 文件名记录归属。父目录汇总后代地图。目录名称只供显示，拖动和改名不会触碰关卡文件。最多 32 层，索引上限 1 MiB。同级名称忽略大小写。索引缺失时旧地图归入未归档，读取失败时停用整理并保留原索引。保存新地图先写关卡再登记目录，登记失败时仍可在「我的地图」找到文件。

保存时先在同一目录写入临时文件并刷新到磁盘，再移动新文件或替换已有文件。覆盖需要来自同一草稿目录、同名且 ID 相符的编辑修订。目录预览不能用于覆盖。写入前重读并比较解码后的原文，发现外部变化则提示另存。此机制用于本地单用户编辑，不提供多进程协作锁。草稿是地图定义，不包含战斗进度、脚本或资源包。

独立程序的 `-hxlsStudioSmoke` 检查在专用临时目录运行。它向 UI Toolkit 发送指针和导航事件，验证草稿与战斗状态，图形模式额外输出预览图。测试还从工作目录读取 `examples/lantern-bay.json`，导入临时草稿箱，用相机投影与射线选格部署两座信标，检查胜负和原文件内容。测试没有自动化操作系统输入法、文件管理器和窗口关闭按钮。

## 决策 006 · 有向路网与独立站位

[Twinwake](../content/base/stages/twinwake.json) 验证两条支路共用后三段的模型。v1 保留原格号、共边校验、每格耗时和周围八格攻击。按 `formatVersion` 读取 v1 方格或 v2–v11 路网。保存版本依次考虑方格、部署点、手动编排、波形、空中路线、非默认敌种、自定义关卡规则、教学配置、触发器和单位包引用。都通过 `StageDraft → Stage → Battle` 运行。迁移与回放差异见决策 010、015。

- [RoadJson](../src/Core/Content/RoadJson.cs) 检查字段集合、标识和引用，解析时把文档内各类 ID 分别映射为只读数组下标。保存时写回 ID。示例名和坐标不参与运行时路由判断。
- [RoadNetwork](../src/Core/Content/RoadNetwork.cs) 由路点、单向路段、路线、单一核心、站位和波次组成。路线显式列举有序路段，校验首尾相接且抵达核心。几何相交不会产生额外连接。一条路段能被多条路线引用。即使经过同一节点多次，路线的步数也由有界列表决定。
- 每图最多 48 点、48 段、8 条路线，每条路线最多 48 段。最多 8 个站位、8 波，每波最多 4 组，每组最多 25 个目标。每波、每组的延迟分别为 0–900 帧。范围与关联限制见 [schema](../schemas/stage.v3.schema.json) 及 C# 校验。地面位引用一个路段上的进度或一个已有路点。经过同一位置的多条路线共用该处单位的拦截容量。高台引用道路以外的独立位置。
- 纯逻辑用百分之一格为单位的整数平面坐标。道路长度按两端点的欧氏距离四舍五入到同一精度。拖动从手势开始时的快照构造新版本，检查位置和高台净距，再重算各路线的累计距离。多次采样只记一步撤销，越界或冲突时回退。方格吸附只改变该次移动的位置，切换开关本身不改变草稿。
- 新增拐点时保留原路段的 ID，给后半段分配新的本地 ID，在每条路线中逐次展开对原路段的引用。删除只允许折叠单入单出的普通点，重建引用后再次检查高台净距。高台、入口、核心、分岔和交汇点均受保护。普通拐点上的地面位在折叠后迁到合并路段。非法操作不占撤销历史，也不会清除重做记录。
- 画布和 3D 战斗均按已解析的路段表绘制一次共享路段。命令行按站位 ID 部署，Unity 通过场景投影选站位。部署顺序、阻挡状态和生命留在战斗实例中。

## 决策 007 · 路网战斗的帧顺序

[RoadBattle](../src/Core/Simulation/RoadBattle.cs) 复用 v1 的时钟、生命、攻击冷却和终局状态。路网另行处理出怪、圆形射程、移动、拦截和决斗。

1. 逻辑帧从 0 开始。每波在上波清场后等待自己的延迟，编队从该波开始时另计延迟与间隔。同一帧按组的声明顺序分配目标 ID。所有组出完且场上无存活目标才切换波次。
2. 复核已有接敌关系，按部署顺序处理守方，再按出发顺序处理存活敌人。单体塔按水平距离选择最早出发的合法目标，跳过友方已锁定的待命中伤害足以击退的目标。地面敌人只攻击拦截自己的守方，决斗员只攻击已经拦住的对手。内置守卫首击间隔 24 帧。攻击机选择水平距离最近的守方，同距取实例号较小者。
3. 移除阵亡单位，释放到期的阻挡位。进度每帧累加 `MoveSpeed`，正常为 100。默认沿路线累计长度乘 `travelTicks` 判断是否经过拦截点，按出发顺序竞争余量。经过普通拐点时保留余量，拦截消耗本步剩余位移。内置陷阱最多拦住 60 个完整移动帧。空间接敌与多目标规则见[决策 025](#spatial)。
4. 抵达核心的存活目标各扣 1 点核心生命，最低为 0。累加已完成帧数，更新冷却，核心生命耗尽优先判负，清完最后一波才判胜。最后按已完成帧数结算收入，包括终局步。速度按钮仅改变每次更新推进的逻辑帧数。

双汐汇流在合流点布置迟滞陷阱、两座高台各放一座信标塔。首波 3 个目标，结束时累计 205 帧。等待 45 帧后第二波两组分别在逻辑帧 250 和 270 开始。第 665 帧获胜，42 发命中、10 次阻挡、击退 10 个目标，生命 2。仅两座信标塔时第 665 帧失守。Windows Player 对照三种倍速的命中、站位、目标、剩余生命、出发数和阻挡次数。

## 决策 008 · 自由路网草稿与试玩

在 [v3 草稿](../schemas/draft.v3.schema.json) 中用 `draftType: "sketch"` 明确区分创作中的图。沿用 `points` 和 `roads`，用有序的 `entrances` 标记入口，允许 `core` 为 null。空图、缺少端点、断路和环路都能保存。重复或悬空引用、越界、重叠、指向入口或离开核心的道路在读入和编辑时拒绝。[完整关卡](../schemas/stage.v3.schema.json) 继续要求显式的 `routes`、`sites` 和 `waves`。

[SketchEditor](../src/Core/Content/SketchEditor.cs) 每次点击只提交一次变更。点在线段中间可以拆段并接入支路，点在交叉处可把两线拆到同一个新节点。只在画面上跨过、拖动或切换吸附均不会创建连接。删除点时同步移除相连的道路，并重排内存引用，其他 ID 保持不变。正在连线的末端和工具选择只在工坊会话里存在。

工坊和 3D 战场共用 [RoadGeometry](../unity/Assets/_Project/Runtime/SharedUI/RoadGeometry.cs) 的线段内部相交判定。平行、端点相接或仅延长线相交均排除。路网草稿的支路按来源入口着色，多入口共用段用薄荷色。跨线标记只用于绘图和点击提示，不参与寻路、阻挡和射程计算。

[RoadSketch](../src/Core/Content/RoadSketch.cs) 在图变化时生成只读预览。检查入度、出度和拓扑序，要求除独立高台外的所有点都在入口到核心的路径上。空中入口可直达核心，见决策 014。自由路网在自动模式下按入口和道路的声明顺序深度优先枚举，发现第 9 条路径即停止。自由路网的拓扑检查始终拒绝环路。传统显式路网允许有界路线重复经过路段。失败时返回原因及可定位的路点，只有通过检查才能构造 `Stage`。运行时继续使用同一个 `RoadNetwork` 和 `RoadBattle`。

自动推荐模式只在已选路线经过的道路上安排地面位。优先选择经过路线最多的可用路点，按离核心的距离和声明顺序打破平局。如果没有合适的中途路点，尝试满足间距的路段中点，优先选择共用路线多的路段，同分时取先声明的一段。再从格心中选最多两个合法高台，优先靠近核心和地面位。至少要能安排一个站位。路线编排也可以自动推荐。每条路径 2 个目标，间隔 72 帧。每波最多 4 组，相邻组错开 32 帧，后续波清场后再等待 30 帧。自动预览中的新增点、站位、路线和编队均不写回草稿。

[折光湾](../examples/prism-bay.json) 的两条斜线各自通过 E4，两入口共有 3 条路线。点通 E4 后有 5 条路线，撤销一次恢复原状。部署迟滞陷阱和两座信标塔时，第 336 帧获胜，击退 5 个目标、阻挡 5 次、核心生命 2。工坊回归从空白图逐点创建同样的布局，再与命令行样例的战斗结果对照。

## 决策 009 · 手动部署点

用 v3 的 `sites` 记录，不为自动推荐另存一份派生状态。[草稿格式](../schemas/draft.v3.schema.json) 区分三种情况。自由路网省略 `sites` 表示自动推荐。显式数组表示手动布设，即使是空数组也不会重新生成。传统显式路网始终需要这个字段。两类草稿都允许空数组，进入 `Stage` 前至少要有一处可用部署点。未指定站位且没有合适中途路点的旧草稿可能因新增的中点推荐改变试玩结果。要固定布局，请采用推荐后保存。

[SiteEditor](../src/Core/Content/SiteEditor.cs) 与道路编辑共享同一份草稿和撤销历史。采用推荐只复制生成的高台坐标和站位。恢复推荐时移除手动高台的独立点，保留路网结构。删除点重排坐标索引，同时更新入口、核心、道路和站位的引用。删去自由路网的路段时一并移除该路段上的地面位，重排其余路段索引。对道路的拆分与合并按新旧路段长度换算地面位进度，整次编辑可一步撤销。

[RoadBlocks](../src/Core/Content/RoadBlocks.cs) 将路段上的地面位记为 `road` 和 `along`，后者为从道路起点算起的万分比整数，范围 1–9999。已有中途路点继续支持 `point` 格式，便于兼容旧存档及共享合流处的拦截位置。两种锚定形式互斥。放置、滑动或移除盾牌均保持路点、路段、行程顺序与长度不变。滑动仅替换站位表，沿用已有的路网、路线和编队。斜路上拖回原始坐标时恢复精确进度，不增加撤销记录。调整真实路点时，段内地面位保持相对进度。

滑动先处理格心吸附，再用点积投影到道路。临近路点才比较相连的路段，在交叉但未连通的路线上不会跳线。地图中直接命中已有路点时允许在该处设防。战斗初始化时按每条路线实际经过路段的次数建立拦截距离表，每个目标依距离顺序消耗各次拦截机会。点位模式只在经过共享路段或同一个设防路点时共享阻挡容量。[空间模式](#spatial)也能拦住邻路目标。地图标记和目标的纵向进度采用同一整数插值。并排和散列队形还会产生横向偏移，见决策 013。

高台独占一个点，不参与拓扑和可达性计算。移动路点、移动高台、改路和加载文件共用 `RoadNetwork.CheckLayout`。高台到线段的最短距离用平方和叉积比较，端点外改用端点距离，恰好 75 个坐标单位时允许放置。部署点、入口、核心之间至少 100 个单位。位置和战斗参数都保留整数精度，界面负责单位换算。

## 决策 010 · 地图决定位置，玩家决定单位

[DeploymentSite](../src/Core/Content/RoadBlocks.cs) 只保存局部 ID、地形与锚点。v3–v11 只接受 `ground` 和 `platform`，拒绝单位 ID、时长、射程等额外字段。站位编辑和推荐无需引用模拟器或单位名册。[Defender](../src/Core/Simulation/Defender.cs) 描述只读单位定义，`Roster` 提供四个内置单位，外部卡见[启动快照](#pack-snapshot)。同一地形增加可选单位不改变站位格式。

| 单位 ID | 位置 | 行为 |
| --- | --- | --- |
| `base:snare` | 地面位 | 迟滞陷阱，费用 60，耐久 12，最多拦一个目标 60 帧，无伤害 |
| `base:guard` | 地面位 | 决斗员，费用 100，耐久 10，间隔 24 帧，前摇 5 帧 |
| `base:beacon` | 高台 | 信标塔，费用 120，耐久 8，射程 205，间隔 17 帧，前摇 2 帧 |
| `base:watch` | 高台 | 瞭望塔，费用 140，耐久 10，射程 360，间隔 30 帧，前摇 4 帧 |

每场 `Battle` 独立持有单位实例、出手次序（`DeploymentOrder`）、冷却与拦截关系。`Deploy` 检查位置、地形、单位身份和交易条件。原位替换保留顺序，`Withdraw` 后重新部署排到末尾。[LoadoutPanel](../unity/Assets/_Project/Runtime/BattleView/LoadoutPanel.cs) 在战前、战中和暂停时均可按 3D 标记或编号选位、预览射程、点卡片换防。命令行按 `位置ID=单位ID` 设定初始阵容，仅写位置时选本关该地形允许的首项。

读取 v2 时先按原规则校验 `block.holdTicks`（1–300）与 `platform.range`（50–800），再将 `block` 映射为 `ground`，只保留位置。读取和试玩不写盘。首次覆盖保存旧文件时，[DraftLibrary](../src/Host/Storage/DraftLibrary.cs) 通过 `File.Replace` 在同目录留下带唯一后缀的 `.v2.bak` 原文备份，同时按当前内容写出相应的 v3–v11 格式。另存副本保留原文件。

旧图的局部数值不会成为玩家阵容的一部分。历史回放仍用显式单位定义验证。双汐汇流原两塔射程为 205 和 215，改用两座 205 信标塔后，旧版胜利帧从 592 变为 594。折光湾原推荐塔射程 360、间隔 17 帧，改用信标塔后旧版胜利帧从 314 变为 334。[潮闸](../examples/tidegate.json) 原有的 100 与 99 射程边界仍在测试中验证。加入前摇后选瞭望塔时，迟滞陷阱和决斗员分别在第 224 和 164 帧获胜。

## 决策 011 · 固定工具区和可伸缩工作区

[PanelSettings](../unity/Assets/_Project/UI/Panel.asset) 采用恒定像素尺寸。管理页把目录、预览、列表按三栏排列，外栏分别固定为 226 和 260 像素。编辑页工具栏和检查器分别固定为 84 和 318 像素。横向剩余空间分给中央预览或画布。纵向工具内容超出时使用各自的滚动容器，画布按可用高度重算地图比例。工具按钮、字号和点选范围不随整窗等比缩放。

[WorkbenchSmoke](../unity/Assets/_Project/Runtime/WorkbenchSmoke.cs) 在运行中将可用区域缩窄 80 像素、缩短 48 像素，测量两栏宽度、按钮、地图卡片、输入框尺寸和画布变化，再还原并检查位置。路网战斗的 3D 相机持续为右栏留出 288 像素，开战和暂停不改变取景。战场编号通过相机投影定位，密集处会隐藏可能遮住点位的编号，右栏仍可访问全部位置。

[八位部署回归](../unity/Assets/_Project/Runtime/SiteSmoke.cs) 从潮闸补足 8 个位置，战前试购两排单位并全退后三格，再用初始 400 买前五格。用正式收入补齐其余三格，第 779 步还差 10，第 780 步正好付清总价 660。暂停后撤回最后一名决斗员得 50。返回编辑后撤销等待和加点，比较原草稿与保存文件。

## 决策 012 · 路线编排与道路拓扑

[RoadPlan](../src/Core/Content/RoadPlan.cs) 把路线和波次组成一份只读快照。自由路网在推荐模式下生成临时编排，也可以独立锁定路线和编队。即使暂时缺少部署点，编排仍可编辑。进入战斗时，预览和传统显式路网都提供同一种 `RoadNetwork`，沿用决策 007 的时钟与排序。模拟器无需了解编排界面。

- [草稿 v4](../schemas/draft.v4.schema.json) 保存有序入口、带名称的路线及波次。[可玩格式](../schemas/stage.v4.schema.json) 还要求显式站位非空，自动推荐是否可用由运行时检查。两个格式沿用 v3 的位置、道路、站位和编队约束。路线 ID 保持稳定，显示名称在同图内唯一，最长 32 个 UTF-16 代码单元。显示时禁用富文本。
- v4 每条路线从已声明入口沿有向道路连续到达核心，允许只采用全部走法中的一部分，未使用的入口和道路保留。传统显式路网用正向和反向可达性保证备用道路也处于入口通往核心的路径上。自由路网仍检查整张图的连通性和无环性，手选时跳过组合枚举。手动编排与部署点自动推荐互相独立。路段拆分会同步扩展每条引用路径，删除无关道路会重排下标。被引用的道路、入口和核心受保护。
- [PlanEditor](../src/Core/Content/PlanEditor.cs) 拒绝删除仍有编队使用的路线。删除其他路线时，跨波次修正组内引用。每波至少有一组，地图至少一波。离开自动推荐时可以采用全部建议，也可只保留手选的第一条路线和一个默认编队。恢复自动编排可撤销。
- 读取 v2、v3 显式路网时从路线首点推导有序入口，默认显示名取路线 ID。旧版仍检查全部道路被路线覆盖。采用手动编排或修改编排时默认启用 v4，新增波形见决策 013。v3 的普通路网编辑、传统参数微调和自动推荐保持 v3。恢复自由路网的自动编排也回到 v3。旧版客户端无法读取 v4。
- [PlanCanvas](../unity/Assets/_Project/Runtime/Studio/PlanCanvas.cs) 暂存用户选择的路段序列，完成后一次提交。[WaveTimeline](../unity/Assets/_Project/Runtime/Studio/WaveTimeline.cs) 的零点是本波开始，圆点对应各组出发时刻。按下时冻结比例，拖动中只显示偏移，松手写一次，丢失捕获时回滚。松手时若落点距刻度不超过 1 像素，则取刻度的准确帧，抵消标签与指针取整误差。仅点选不移动不会改动延迟。调整波次顺序时等待跟随波次，编队顺序用于同帧裁决。
- [钟楼港](../examples/bellport.json) 用两个入口、三条支路和三条指定路线验证部分采用。迟滞陷阱配两座信标塔在第 805 帧获胜，11 个目标中击退 10 个，核心生命剩 3。[PlanSmoke](../unity/Assets/_Project/Runtime/PlanSmoke.cs) 通过真实面板的命中测试和指针事件走完选路、重选、拖动、保存、重开与试玩。

## 决策 013 · 波形预设与逐人出发

[SpawnGroup](../src/Core/Content/SpawnGroup.cs) 保存编队参数，`At(i)` 返回第 i 个敌人的敌种、路线、相对本波开始的逻辑帧和横向偏移。时间轴、出发预览和战斗共用这份计算。每个 `Wave` 在构造时展开最多 100 条 `Departure`，按逻辑帧稳定排序。同帧按编队顺序，同一排先负偏移再正偏移。战斗逐帧消费，分别分配 ID、生命、路程和阻挡状态。

- 单列居中，双人并排使用 ±25 个坐标单位。交替从双人开始，再派一名居中目标，如此循环。间隔按排计算。`count` 始终为实际人数，双人排不拆分，交替队人数除以 3 的余数只能为 0 或 2。编辑器用排数控制两种编队，替换预设和换散列各占一步撤销。
- 散列用 `seed` 和组内序号独立计算时间与位置。第一人固定在编队延迟处，之后各人在标称时刻前后最多浮动 ⌊间隔 / 3⌋ 帧，横向偏移为 −25 至 25。间隔为 1 或 2 时仅横向变化。改数量、换路、平移时间轴都不打乱已有排列。整数采样算法由固定向量测试约束，变更会影响回放。
- [RoadRoute](../src/Core/Content/RoadNetwork.cs) 在路程前后各 25 单位取样，用两点的连线求局部法向，依据偏移计算射程判定位置、模型和弹道端点。走过的距离、抵达时间和点位拦截仍按中心线计算，空间接敌采用偏移后的位置。同排同时到达空闲的内置地面位，先处理的一人占位，另一人继续前进。外部定义按[实际容量](#spatial)接纳。
- [草稿 v5](../schemas/draft.v5.schema.json) 与[关卡 v5](../schemas/stage.v5.schema.json) 继承 v4 路线和站位规则，所有编队显式给出 `pattern`，仅散列包含 `seed`。读取 v2–v4 默认单列。全地面编排只用默认敌种时，存在非单列编队则写 v5，切回全单列的手动编排写 v4。
- [叠浪堤](../examples/breakwater.json) 在第 0、200、400、600 帧启动四队，第 811 帧派完 24 人。[核心测试](../tests/Core.Tests/PatternTests.cs) 比较逐帧出发与站位，[工坊回归](../unity/Assets/_Project/Runtime/PatternSmoke.cs) 验证点选、调整排数、散列换组、撤销和实战。迟滞陷阱加两座信标塔拦截 11 次，第 1072 帧获胜，生命 5。

## 决策 014 · 空中路线与对空判定

- 飞行由编队选择的 [RoadRoute](../src/Core/Content/RoadNetwork.cs) 决定。同一入口可同时供地面与空中使用。航线只引用入口与核心，控制点属于航线本身。移动端点会重建曲线，增删道路不改变弧度。纯空中入口可没有出边，核心可只接航线。若入口另有地面支路，仍检查断路和环路。自动推荐不会在航线上生成地面位。纯空中编排在航程约三分之一和三分之二处向左右各看一格，选取附近可用的格心推荐高台。
- [AirPath](../src/Core/Content/AirPath.cs) 无控制点时按直线插值，1–8 个控制点时逐段求二次贝塞尔曲线，相邻弧段在两个控制点的中点衔接。每段采 32 个等参数间隔，保留 1/1024 个坐标单位的精度累加弦长。按行进距离二分查表，跳过零长段。工坊、命中判定和 3D 视图共用同一位置函数。两翼的横向偏移沿用编队规则。
- [RoadBattle](../src/Core/Simulation/RoadBattle.cs) 不为航线安排拦截点。飞行敌人无法占据地面位，攻击机只在前摇时停飞。[Defender.CanHit](../src/Core/Simulation/Defender.cs) 仅允许远程攻击命中空中目标。射程按塔到目标实际投影的水平距离判断，计入编队横向偏移。[FlightView](../unity/Assets/_Project/Runtime/BattleView/FlightView.cs) 在表现层抬高机体并显示投影，飞行高度不进入模拟。
- [草稿 v6](../schemas/draft.v6.schema.json) 与[关卡 v6](../schemas/stage.v6.schema.json) 沿用 v5 编队，单条路线在 `roads` 与 `air` 之间二选一。后者保存 `entry` 和有序的 `controls`。全部使用默认敌种且包含航线时写 v6，删掉最后一条航线后按波形选择保存版本。v1 方格规则保持不变。
- [掠风港](../examples/skyreach.json) 航线长 14.66 格，直飞为 13 格，地面绕行 23 格。第 239 帧一名飞行敌人与被决斗员拦下的敌人投影重合。[核心回归](../tests/Core.Tests/AirRouteTests.cs) 与[工坊回归](../unity/Assets/_Project/Runtime/AirSmoke.cs) 验证两类目标互不阻塞。迟滞陷阱加两座信标塔命中空中目标 28 次，拦截地面目标 6 次，第 988 帧获胜。

<a id="combat-replays"></a>
## 决策 015 · 编队敌种、实例战斗与单局经济

- [敌种目录](../src/Core/Content/EnemyCatalog.cs) 以稳定 ID 标识突袭兵、重装兵、滑翔机和攻击机。[v7 草稿](../schemas/draft.v7.schema.json)和[关卡](../schemas/stage.v7.schema.json)逐队填写 `enemy`，一队一种，地空必须匹配路线。旧图按道路和航线分别补突袭兵和滑翔机。工坊跨地空换路会改用新路线的默认敌种，整次操作可撤销。只用内置单位、默认规则且没有教学与触发器时，非默认敌种需要写 v7。`SpawnGroup` 展开为 `Departure` 时保留敌种，战斗从出发记录生成实例。
- [战斗](../src/Core/Simulation/Combat.cs) 在起手时锁定实例，前摇结束且仍满足条件时命中一次。取消不会重置间隔，撤回、阵亡和替换都会解除对旧实例的锁定。路网远程起手按水平中心距，锁定后目标圆盘完全移出射程才脱靶。攻击机命中或取消当步恢复移动，冷却期间继续飞。四名内置守方的半径均为 20，除陷阱外攻击力均为 1。
- 地面近战先核对守方实例、被挡者与双方的占位关系。决斗员和它实际拦住的敌人在这段关系内视为接触。编队的横向位置仍然影响远程射程与表现。这样可避免[有效占位却互相够不到](pitfalls/README.md#step48-combat)。陷阱按时释放，敌人攻击陷阱仍按双方半径之和加攻击距离检查。所有攻击继续受自身能力、时钟、实例生命和锁定约束。
- [单局经济](../src/Core/Simulation/BattleEconomy.cs) 默认初始 400，每 30 步入账 10，余额最高 2400。按调用顺序在两步间同步处理输入。报价只读，执行时重验。战前主动撤回全退，开战即改为原价的一半向下取整，阵亡不退。原位替换按退旧买新的净额一次结算，最后封顶。重复部署不扣款、不刷新。波间有收入，暂停时仍为 `Running`，可交易且不计时。终局禁止交易，重置恢复初值。
- [成对回放](../tests/Core.Tests/CombatReplayTests.cs) 使用同一地图和付费阵容，分别核对旧版守方的首次命中与终局，以及当前守方锁定同一目标和延后命中的时刻。九组标准回放的首次差异均为前摇。信标延后 2 帧，瞭望延后 4 帧。首差按从零开始的逻辑帧计，结局按已完成步数计。

| 关卡或阵容 | 旧命中 / 新锁定 | 新命中 | 旧结束步 → 新结束步 |
| --- | ---: | ---: | ---: |
| Tideway | 32 | 34 | 393 → 395 |
| 双汐汇流 | 58 | 60 | 594 → 665 |
| 灯塔湾 | 42 | 44 | 551 → 553 |
| 折光湾 | 145 | 147 | 334 → 336 |
| 钟楼港 | 141 | 143 | 801 → 805 |
| 掠风港 | 37 | 39 | 984 → 988 |
| 叠浪堤 | 20 | 22 | 1070 → 1072 |
| 潮闸 · 陷阱与信标 | 36 | 38 | 160 → 162 |
| 潮闸 · 决斗员与瞭望 | 9 | 13 | 160 → 164 |

塔的前摇期间，仍在行进的敌人可能先抵达地面位。钟楼港和叠浪堤的阻挡次数分别从 8、10 增至 10、11。双汐汇流第二波起点从 248 移至 250。原来 10 号在逻辑帧 559 被击退，11 号随后被拦。现在 11 号在 561 越过闸口，10 号到 563 才被击退，导致少击退一人、核心少 1 点生命。命中从 44 次变为 42 次，阻挡从 7 次变为 10 次。

[独立历史测试](../tests/Core.Tests/Pre34HistoryTests.cs) 还核对了 Tideway、灯塔湾中目标移出八邻格后的补击，折光湾和潮闸的单波延迟，钟楼港与掠风港的两波累计延迟，以及叠浪堤 20 号先抵达闸口再被击退的时序。掠风港仍有 28 次对空命中和 6 次地面拦截。潮闸的决斗员首击节奏不变。上述九组都保持胜利。横风渡、弦月岬是新增 v7 关卡，分别用两种结局验证，不纳入 S0 差异统计。

补充阵容也保留原输入。双汐汇流撤去地面位，第二波推迟 2 步，失败从 663 步变为 665 步。潮闸只换瞭望，胜利从 220 步变为 224 步。只换决斗员时，信标延后命中，仍在第 160 步胜。掠风港只上决斗员仍在第 639 步败，站位、命中和生命记录一致。另见[两波原创直路复算](workshop-gap-assessment.md#z-review)。

[方格图练习](creator-guide.md#对照结果)里，空部署仍在第 304 步失败。把生成间隔缩短到 15 时，仍在第 314 步失守并击退 4 人，命中却从 22 减为 20。两次少掉的命中都涉及 6 号。21 格信标在逻辑帧 185 锁定，187 结算时对方已离开八邻格。24 格信标在 297 锁定，298 对方到达核心，早于预定命中帧 299。两种间隔下把 21 和 24 的部署顺序对调，终局结果各自不变。

<a id="combat-hosts"></a>
## 决策 016 · 战斗界面与跨端核对

[TidewayPlayer](../unity/Assets/_Project/Runtime/TidewayPlayer.cs) 在两次 `Step` 之间同步提交操作。面板用 `QuoteDeploy`、`QuoteWithdraw` 和 `QuoteToggleTower` 的可用性、净额与差额显示价格，执行时由模拟器重新判定。`Balance` 与 `NextIncomeTick` 驱动现款和进度。`IsPaused` 与 `State` 分开读取，暂停不积累欠步。胜负结算后停用交易。阵亡时撤销选中状态，补位需要重新选点。

[BoardView](../unity/Assets/_Project/Runtime/BattleView/BoardView.cs) 按 `InstanceId` 同步模型，用 `PreviousPosition` 和 `Position` 插值。地面阻挡看 `HeldAt`，停飞要结合 `Attack` 与 `LastAdvance`。[CombatView](../unity/Assets/_Project/Runtime/BattleView/CombatView.cs) 根据 `HealthRatio` 画耐久条，根据前摇和目标实例画瞄准线。仅 `Hit` 触发命中特效，撤换后不把旧特效画到新实例上。表现回调不能写入结算。

在[弦月岬](../examples/moonhook.json)上，[纯 C#](../tests/Core.Tests/MoonhookTests.cs) 独立调用战斗接口，[Windows Player](../unity/Assets/_Project/Runtime/MoonhookSmoke.cs) 通过真实按钮和宿主时钟执行相同的操作。两边只共用[只读记录器](../unity/Assets/_Project/Runtime/MoonhookTrace.cs)，不共用输入驱动。每帧记录实例顺序、耐久、锁定、冷却、位置、位移、阻挡、余额和终局，另按发生顺序记录命中与部署事件。`check.ps1` 产生 .NET 参考，`unity.ps1 Studio` 比对 1× 全轨迹。2×、4× 按各自步数成批推进，停在相同的输入与观察边界。

| 已完成步数 | 操作与观察 |
| ---: | --- |
| 0、30 | 战前买决斗员，收到第一笔收入后在 2 号位买信标塔，余额 190 |
| 145 → 146 | 7 号攻击机命中，决斗员耐久降至 8，攻击机当步复飞 |
| 158 → 159 | 撤回拦住 2 号突袭兵的决斗员，突袭兵前进，再放陷阱 |
| 235 → 236 | 在命中边界暂停，信标换瞭望，余额 240 → 160。旧锁定取消，攻击机复飞，新塔仍有 10 耐久 |
| 244 → 245 | 陷阱被摧毁，6 号重装兵当步前进，余额仍为 170 |
| 246、495 | 3 号位增援信标塔，余 50。本局第 495 步失守，击退 2，拦截 3，余 130 |

固定布阵与换防局分开验证。当前观测到决斗员和双信标开局不换防，第 512 步胜，空部署第 424 步败。示例验收检查正常结算、交易锁定和同输入一致性，允许后续数值调整改变结局。封顶测试只改临时副本，把核心生命调到 100，第一队改为 25 人、间隔 300。第 5999 步余额 2390，第 6000 步到 2400。再过 30 步仍是 2400。买信标后经过 360 步回满，换瞭望后余 2320。测试不改正式价格、上限或存档。

<a id="distribution"></a>
## 决策 017 · Windows 包的内容边界

场景显式引用 11 张工坊示例，其中两张来自基础包（启动用的 Tideway 和双汐汇流），九张来自示例包。潮湾截击的地图与单位包均为场景引用的文本资产，随 Player 资源分发。构建检查逐字节核对这两份文本与 [4.8 内容源](../content/step48)。[打包入口](../tools/package.ps1)收录指定的 Windows 运行文件、[说明](play.txt)和十份带 `examples:` 公共 ID 的独立 JSON。灯塔湾、横风渡与岔口哨所通过独立文件提供。遇到链接、未审核的运行文件或自研程序集里的本机绝对符号路径会停止。个人草稿、开发资料和验收产物不作为打包输入。

即使不分发 PDB，编译器仍会把符号文件的位置写入 DLL。[Windows 构建](../unity/Assets/_Project/Editor/ProjectBuild.cs)只在编译 Player 时把当前项目目录映射到相对路径，结束时恢复原编译参数。升级 Unity、增加插件或示例时需重新审核允许的路径，并通过 `-PlayerDirectory` 在独立解压目录复测。

## 决策 018 · 草稿诊断、引用与路线预览

[DraftDiagnostics](../src/Core/Content/DraftDiagnostics.cs) 按当前不可变草稿查询。`Inspect` 只列出阻止试玩的问题，沿用 `IsPlayable` 的判断。自由路网编译时收集独立断头、没有来路的点及环路，每个成环的强连通分量给出一个代表点。缺少入口或核心时先提示补齐标记。旧接口 `Issue` 与 `ProblemPoint` 保留首项语义。拒绝删除被占用的路线等操作只给即时反馈。

[工坊定位](../unity/Assets/_Project/Runtime/Studio/RouteInspection.cs) 保留选中的 `DraftProblem`，缺入口和缺核心都没有路点 ID，仍可分别选中。切换页面或草稿快照时清除选择。`RouteUses` 以区分大小写的 ID 查当前波次和编队，内部索引从零开始，显示编号从一开始。预览把滑块百分比换算为路程，调用 `RoadRoute.PositionAt`。换路线或修改草稿后从起点重新预览，全程不推进战斗。

`StageDraft.TryParse` 的诊断重载在失败时返回空草稿、版本 0 和结构化问题。无法可靠定位时保留空字段或 `InvalidData`。[读取界面](../unity/Assets/_Project/Runtime/Studio/StudioDiagnostics.cs) 区分文件访问异常与内容校验失败，按纯文本显示可用信息。只有读取成功才发放文件修订凭据。v1–v7 的字段约束沿用原约定。

## 决策 019 · 路网关卡规则与开局

[StageRules](../src/Core/Content/StageRules.cs) 在内容层只保存初始余额和规范顺序的守方 ID。默认 400 点，按迟滞陷阱、决斗员、信标塔、瞭望塔排序。单次 `DraftEditor.SetRules` 同时校验两项并建立一个撤销项。相同集合换序不记历史。草稿、可玩关卡和战斗共享不可变快照。方格 v1 仍按原规则放置信标。

[路网读写](../src/Core/Content/RoadJson.cs) 在不含包引用、教学与触发器且任一规则非默认时写 [v8](../schemas/draft.v8.schema.json)。顶层 `rules` 仅含各一次的 `initialBalance`（0–2400 整数）和 `defenders`（v8–v10 为 1–4 个不同的内置 ID，v11 可选[包内单位](#pack-snapshot)）。v1–v7 拒绝附带该块。全默认 v8 再保存时退回所需格式。自由草图省略 `sites` 表示自动站位，省略成对的 `routes` 和 `waves` 表示自动编排。手动编排保留 v7 形状。无显式入口的固定路网沿用 v3 形状。未完成的草图允许保存，只有校验通过的 [Stage](../schemas/stage.v8.schema.json) 可以进入模拟。重复字段和非法取值可能共享错误码和字段路径，导入建议同时说明唯一性与有效值。语法错误和未知 ID 独立处理。

[Battle](../src/Core/Simulation/Deployment.cs) 按地形和名册筛出 `AllowedDefenders`，缺款仍可预览。购买和替换都要重新核验，名册外的同地形单位返回 `NotInRoster`，无报价且不成交。战前可购买，开始波次保留已购实例。重置清空部署并恢复本关余额。全图无匹配站位时仍允许试玩，界面建议回工坊调整。只有实际存在高台且名册有塔时才建议用塔对空。

[码头演练](../examples/quay-drill.json) 初始 210，零预部署，首队延迟 60 帧。[交易回归](../tests/Core.Tests/Step41BattleTests.cs)和[面板回归](../unity/Assets/_Project/Tests/EditMode/Step41PlayerTests.cs)核对买信标后余 90、第 29 步暂停仍差 10、第 30 步到账后买决斗员余 0。示例只要求能正常结算。历史回放与弦月岬逐步对照继续执行。

<a id="player-actions"></a>
## 决策 020 · 本局操作与敌情

[Battle](../src/Core/Simulation/Battle.cs) 为每局分配一个 [PlayerActions](../src/Core/Simulation/PlayerActions.cs)。新建或重置都会更换这个引用。地图、站位与实例编号在另一局可以重复，因此接收结果时先检查 `Source` 对应当前 `Battle.Actions`，再读 `Kind`、`Accepted` 和具体字段。旧来源返回 `StaleRun`，结算回调重入返回 `Busy`。动作在调用时同步处理，不插入模拟步，也不依赖 UI 回调才能完成。

| 操作 | 入口与可用条件 | 结果与反馈 |
|---|---|---|
| P01 主动查看 | 路网准备或运行时，含暂停，点波次旁的 **查看敌情** | `ViewIntel` 校验预期波号，面板显示整波计划。准备期有效查看记录一次开场事实，不开战 |
| P02 筛选 | 面板中点全部或指定入口 | 按入口点 ID 精确匹配，按原组顺序显示路线名、标识、地空、敌种和人数。合法空入口回 `NoGroups` 和空快照，未知入口回 `UnknownEntrance` |
| P03 换波 | 战斗推进，面板仍开着 | 保留入口，通过 `QueryIntel` 纯读刷新。等待期显示下一波计划。旧波请求回 `StaleWave`，刷新不记主动查看 |
| P04 关闭 | **关闭** 或面板内 Esc | 保留选位、速度和暂停状态。打开时停用下层，关闭时恢复焦点，并拦截关闭帧的地图点击 |
| P05 确认开战 | 准备期单击 **开始波次** | `ConfirmStart` 与旧 `Start` 共用判定。默认允许空场、战前购买或直接开始。重复确认回 `WrongPhase`。按钮屏蔽刚开战时的连续第二击 |
| P06 查看前置条件 | 显式构造 `new Battle(stage, requireOpeningIntel: true)`，或在教学中确认目标后查看 | 未满足时返回 `IntelRequired`，提示先查看敌情。查询、等待、选位、购买和空入口不能解锁。有效查看后仍需另点开始。重开清除查看记录 |
| P07 选位 | 路网准备、运行或暂停时点击站位、战场编号或侧栏编号 | `SelectSite` 返回稳定站位 ID 和已有驻守信息。默认预选首位、悬停和刷新不发命令 |
| P08 取消 | 有选位时点 **取消选位** | `CancelSelection` 确认当前站位，界面清除高亮、预览与卡片，驻守和现款不变 |
| P09 交易 | 有选位且允许交易时，点单位卡或 **撤回** | `Deploy`、`Withdraw` 重新报价。部署与换防返回新实例，撤回带走原实例信息。换防保持顺序。拒绝不成交，缺款显示差额 |
| P10 控制与返回 | 战中独立点击暂停、继续，试玩切换速度，R 重置，终局重试，面板外 Esc 返回 | 暂停沿用 `SetPaused`。重置清面板和旧手势。终局关闭敌情及交易。首页和编辑试玩各自返回原处，F5 只在工坊发起试玩 |

[WaveIntel](../src/Core/Simulation/WaveIntel.cs) 从当前波的 `Groups` 建立只读快照，保留原组索引和重名路线的 ID。入口取路线首节点，即使纯飞行路线没有道路也能定位。已出发和已击退人数不从计划中扣除。`null` 入口代表全部。准备期有效查看记录 `OpeningIntelViewed`，教学还会在指定步骤解锁开战。运行期查看不会补记。普通试玩采用自由开战，图内教学配置只在选择教学后约束操作。v1 沿用方格购退，隐藏路网操作，拒绝强制查看的构造。

[IntelPanel](../unity/Assets/_Project/Runtime/BattleView/IntelPanel.cs) 管理筛选、滚动与焦点。[BattleButtons](../unity/Assets/_Project/Runtime/BattleView/BattleButtons.cs) 记录按下时的绑定和手势版本。取消、改选、阵亡、重开或换局后松开旧卡不能补买。[TidewayPlayer](../unity/Assets/_Project/Runtime/TidewayPlayer.cs) 在控件更新后通过 `ActionProcessed` 同步交付结果。成交依据是本局成功结果中的 `SiteId`、`DefenderId`、`InstanceId` 与 `Change`。`TradeRejected` 保留执行时的报价，允许报价而最终未提交时返回 `CommitFailed`。报价预览、取消选位和阵亡都不会产生成功交易。

[核心边界](../tests/Core.Tests/Step42C2IntelTests.cs)以钟楼港第 380 步切波、第 425 步等待结束作对照。[EditMode](../unity/Assets/_Project/Tests/EditMode/Step42PlayerTests.cs) 覆盖双语反馈、失效手势和开战条件。[独立客户端操作](../unity/Assets/_Project/Runtime/PlayerActionSmoke.cs) 结合相机投影与真实控件核对两种试玩入口、遮挡、跨波与暂停交易。[键盘对照](../unity/Assets/_Project/Runtime/MoonhookSmoke.cs)使用 Unity 虚拟设备，保留普通窗口输入作为独立验证。

## 决策 021 · 可选教学与战斗结算分离

未配置教学的地图中，仅首页直接试玩内置码头演练时保留原入口。宿主核对内置路网对象的引用，避免同 ID 副本误入。点击后用 [Battle.CreateTutorial](../src/Core/Simulation/Tutorial.cs) 的三参数重载新建战斗，校验高台 `post`、地面位 `gate` 和所需名册。其他路网可采用[图内配置](#authored-tutorial)。

- **输入**。`TutorialStatus` 随局创建。确认命令带预期步骤。查看敌情和开战分开处理，指定部署走原报价和成交路径，成功后记录实例。首次拦截读取本局决斗员的实际占用。重置替换操作来源和教学状态，[指引面板](../unity/Assets/_Project/Runtime/BattleView/TutorialPanel.cs)切换步骤时取消旧手势，按相机投影定位目标。
- **走时**。`IsPaused` 合并 `PlayerPaused` 和 `PausesClock`。开战后等信标塔、够钱后等决斗员、首次拦截讲解及运行中的异常恢复会停时。只切换玩家暂停不会解除教学停时。每步结算后检查边界，宿主停止批量推进并丢弃多余时间。
- **结果**。同一步先检查失守、已绑定目标丢失和胜利，再检查收入和拦截。无法部署、目标丢失、提前胜利或失败均进入可重试、可返回的恢复提示，保留战斗实际阶段。正常胜利后锁定交易。`InspectGuard` 校验站位及实例，再只读展示耐久、拦截占用和战中名义退款。最后确认仅放行结果。

[核心差分](../tests/Core.Tests/Step43C2ClockTests.cs)和[客户端检查](../unity/Assets/_Project/Runtime/PlayerActionSmoke.cs)用同一张图核对第 30 步能买决斗员、第 154 步首次拦截和第 322 步胜利。这些数字仅用于回归，推进条件来自当局状态。

<a id="authored-tutorial"></a>
## 决策 022 · 地图保存教学目标，战斗持有进度

作者可以换地图、改站位和说明，玩家仍能跳过教学。为此，[TutorialPlan](../src/Core/Content/TutorialPlan.cs) 只保存固定模板所需的四个局部引用和五段纯文本。不引用外部单位时，单独启用教学使用 [v9](specs/content.md#tutorial-map)，与触发器并用时写 [v10](specs/content.md#stage-triggers)，沿用现有路网、规则与编排。文件不存步骤进度、时钟、实例或执行脚本。旧图不需要补字段。

- **编辑与校验**。[工坊面板](../unity/Assets/_Project/Runtime/Studio/StudioTutorial.cs)一次应用整份配置。编辑器比较操作前后的角色及站位类别，在同一快照清除失效绑定，避免同名新对象接手。几何预览继续支持修图和采用推荐。可试玩性额外由[草稿诊断](../src/Core/Content/DraftDiagnostics.cs)核对实际编队、名册和首塔资金。作者仍需实战确认能发生拦截。
- **进入与重试**。[试玩宿主](../unity/Assets/_Project/Runtime/TidewayPlayer.cs)在目录或编辑器传入的当前关卡上判断资格，优先使用图内配置。单参数工厂将其交给决策 021 的同一套进度控制。重试保留本图计划，重建当局状态。普通构造和 CLI 维持自由操作。
- **显示与验证**。[指引面板](../unity/Assets/_Project/Runtime/BattleView/TutorialPanel.cs)投影实际入口、核心和站位，语言切换只影响系统提示。用[岔口哨所](../examples/forkwatch.json)的第二入口和道路中段排除固定索引。[独立客户端联测](../unity/Assets/_Project/Runtime/AuthoredSmoke.cs)从外部样例导入，分开记录旧教学与新地图的[检查点](specs/battle.md#tutorial)。

<a id="battle-facts"></a>
## 决策 023 · 内部先处理整批，外部订阅事实

战斗动作仍通过 [PlayerActions](../src/Core/Simulation/PlayerActions.cs) 校验。一个命令成功或一步结算完成时，[Battle](../src/Core/Simulation/Battle.cs) 把这一批[不可变事实](../src/Core/Simulation/BattleFact.cs)交给[规则匹配器](../src/Core/Simulation/TriggerRuntime.cs)。内部先处理完整批次，再由当前对局的 `FactCommitted` 依次通知订阅者。通知期间拒绝重入，订阅者抛错不会撤销已提交的匹配，未投递的通知不会在下个操作重放。旧的攻击和部署表现回调仍用于表现，不能替代提交边界。没有全局事件总线，不把 Unity 对象或订阅函数写入地图。

`Shot`、`Hit`、`DeploymentChanged` 保留原调用时机。若订阅者抛错，该次多播调用会在出错处停止，后续通道与内部结算继续。`FactCommitted` 抛错时停止该批余下的外部事实投递。操作完成后用原调用栈报告第一个外部异常，内部异常直接向外传递。这样能让死亡清理、收据失效、经济和提示匹配完成，避免[致死后退款](pitfalls/README.md#step48-combat)。[玩家宿主](../unity/Assets/_Project/Runtime/TidewayPlayer.cs)在步号已推进时扣除该步并同步界面，遇到暂停或结束清空余量，向上报告异常。

[地图规则](specs/content.md#stage-triggers)只保存作者的顺序、筛选与动作参数。每局保留每条规则的首次命中，确认使用当前提示对象。玩家手动暂停与规则等待独立。正常结算优先于新提示。选择基础防守教学时仍由固定模板控制时钟，避免两个流程互相等待。CLI 在步边界逐条确认并记下规则 ID 与发生步。

[工坊接线](../unity/Assets/_Project/Runtime/Studio/StudioTriggers.cs)将工作台副本一次提交给编辑器。[单位图鉴](../unity/Assets/_Project/Runtime/Studio/UnitLibraryPanel.cs)只读现有名册和敌人定义。[玩家提示](../unity/Assets/_Project/Runtime/BattleView/TutorialPanel.cs)读取当局提示和站位，界面关闭或重建不推进对局。相机、场景外观可消费只读通知。有伤害、通行或胜负后果的行为必须在核心另定义判定与顺序，当前规则未开放此类动作。

<a id="pack-snapshot"></a>
## 决策 024 · 由宿主读取单位包，一次启动共用一个目录

[文件扫描](../src/Host/Storage/PackFiles.cs)和[安装结果](../src/Host/Storage/InstalledPacks.cs)由 Unity 与 Sim 共用的 Storage 提供。宿主负责文件边界、编码和原始字节摘要。内容层只接收文本与摘要，构造[不可变单位目录](../src/Core/Content/UnitCatalog.cs)。同一包 ID 出现多次会隔离冲突提供者。依赖方随其必需依赖一起判定，其他包独立加载。判断按包 ID 排序，包内保留作者顺序。

[草稿库](../src/Host/Storage/DraftLibrary.cs)持有启动结果。图鉴、路网示例、新图、导入、历史和试玩沿用同一快照。有外部引用的草稿不能直接换绑。读盘先核 [v11 依赖闭包](specs/unit-packs.md#map)，失败不给修订凭据。保留文件、说明缺少的包和位置，重启后按原文重试。地图只保存实际依赖，安装新包不会给旧图增加可买成员。

宿主可从场景资产提供一个自足的发布包，与用户目录共同解析为这份目录快照。潮湾截击使用这条路径，旧版导入副本仍通过同一 ID、版本和原始摘要解析。提供者优先级及冲突诊断见[单位包规格](specs/unit-packs.md#host)。

战斗按名册为外部守方创建本局专用卡片，内置卡沿用原对象。价格取自同一目录，不能用自造对象或另一局的外部卡成交。编队持有实际敌人定义，展示组不参与战斗引用。回放记录所需包的版本与摘要，CLI 和玩家独立发出操作。[两端验收](specs/verification.md#pack-replay)还会核对成交、每步实例与事实。

<a id="spatial"></a>
## 决策 025 · 阻挡关系和攻击落点归模拟层维护

[单位包 v2](specs/unit-packs.md#combat-v2)只增加能力参数。地图沿用 v11，旧包不补字段。由本局名册一次决定是否需要空间裁决。保留纯点位的原始步序，避免购买一名远处守方改变已经开始的争抢。

- [SpatialContacts](../src/Core/Simulation/SpatialContacts.cs)把本步的道路经过和进入圆的时刻合并排序。先提出候选，再检查剩余容量和敌人归属，最后只消费实际走过的路程。带编队偏移的折线可能在一步内穿过并离开同一个圆，单看两个端点会漏拦。
- [Deployment 与 Runner](../src/Core/Simulation/Combatant.cs)保存按接敌顺序排列的实例、总占用和反向站位。[RoadBattle](../src/Core/Simulation/RoadBattle.cs)负责成对建立与解除。`Occupant` 仅为首人的兼容读数，攻击、清理和展示都能访问完整集合。
- [Combat](../src/Core/Simulation/Combat.cs)按攻击类型区分锁定实例与锁定位置。区域塔在起手后保存 `AimPoint`，即使原目标失效也能按时结算。命中事实逐个记录真实受击者。Unity 从同一快照画占用、前摇瞄准线和落点，坐标取样与命中都不依赖引擎物理。

具体阈值、顺序及换防边界见[战斗规格](specs/battle.md#contact)。[潮湾截击](specs/verification.md#contact-replay)从 Sim 与玩家两条输入路径对照实际结算。
