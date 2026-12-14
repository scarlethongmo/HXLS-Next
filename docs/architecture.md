# 架构与第一批决策

## 架构目标

方向 B 以可扩展的策略塔防为边界。玩家能够组合地块、路线、波次和单位规则。首版先验证从数据到战斗结果的整条路径。单进程、离线优先，尚不引入联机同步、独立服务器或通用脚本运行时。

```mermaid
flowchart LR
    Content[Hxls.Content] --> JSON[Newtonsoft.Json]
    Sim[Hxls.Simulation] --> Content
    Player[Hxls.Player] --> Sim
    Player --> Content
    Editor[Hxls.Editor] --> Content
    CLI[tools/Sim] --> Sim
    Tests[Core.Tests] --> Sim
    UnityTests[EditMode] --> Player
```

箭头表示编译期依赖，图中省略测试与工具的部分直接引用。共享源码通过 `unity/Packages/manifest.json` 的相对 file 路径与 `dotnet/` 内项目的 Compile 引用连入两个构建系统。构建中间文件不能进入 UPM 源包。入口解决方案只构建纯逻辑和命令行工具。

## 决策 001 · 固定步长

`Battle` 独占战斗状态。主机通过 `ToggleTower`、`Start`、`Step` 驱动。每秒 30 个逻辑帧，位置用路径段和整数进度表示。Unity 根据未消耗的时间做浮点插值，暂停只停止推进逻辑时间。

1. 第 0 帧开始按间隔生成目标。
2. 信标按放置顺序行动，优先选择最早生成且仍存活、当前逻辑格在射程内的目标。每次消耗一点生命，冷却 17 帧。命中产生 `Shot` 通知供表现使用。
3. 存活单位推进一帧，抵达终点扣除一点基地生命。已被击退的目标不扣血。
4. 核心生命耗尽立即失败。全部生成且无在途单位则胜利。终局不再推进。

当前协议保证样例可重复。还未实现通用指令队列、随机种子、快照、跨版本回放或多人同步。未来需要随机性时由战斗实例持有显式种子，不能读取系统时间。

## 决策 002 · 运行时与资源

`TidewayPlayer` 组合场景引用、逻辑时钟和输入。鼠标射线与水平面求交，再转为行优先的格子编号。表现适配器 `BoardView` 创建几何体，渲染信标、路径及移动目标。HUD 使用 UI Toolkit，输入使用 Input System，渲染使用 URP。棋盘无需物理判定。

关卡随场景引用的 TextAsset 打包。Addressables 已锁定依赖，尚未制作资源目录、远程加载或玩家包加载器。开发期的 UPM 包仅用于共享文件，未来玩家无需安装包管理器。

## 决策 003 · 统一内容与扩展

JSON 源经过 `Stage.Parse` 转为只读定义。校验失败不给模拟器传递半成品。Unity、命令行和未来 Studio 共用这一入口。JSON Schema 提供编辑器提示，路径相邻、引用与跨字段限制以 C# 校验为准。Unity 使用随包提供的 Newtonsoft.Json，.NET 独立锁定 NuGet 依赖，两个环境均运行标准关卡回归。

新增功能时根据实际边界拆分应用服务、玩家进度、持久化、内容包管理。玩法模块不读取 Unity 资源路径。玩家内容不运行任意代码。未来如增加脚本，只开放版本化能力接口和明确的执行预算。
