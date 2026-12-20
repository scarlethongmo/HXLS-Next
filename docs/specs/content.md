# 内容规格 · 从草稿到可试玩关卡

[知识入口](../README.md) · [创作者操作](../creator-guide.md#哪些地图可以试玩) · [架构决策](../architecture.md)

下表按 v1–v11 说明读写和拒绝条件。建议从一份真实 JSON 开始，依次核对解析、保存重开、试玩三次观察。涉及教学时对照[四处绑定与五段说明](#tutorial-map)。

<a id="validation"></a>
## 三个不同的问题

| 需要回答 | 读取谁 | 调用方的责任 |
| --- | --- | --- |
| 文件能否成为草稿 | [StageDraft.TryParse](../../src/Core/Content/StageDraft.cs) 与 [RoadJson](../../src/Core/Content/RoadJson.cs) | 带诊断的重载失败时返回 false，草稿为 null，版本为 0，并给出问题。区分语法、字段、版本与引用错误。没有可靠定位时保留空值，不跳到首项 |
| 作者还缺什么 | [DraftDiagnostics.Inspect](../../src/Core/Content/DraftDiagnostics.cs) 与 [RoadSketch](../../src/Core/Content/RoadSketch.cs) | 同一个快照的阻塞项为空时才可试玩。空路、断头、缺核心等可修情况允许保存。被拒绝的一次编辑只给操作反馈 |
| 能否开始一局 | [Stage](../../src/Core/Content/Stage.cs) 和 [Battle](../../src/Core/Simulation/Battle.cs) | `new Stage(draft)` 检查 `draft.IsPlayable`。已开局的地图与后续修订隔离。配置成功不保证作者会胜利 |

格式校验和可玩性分别验证。Schema 约束字段形状，核心负责解析引用、连通性、几何和跨对象规则。用[草稿测试](../../tests/Core.Tests/DraftTests.cs)和[诊断测试](../../tests/Core.Tests/Step34DiagnosticsTests.cs)校对空稿、坏文件与可玩图。

<a id="formats"></a>
## 保存时选择哪种格式

读取旧版本时先执行原约束。写出版本取决于当前内容需要的能力。用 [RoadJson.Write](../../src/Core/Content/RoadJson.cs) 和 [StageDraft.ToJson](../../src/Core/Content/StageDraft.cs) 检查结果。同一地图命中多行时，按所需的最高版本写出。表内每行链接到一个能区分行为的输入或测试。

| 版本 | 决定格式的内容 | 容易误判的边界 |
| --- | --- | --- |
| [v1](../../content/base/stages/tideway.json) | 行优先方格与单路 | 独立分支。空路径和单格可保存，模拟需至少两格。路网名册不适用 |
| [v2](../../tests/Core.Tests/DeploymentTests.cs) | 早期路网输入，站位带战斗参数 | 先校验旧参数，再保留位置。打开不改盘，首次覆盖备份见[旧图保存](#save) |
| [v3](../../examples/prism-bay.json) | 自动编排草图，或从路线推断入口的显式图 | 地图只定位置。省略站位与手动空表含义不同 |
| [v4](../../examples/bellport.json) | 具名路线与手动波次 | 可保留连通但未选用的道路。改用自动计划时重新计算所需版本 |
| [v5](../../examples/breakwater.json) | 使用编队波形 | 散列要带种子，其他形态拒绝多余种子 |
| [v6](../../examples/skyreach.json) | 含空中路线 | 从入口和控制点构建航迹，可没有地面道路 |
| [v7](../../examples/crosswind.json) | 有非默认敌种 | 每一组都写 `enemy`，含默认组。拒绝地空不匹配及未知 ID |
| [v8](../../examples/quay-drill.json) | 非默认初始余额或名册 | 必须有完整 `rules`。全默认再保存会降至所需版本。解析同时检查重复键、类型、成员和范围 |
| [v9](../../examples/forkwatch.json) | 路网启用固定教学 | `rules` 和 `tutorial` 均必填，即使使用默认规则。旧版本不接受教学字段。关闭教学后按剩余内容选择格式 |
| [v10](../../examples/trigger-bridge.json) | 路网带有战斗触发器 | `rules` 和 `triggers` 必填，可保留 `tutorial`。[空列表写回会降版](#stage-triggers) |
| [v11](../../content/step47/maps/jetty-shoal.json) | 名册或波次引用包内单位 | 必填 `rules`、`triggers` 和非空 `requires`，可保留 `tutorial`。按[依赖与恢复约定](unit-packs.md#map)校验精确版本及摘要 |

**辨别 v8–v11 的路网形态**。自由草图省略 `routes` 与 `waves` 时自动编排。显式编排使用含 `enemy`、`pattern` 的组。无 `entrances` 的固定图沿用推断入口和旧组结构。用[教学兼容用例](../../tests/Core.Tests/Step44C2FormatTests.cs)和[规则读写用例](../../tests/Core.Tests/Step41RulesTests.cs)覆盖三种路径，核对 v8 [草稿](../../schemas/draft.v8.schema.json)和[完整图](../../schemas/stage.v8.schema.json)各自的约束。

<a id="save"></a>
## 保存、撤销与引用

- [DraftEditor](../../src/Core/Content/DraftEditor.cs) 的有效变更产生新快照。一次拖动对应一项历史。拒绝、等值或未提交的预览不应破坏重做。复制后核对地图 ID、局部对象引用和源文件。
- 自动站位由 `Sketch.Preview` 派生。`sites: []` 表示作者明确采用手动空表。采用推荐、恢复自动、锁定编排是独立操作。用[站位测试](../../tests/Core.Tests/SiteTests.cs)和[计划测试](../../tests/Core.Tests/PlanTests.cs)交叉验证。
- 局部 ID 区分大小写，数组下标只在当前快照有效。删点、拆路或重排时，检查所有引用它的路线、站位与波组。中段地面位按道路和沿程比例定位，使用 [DeploymentSite.Position](../../src/Core/Content/RoadBlocks.cs) 与运动共用的整数插值。
- [DraftLibrary](../../unity/Assets/_Project/Runtime/Studio/DraftLibrary.cs) 读成功才发修订凭据。覆盖前检查外部变更。v2 首次覆盖在同目录保留原始字节的 `.v2.bak`，另存副本保留原文件。[保存回归](../../unity/Assets/_Project/Tests/EditMode/DraftLibraryTests.cs)与[目录回归](../../unity/Assets/_Project/Tests/EditMode/MapFolderTests.cs)分别验证地图和归档索引。

<a id="schedule"></a>
## 从道路到逐人出发

1. **路网**。相交线段要显式接入共同节点才连通。自动草图的路径枚举有上限。手选编排跳过全组合枚举，仍须符合草图的整图拓扑约束。传统固定路线有独立的有界重复规则。[折光湾](../../tests/Core.Tests/SketchTests.cs)和[双汐汇流](../../tests/Core.Tests/RoadTests.cs)分别覆盖这两类图。
2. **编排**。`RoadPlan` 的路线按稳定 ID 引用道路或航迹，波内组再引用路线。实际出兵看 `Waves[].Groups`。可删未用路线，其他编队索引随之修正。删除仍被使用的路线应拒绝。[PlanEditor](../../src/Core/Content/PlanEditor.cs)
3. **出发**。`count` 计人数，成排预设计排间隔。`SpawnGroup.At(i)` 生成组内各人的时间和横移。波内同帧先比较组顺序，同组保持成员顺序。散列由种子和序号决定。波延迟从上一波清场后算，组延迟从本波开始算。[波形测试](../../tests/Core.Tests/PatternTests.cs) · [空路测试](../../tests/Core.Tests/AirRouteTests.cs)
4. **实例**。敌种随出发记录传入战斗。旧组按地空取默认敌种。编辑器主动跨类换路会适配，读入错误的显式敌种要拒绝。[敌种测试](../../tests/Core.Tests/EnemyTests.cs) · [选项绑定](../../unity/Assets/_Project/Tests/EditMode/EnemyPickerTests.cs)

<a id="tutorial-map"></a>
## v9 · 四处绑定与五段说明

[草稿](../../schemas/draft.v9.schema.json)可以保存未完成的计划。[完整关卡](../../schemas/stage.v9.schema.json)还要通过核心的可玩性检查。用[岔口哨所](../../examples/forkwatch.json)核对结构，用[工坊步骤](../creator-guide.md#author-tutorial)核对可操作性。

- **文件边界**。`tutorial` 只接受下列九个键，各一次。缺键、重复、额外键及错类型按文件错误处理。草稿与关卡都由 [TutorialPlan](../../src/Core/Content/TutorialPlan.cs) 校验局部 ID 和文本。`null` 只可用于草稿中未选的四处绑定。
- **目标**。`entry`、`core`、`platform`、`ground` 使用稳定局部 ID。空字符串无效。站位必须为手动布局中的对应类型。地面位可以落在路点或道路中段。有效 ID 允许暂时找不到对象，问题保留在草稿中。
- **说明**。`briefing`、`beacon`、`guard`、`block`、`summary` 每条允许 0–32 个 Unicode 标量，保留空格和日期样文本。拒绝控制字符、U+2028、U+2029、孤立代理项与 U+FFFD。用补充平面字符测试 32 和 33 的边界，避免按 UTF-16 长度误截。
- **准入**。先查原图，再查入口及首波使用、核心、高台、地面位及覆盖、两张守方卡和初始余额。首波实际编队须使用重点入口，至少一支实际地面编队经过指定地面位。只画路线或有飞行单位经过都不够。名册须含 `base:beacon` 和 `base:guard`，首塔至少需 120 点，第二笔可等收入。九类问题见[诊断测试](../../tests/Core.Tests/Step44C2DiagnosticsTests.cs)。阻塞时仍可保存和修正，布局完整时可预览和采用推荐。
- **编辑**。`DraftEditor.SetTutorial` 一次提交四处绑定和五段说明，`ClearTutorial` 整体移除。v1 均返回 `Unavailable`。等值和失败不记历史。删除对象、失去入口或核心身份、切换自动站位时，同步清除受影响的绑定。仅改名册、余额或出兵时保留仍存在的目标。撤销还原同一快照。见[绑定测试](../../tests/Core.Tests/Step44C2BindingTests.cs)和[同名重建](../pitfalls/README.md#rebind)。
- **试玩**。目录与编辑页都以可构造 `Stage` 为准。点问题可到目标、规则或编排面板。已有对象按实际位置定位，悬空时只指字段。见[工坊组件](../../unity/Assets/_Project/Tests/EditMode/Step44StudioTests.cs)与[战斗侧约定](battle.md#tutorial)。

<a id="stage-triggers"></a>
## v10 · 有序触发器

[草稿](../../schemas/draft.v10.schema.json)和[关卡](../../schemas/stage.v10.schema.json)限路网。必需 `rules` 和 `triggers`，可同时保留 v9 的 `tutorial`。空列表可读，写回时按剩余能力降版。v1–v9 拒绝触发器字段。只把旧图版本号改成 10、未提供列表，按不支持的版本拒绝。

[每条规则](../../src/Core/Content/TriggerRule.cs)规范写出六个字段。总数 0–16，顺序影响同一事实的提示先后。

| 字段 | 约束 |
| --- | --- |
| `id` | 图内规则间唯一，小写英文字母开头，后接小写字母、数字、下划线或连字符，总长 1–32 |
| `event` | `started`、`deployed`、`hit`、`blocked`、`income`、`spawned`，区分大小写 |
| `site` | 不过滤且不高亮时，读入可省略，[写回](../../src/Core/Content/RoadJson.cs)统一为 `null`。部署、命中、拦截可指定行为者的守方站位 ID，拦截须指向地面位 |
| `text` | 1–64 个 Unicode 标量的纯文本，不允许纯空白、控制字符、替换字符和孤立代理项 |
| `pause`、`highlight` | 两个布尔值。高亮要求显式指定站位。关闭暂停仍显示提示 |

`DraftEditor.SetTriggers` 以整批为单位，格式错误保留原稿并返回字段。重复应用相同内容不增加历史。站位失效时保留引用，允许保存修复稿，诊断阻止试玩。换位、删除、撤销、重做不能把旧引用悄悄转给新站位。用[雾灯桥](../../examples/trigger-bridge.json)、[读写与引用测试](../../tests/Core.Tests/Step46TriggerContentTests.cs)和[对局时序](battle.md#trigger-runtime)复核。
