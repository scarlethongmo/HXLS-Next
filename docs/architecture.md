# 架构与第一批决策

## 架构目标

方向 B 以可扩展的策略塔防为边界。玩家能够组合地块、路线、波次和单位规则。首版先验证从数据到战斗结果的整条路径。单进程、离线优先，尚不引入联机同步、独立服务器或通用脚本运行时。

```mermaid
flowchart LR
    Content[Hxls.Content] --> JSON[Newtonsoft.Json]
    Sim[Hxls.Simulation] --> Content
    Player[Hxls.Player] --> Sim
    Player --> Content
    Studio[StageStudio] --> Drafts[DraftEditor / StageDraft]
    Studio --> Storage[DraftLibrary]
    Storage --> Drafts
    Editor[Hxls.Editor] --> Content
    CLI[tools/Sim] --> Sim
    Tests[Core.Tests] --> Sim
    UnityTests[EditMode] --> Player
```

箭头表示依赖方向。StageStudio 与 DraftLibrary 位于 Hxls.Player，DraftEditor 与 StageDraft 位于 Hxls.Content。图中省略测试与工具的部分直接引用。共享源码通过 `unity/Packages/manifest.json` 的相对 file 路径与 `dotnet/` 内项目的 Compile 引用连入两个构建系统。构建中间文件不能进入 UPM 源包。入口解决方案只构建纯逻辑和命令行工具。

## 决策 001 · 固定步长

`Battle` 独占战斗状态。主机通过 `ToggleTower`、`Start`、`Step` 驱动。每秒 30 个逻辑帧，位置用路径段和整数进度表示。Unity 根据未消耗的时间做浮点插值，暂停只停止推进逻辑时间。

1. 第 0 帧开始按间隔生成目标。
2. 信标按放置顺序行动，优先选择最早生成且仍存活、当前逻辑格在射程内的目标。每次消耗一点生命，冷却 17 帧。命中产生 `Shot` 通知供表现使用。
3. 存活单位推进一帧，抵达终点扣除一点基地生命。已被击退的目标不扣血。
4. 核心生命耗尽立即失败。全部生成且无在途单位则胜利。终局不再推进。

当前协议保证样例可重复。还未实现通用指令队列、随机种子、快照、跨版本回放或多人同步。未来需要随机性时由战斗实例持有显式种子，不能读取系统时间。

## 决策 002 · 运行时与资源

`TidewayPlayer` 组合场景引用、逻辑时钟和输入。鼠标射线与水平面求交，再转为行优先的格子编号。表现适配器 `BoardView` 创建几何体，渲染信标、路径及移动目标。HUD 使用 UI Toolkit，输入使用 Input System，渲染使用 URP。棋盘无需物理判定。

内置关卡随场景引用的 TextAsset 打包。Addressables 已锁定依赖，尚未制作资源目录、远程加载或玩家包加载器。开发期的 UPM 包仅用于共享文件，未来玩家无需安装包管理器。

## 决策 003 · 统一内容与扩展

JSON 由 `StageDraft.Parse` 读取并校验，`Stage.Parse` 和工坊试玩均通过 `new Stage(draft)` 检查路线是否完整。模拟器只接受 `Stage`。JSON Schema 提供编辑器提示，路径相邻、引用与跨字段限制以 C# 校验为准。Unity 使用随包提供的 Newtonsoft.Json，.NET 独立锁定 NuGet 依赖，两个环境均运行标准关卡回归。

新增功能时根据实际边界拆分应用服务、玩家进度、持久化、内容包管理。玩法模块不读取 Unity 资源路径。玩家内容不运行任意代码。未来如增加脚本，只开放版本化能力接口和明确的执行预算。

## 决策 004 · 工坊与战斗的生命周期

工坊使用 Unity 运行时 UI Toolkit。画布用 Painter2D 根据草稿重绘格子、方向、入口、核心和错误位置。输入也根据同一个网格矩形计算格子编号。工坊、命令行和 3D 战斗使用同一套行优先编号。界面尝试加载系统中文字体，缺少时回退到英文，仓库不分发本机字体。

- `StageDraft` 是不可变的单个修订版本。它与关卡格式共享 v1 字段和路径规则，允许零格和单格。编辑后的新版本不会改变已经创建的战斗。
- `DraftEditor` 维护当前版本、保存点和最多 128 步撤销历史。每次拖动只记录一次。跨过多个格子的直线拖动会补全路径，遇到冲突拒绝这一段。无效操作不会清除重做记录。
- `StageStudio` 负责校验反馈、草稿箱和切换确认。自动生成本地 ID，内置示例始终以副本打开。历史只存在于当前编辑会话内。切换到其他文档或另存副本会开始新历史。
- `TidewayPlayer` 进入工坊后停止推进原战斗。试玩使用新 Battle，保存进入前的战斗实例、暂停状态和剩余时间。倍速只调整每次推进的逻辑帧数。返回工坊后恢复原战斗引用，退出工坊才继续推进。试玩中的部署不会写回地图。

## 决策 005 · 本地草稿边界

`DraftLibrary` 位于 Unity 宿主。默认位置为 `Application.persistentDataPath/Drafts`，拒绝安装目录和链接路径。每个草稿为一个 UTF-8 JSON 文件，上限 64 KiB。工坊只更新与本地 ID 匹配的 `map-<32位标识>.json`，文件名不使用标题。其他 JSON 以副本导入。遇到错误文件时可继续浏览其余地图。

保存时先在同一目录写入临时文件并刷新到磁盘，再移动新文件或替换已有文件。覆盖前比较先前读取的内容，发现外部变化则提示另存。此机制用于本地单用户编辑，不提供多进程协作锁。草稿是地图定义，不包含战斗进度、脚本或资源包。

独立程序的 `-hxlsStudioSmoke` 检查在专用临时目录运行。它向 UI Toolkit 发送指针和导航事件，验证草稿与战斗状态，图形模式额外输出预览图。测试还从工作目录读取 `examples/lantern-bay.json`，导入临时草稿箱，用相机投影与射线选格部署两座信标，检查胜负和原文件内容。测试没有自动化操作系统输入法、文件管理器和窗口关闭按钮。
