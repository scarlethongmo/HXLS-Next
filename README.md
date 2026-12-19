# HXLS Next

一个面向玩家创作的 3D 策略塔防原型。使用 Unity 6.3 LTS 的独立工程，离线运行。工坊首页可直接试玩折光湾、双汐汇流、Tideway、灯塔湾、潮闸、钟楼港、叠浪堤和掠风港。

## 从空白图画出自由路网

打开 **关卡工坊 → 新建关卡 → 自由路网**。点一下放置入口，沿路点击几个转角，再选 **核心** 落下终点。打开 **吸附** 可对齐格心。想画支路时，从已有路点开始，点击另一段路即可合流。两条线直接交叉会各走各的，用 **画路** 点击交叉处才会接通。

画到一半可以按 Ctrl + S 保存。右侧的路网检查会标出待修位置。连通后按 F5 即可试玩，默认自动推荐站位并安排编队。[折光湾练习](docs/creator-guide.md#折光湾练习) 演示如何画出双入口、分岔、跨线和合流，还可导入[示例草稿](examples/prism-bay.json)对照。

## 手选路线和编排波次

选 **示例关卡 → 钟楼港 → 编辑副本 → 编排**。点路线看走向，选 **+ 地面路线** 可以沿箭头从入口选到核心。切到左侧 **波次**，选中时间轴的一行，用右侧箭头换路，拖动第一个圆点改变整队出发时间。按 F5 验证，按 Esc 返回继续改。详见[钟楼港练习](docs/creator-guide.md#钟楼港练习)。

## 画一条空中路线

在 **示例关卡 → 掠风港 → 编辑副本 → 编排** 选第二条路线 **掠风 · Glide**，拖动金色圆环改变弧度。也可以点 **+ 空中路线**，选一个入口，直接飞到核心或加控制点绕过高台。飞行敌人会越过地面阻挡，信标塔和瞭望塔都能对空。详见[掠风港练习](docs/creator-guide.md#掠风港练习)。

## 试试四种出兵波形

选 **示例关卡 → 叠浪堤 → 编辑副本 → 编排 → 波次**。点击时间轴的一行，用右侧的 **波形预设** 切换单列、双人并排、2-1 交替和散列。试着给交替队多加一排，或为散列队调整人数、点 **换一组**。详见[叠浪堤练习](docs/creator-guide.md#叠浪堤练习)。

## 为编队选择敌种

在 **编排 → 波次** 选择一行，右侧可换成同类路线允许的敌种。突袭兵与重装兵会攻击拦截者，滑翔机飞越地面位，攻击机只在攻击前摇时停飞。导入[横风渡](examples/crosswind.json)可在同一关对比两套阵容，见[横风渡练习](docs/creator-guide.md#横风渡练习)。

## 地编设位置，战前选单位

运行 `builds/Windows/HxlsNext.exe`，点 **关卡工坊 → 示例关卡 → 潮闸 → 直接试玩**。点战场标记或右侧编号，在地面位选 **迟滞陷阱**，在高台选 **瞭望塔**，再开始波次。按 R 重置，改用 **决斗员** 和同一座瞭望塔，比较通关时间。详见[潮闸练习](docs/creator-guide.md#潮闸练习)。

在自由路网编辑页切换到 **部署点**，选择 **采用推荐** 或 **自行布设**。一条直路也能在中点获得推荐地面位。地面位可沿路滑动，高台可在路旁移动。按 Ctrl + S 保存布局。左右工具面板保持固定宽度，调整窗口时中央画布随之变化。

## 试玩双汐汇流

运行 `builds/Windows/HxlsNext.exe`，点击 **关卡工坊 → 双汐汇流 → 编辑副本 → 试玩**。在两个高台各放一座信标塔，合流点布置迟滞陷阱，开始波次。第一波从上路出发，第二波上下两路错时进入同一段栈桥。按 R 重置后试试只放两座信标塔，观察防线的变化。

按 Esc 返回工坊。在 **部署点** 页把盾牌从合流点滑到薄荷色共用路段，再试试滑向上方的支路。前者能拦截两路来敌，后者只拦上路。切回 **路网** 可拖动真正的合流点改变路形，用右侧箭头切换三组出兵设置。详见[双汐汇流练习](docs/creator-guide.md#双汐汇流)和[关卡数据](content/base/stages/twinwake.json)。

## 五分钟做一张方格地图

1. 已有 Windows 试玩包时，完整解压 `HXLS-Next-Windows.zip`，双击 `HxlsNext.exe`。本地构建也可直接启动 `builds/Windows/HxlsNext.exe`。无需安装 Unity、.NET SDK 或原版客户端。
2. 点击右上角的 **关卡工坊**。在地图管理页选 **Tideway → 编辑副本**，或点 **新建关卡 → 方格路线** 从空白图开始。左侧可按章节建文件夹，拖到另一行的上沿或下沿排序，拖到中间移入。
3. 点击入口，沿相邻格拖出路线。松开后可以点 **+** 延伸。右键可从选中格截断，Ctrl + Z 撤销一次操作。
4. 在右侧设置波次，点 **试玩**。在空地部署两座信标，开始波次。点 **返回编辑** 或按 Esc 继续修改，Ctrl + S 保存草稿。

[创作指南](docs/creator-guide.md) 包含完整的画图示范和附赠地图 [灯塔湾](examples/lantern-bay.json) 的试玩提示。程序优先使用系统中的中文字体，缺少合适字体时回退到英文。可用 `-hxlsEnglish` 强制使用英文界面。

## 从源码开发

1. 安装 Unity **6000.3.30f1**（含 Windows Build Support / Mono）和 .NET 8 SDK。首次恢复依赖需要访问 Unity 包仓库及 NuGet。
2. 在 Unity Hub 添加本仓库的 **`unity/` 子目录**。保留它与 `src/`、`content/` 的相对位置。
3. 打开 `Assets/_Project/Scenes/Tideway.unity`，点击 Play。棋盘在运行时生成。
4. 点击空地放置信标，再点同格撤回。点击 **开始波次** 开始，**暂停** 暂停，**R** 重置。信标覆盖周围八格。橙色目标抵达青色核心会扣除生命。

试试把两座信标放在从上数第三排、从左数第四格和第七格。对应工坊的 D3 和 G3，索引 21 和 24，能无损过关。

## 本地验证

在仓库根目录执行，命令行 Unity 任务运行时先关闭此工程的编辑器窗口。可用 `-Editor` 或环境变量 `UNITY_EDITOR` 指定 Unity.exe。

```powershell
# 不启动 Unity，恢复锁定依赖、构建、运行单测、检查内容、执行标准回放
powershell -NoProfile -ExecutionPolicy Bypass -File tools/check.ps1

# 以下任务分别执行，日志在 local/
powershell -NoProfile -ExecutionPolicy Bypass -File tools/unity.ps1 Validate
powershell -NoProfile -ExecutionPolicy Bypass -File tools/unity.ps1 Test
powershell -NoProfile -ExecutionPolicy Bypass -File tools/unity.ps1 Build
powershell -NoProfile -ExecutionPolicy Bypass -File tools/unity.ps1 Smoke
# 不需要图形设备的工坊交互回归
powershell -NoProfile -ExecutionPolicy Bypass -File tools/unity.ps1 Studio -Headless

# 在有图形设备的 Windows 会话中生成战斗和工坊截图，支持追加 -English
powershell -NoProfile -ExecutionPolicy Bypass -File tools/unity.ps1 Preview
powershell -NoProfile -ExecutionPolicy Bypass -File tools/unity.ps1 Studio
# 可指定工坊窗口尺寸，检查窄窗口下的工具栏、滚动条和第二排部署编号
powershell -NoProfile -ExecutionPolicy Bypass -File tools/unity.ps1 Studio -English -StudioWidth 1024 -StudioHeight 768

# 从已验证的 Windows 构建生成离线试玩包
powershell -NoProfile -ExecutionPolicy Bypass -File tools/package.ps1
```

也可在 Unity 菜单 **HXLS** 中检查工程、构建 Windows x64。完整回归会验证标准回放在独立 .NET、Unity 编辑器和 Windows Player 的结果。工坊回归使用临时草稿目录，覆盖手选路线、时间轴拖放和取消、四种波形与散列复现、工作区缩放、编队敌种与换路、横风渡两种结局、战前选位与单位替换、用波前收入补足八点部署、首页直达、文件夹拖动、地图归档、导入、3D 选格部署、新建、画线、撤销、保存、重载、试玩、返回原关卡和 32 × 32 地图。截图在 `local/`，打包输出在 `builds/HXLS-Next-Windows.zip`。不要把 `local/` 或 `builds/` 加入版本控制。

## 目录与指南

| 路径 | 用途 |
| --- | --- |
| [src/Core](src/Core) | 本地 UPM 包。内容定义、校验与战斗模拟，不引用 UnityEngine |
| [dotnet](dotnet) | 独立构建共享源码的项目文件，入口为 `HxlsNext.sln` |
| [unity/Assets/_Project](unity/Assets/_Project) | 可执行场景、输入、表现、UI Toolkit、编辑器构建工具及 EditMode 测试 |
| [content/base](content/base) | 基础关卡，本地 UPM 包 |
| [examples](examples) | 工坊示例，本地 UPM 包与试玩压缩包共用同一份地图 JSON |
| [tools/Sim](tools/Sim) | 命令行关卡校验器和模拟器 |
| [tests/Core.Tests](tests/Core.Tests) | NUnit 逻辑与数据回归 |

- [架构与约束](docs/architecture.md)
- [关卡格式与创作练习](docs/creator-guide.md)
- [开发里程碑与验收](docs/roadmap.md)
- [协作、依赖升级与提交检查](AGENTS.md)

本工程只包含自主示例和 Unity 模板设置。v1 方格地图保留单路单波和空地部署。路网地图兼容 v2–v7。手动编排默认写 v4，使用并排、交替或散列时写 v5，含空中路线时写 v6。选用重装兵或攻击机时优先写 v7。地面位和高台只记录位置，出战单位由玩家选择。读取 v2 时会验证原有参数，首次覆盖保存时备份原文件并升级。动态内容包、玩家进度存档与脚本系统留待后续。
