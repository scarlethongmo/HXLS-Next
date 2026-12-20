# HXLS Next

一个面向玩家创作的 3D 策略塔防原型。使用 Unity 6.3 LTS 的独立工程，离线运行。工坊首页可直接试玩 11 张地图，包括折光湾、双汐汇流、Tideway、潮湾截击、潮闸、钟楼港、叠浪堤、掠风港、弦月岬、码头演练和雾灯桥。灯塔湾作为独立的导入练习提供。

在 **关卡工坊 → 单位图鉴** 查看基础单位、潮湾截击配套单位及已安装的单位包。用[两个原创内容包](docs/creator-guide.md#unit-packs)添加两名守方、两种浅滩艇，再导入[浅滩守桥](content/step47/maps/jetty-shoal.json)试玩。

在 **关卡工坊 → 示例关卡 → 潮湾截击** 直接试玩 4.8 的战斗规则。按[试玩步骤](docs/creator-guide.md#inlet)观察卫士如何同时拦住两艘船、重舟如何补位，以及穿行艇离开后炮击落到谁身上。

要试战斗触发器，选 [雾灯桥](docs/creator-guide.md#author-triggers)，在桥上放决斗员，开战后确认提示，观察首次拦截的高亮。选 **编辑副本 → 触发器** 可修改条件、顺序和提示。

## 先试一局弦月岬

完整解压 Windows 试玩包，双击 `HxlsNext.exe`，选择 **关卡工坊 → 示例关卡 → 弦月岬 → 直接试玩**。在右侧列表中向下滚动可找到这张图。

1. 点波次旁的 **查看敌情**。南堤有重装兵 2 人、突袭兵 2 人，北弧有滑翔机 3 架、攻击机 2 架。点 **关闭** 或按 Esc 回到准备画面。
2. 在 1 号位放决斗员，2、3 号位各放信标塔。初始 400，部署后余 60。点 **开始波次**，观察两条路线上的敌人、拦截和守方耐久。也可跳过查看，空场开战。
3. 按 R 重开。试着先留一个高台，开战后点 **暂停**，再选位置买塔。此时可以换防，收入也会暂停。信标塔换瞭望塔净花费 80，随后撤回瞭望塔可收回 70。
4. 按 Esc 回到工坊，选 **编辑副本 → 编排 → 波次**。对照刚才看到的四组敌人修改编队。按 F5 回到试玩准备画面。[从空白图复做弦月岬](docs/creator-guide.md#弦月岬练习) 只用工坊控件。

战中查看敌情时，战斗照常进行。先暂停再看可以从容比较各入口。面板打开时，第一次 Esc 只关闭敌情，再按一次才返回工坊。详见[按入口核对本波计划](docs/creator-guide.md#试玩时核对本波敌情)。

## 用码头演练试试两种守方

选 **关卡工坊 → 示例关卡 → 码头演练（Quay Drill）→ 直接试玩**。在准备画面点 **开始教学**，先辨认入口和核心，再查看敌情、开战。跟着提示放置信标塔和决斗员，观察首次拦截。战后重新点选 1 号位，读完状态再点 **完成教学**。[完整操作与重试](docs/creator-guide.md#在码头演练体验教学)

想自己试，可以跳过教学。空场有 210 点。战前在 2 号高台买信标塔，剩 90。点 **取消选位**，塔还在，现款不变。切回 1 号地面位，决斗员还差 10。开始波次，等第一笔收入到账就能买。按 Esc 回首页，选 **编辑副本**，在关卡名称下方点 **初始余额 · 守方名册**，改完按 F5 试玩。[从空白图设置名册](docs/creator-guide.md#初始余额与守方名册)也可以练习同一套规则。

## 给自己的地图加教学

在 **码头演练 → 编辑副本** 中点 **教学 · 未启用**，就能指定重点入口、核心和两处部署位，添加五段说明。[跟着示例配置、保存并排查问题](docs/creator-guide.md#author-tutorial)。

也可以[从空白图制作双溪桥](docs/creator-guide.md#twinbrook)。画两条进场路，在桥上放地面位，在桥北架塔。保存后重启，从自己的地图里进入教学并守住桥头。

想先玩一张双入口地图，在工坊首页点 **打开草稿目录**。把 [岔口哨所](examples/forkwatch.json) 复制进去，使用未占用的文件名。点 **刷新 → 未归档**，选 **岔口哨所 → 直接试玩**。教学引导你守住南侧栈桥通往核心的坡道。跳过教学可以自己决定开战和部署顺序。

## 从空白图画出自由路网

打开 **关卡工坊 → 新建关卡 → 自由路网**。点一下放置入口，沿路点击几个转角，再选 **核心** 落下终点。打开 **吸附** 可对齐格心。想画支路时，从已有路点开始，点击另一段路即可合流。两条线直接交叉会各走各的，用 **画路** 点击交叉处才会接通。

画到一半可以按 Ctrl + S 保存。右侧的路网检查会标出待修位置。连通后按 F5 即可试玩，默认自动推荐站位并安排编队。[折光湾练习](docs/creator-guide.md#折光湾练习) 演示如何画出双入口、分岔、跨线和合流，还可导入[示例草稿](examples/prism-bay.json)对照。

## 查找问题和预览路线

点底栏 **检查**，选一项查看修复建议。打开[折光湾副本](docs/creator-guide.md#检查和修复断路)，可以试着修复两处断路，再按 F5 试玩。打开 **编排 → 路线**，拖动画布下方的滑块查看地面或空中走法。点 **引用编队** 跳到指定波次，再点 **查看路线** 返回。

## 手选路线和编排波次

选 **示例关卡 → 钟楼港 → 编辑副本 → 编排**。点路线看走向，选 **+ 地面路线** 可以沿箭头从入口选到核心。切到左侧 **波次**，选中时间轴的一行，用右侧箭头换路，拖动第一个圆点改变整队出发时间。按 F5 验证，按 Esc 返回继续改。详见[钟楼港练习](docs/creator-guide.md#钟楼港练习)。

## 画一条空中路线

在 **示例关卡 → 掠风港 → 编辑副本 → 编排** 选第二条路线 **掠风 · Glide**，拖动金色圆环改变弧度。也可以点 **+ 空中路线**，选一个入口，直接飞到核心或加控制点绕过高台。飞行敌人会越过地面阻挡，信标塔和瞭望塔都能对空。详见[掠风港练习](docs/creator-guide.md#掠风港练习)。

## 试试四种出兵波形

选 **示例关卡 → 叠浪堤 → 编辑副本 → 编排 → 波次**。点击时间轴的一行，用右侧的 **波形预设** 切换单列、双人并排、2-1 交替和散列。试着给交替队多加一排，或为散列队调整人数、点 **换一组**。详见[叠浪堤练习](docs/creator-guide.md#叠浪堤练习)。

## 为编队选择敌种

在 **编排 → 波次** 选择一行，右侧可换成同类路线允许的敌种。突袭兵与重装兵会攻击拦截者，滑翔机飞越地面位，攻击机只在攻击前摇时停飞。导入[横风渡](examples/crosswind.json)可在同一关对比两套阵容，见[横风渡练习](docs/creator-guide.md#横风渡练习)。

## 设计部署点与战中换防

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

单独检查地图或复查战斗，可以先在仓库根目录运行以下命令。

```powershell
dotnet run -c Release --project tools/Sim -- examples/tidegate.json --preflight
dotnet run -c Release --project tools/Sim -- examples/tidegate.json --max-steps 1200 gate=base:guard tower=base:watch
dotnet run -c Release --project tools/Sim -- content/step47/maps/jetty-shoal.json --packs content/step47/packs --trace --include-inputs platform1=jetty:lamp ground1=jetty:guard
dotnet run -c Release --project tools/Sim -- content/step48/maps/inlet.json --packs content/step48/packs --trace gate=inlet:warden tower=inlet:burst
```

`--preflight` 按工坊的 UTF-8 和 64 KiB 限制检查文件，输出可读、可编辑与可开战状态。可编辑的半成品也返回 0。`--validate` 沿用完整关卡的语义校验。两者都不写入草稿目录，也不检查目标目录的文件冲突。

模拟默认最多走 1,000,000 步，`--max-steps` 可设正整数上限。胜、败、输入错误、未完成的退出码依次为 0、1、2、3。最后一步刚好结束仍算胜败。未完成时在标准错误输出当前步、暂停来源、剩余敌人、占位和攻击阶段。`--trace` 保留原战斗轨迹，可在它后面加 `--include-inputs` 同时输出以 `HXLS_TRIGGER` 开头的[提示匹配和确认记录](docs/specs/verification.md#pack-replay)。

集成时从[分级验收与并行核收](docs/specs/acceptance.md)选择组合链。`python -B tools/acceptance --help` 可查看计划、角色核收、执行与证据比对入口。以下单项命令可独立使用。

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
powershell -NoProfile -ExecutionPolicy Bypass -File tools/unity.ps1 Studio -English -StudioWidth 960 -StudioHeight 600
# 只补看战斗操作界面。沿用同一构建，检查另一组语言和尺寸
powershell -NoProfile -ExecutionPolicy Bypass -File tools/unity.ps1 Actions -StudioWidth 960 -StudioHeight 600
powershell -NoProfile -ExecutionPolicy Bypass -File tools/unity.ps1 Actions -English

# 从已验证的 Windows 构建生成离线试玩包
powershell -NoProfile -ExecutionPolicy Bypass -File tools/package.ps1

# 在新目录中验证压缩包。播放器使用解压目录内的示例和独立日志
$isolated = Join-Path (Resolve-Path local).Path ("zip-" + [guid]::NewGuid().ToString('N'))
Expand-Archive -LiteralPath builds/HXLS-Next-Windows.zip -DestinationPath $isolated
.\tools\unity.ps1 Smoke -PlayerDirectory $isolated
.\tools\unity.ps1 Studio -Headless -PlayerDirectory $isolated
.\tools\unity.ps1 Preview -PlayerDirectory $isolated
.\tools\unity.ps1 Studio -PlayerDirectory $isolated
.\tools\unity.ps1 Studio -English -StudioWidth 960 -StudioHeight 600 -PlayerDirectory $isolated
```

也可在 Unity 菜单 **HXLS** 中检查工程、构建 Windows x64。工坊回归使用临时草稿目录，覆盖新建、画线、部署点、路线与波次、四种波形、敌种、保存重载、导入、归档、窗口缩放、3D 选位、战中交易、暂停、阵亡、倍速与返回原关卡。`HXLS_KEYS` 检查 Unity Input System 内的 F5 试玩、R 重置和 Esc 返回，实体键盘及窗口焦点仍需手动检查。

`Studio` 要求 `HXLS_DIAGNOSTICS Passed`、`HXLS_ACTIONS Passed`、`HXLS_INTEL_KEYS Passed` 和 `HXLS_STUDIO Passed` 等标记。虚拟键盘验证 F5 只进入准备、R 清除敌情与购买、两次 Esc 依次关闭敌情和返回编辑。有画面时还会检查诊断、定位、引用、走法和读取错误的截图。可对照 `studio-missing-core.png` 核对空白图选中「缺少核心」时的工具与侧栏。

`Studio` 和 `Actions` 都检查 `HXLS_TUTORIAL Passed`。`HXLS_LESSON` 各行依次记录教学步骤、战斗阶段、逻辑步、玩家暂停、教学停时、余额、信标塔和决斗员的实例编号（0 表示尚未绑定）、结果是否放行。有画面时可对照 `lesson-briefing.png` 至 `lesson-summary.png` 等五张图。

两条命令还会在临时草稿目录配置码头副本，记录 `HXLS_AUTHOR_EDIT`，再导入岔口哨所。`HXLS_AUTHORED` 在上述字段前增加地图、入口、核心、高台与地面位的 ID。核对 `HXLS_AUTHORED Passed income=30 block=163 victory=352`，有画面时另存十张 `authored-*.png`，涵盖配置、问题定位、试玩和大图边缘。

`Actions` 复用 `Studio` 的玩家操作与教学配置段，单独记录 `Actions.log`，验证投影选位、取消、开战、入口与跨波刷新。可查看 `intel-moonhook-last.png` 的末组、`intel-long.png` 的长标识和 `actions-short.png` 的余额提示。这个子集不运行后续工坊流程、虚拟键盘和跨端轨迹对照。双击测试显式传入连续点击计数，另需在普通窗口验证。

先运行 `check.ps1` 生成 `local/moonhook-core.trace`。每次 `Studio` 都生成 `local/moonhook-unity.trace`，有参考文件时自动比较逐步状态和事件，差异会报告首个不同的行号。单独运行 Studio 缺少 .NET 参考文件时会警告，不能算作跨端验收。两种语言的截图同名，切换前可先留存 `local/` 中的 PNG 和 `Studio.log`。不要把 `local/` 或 `builds/` 加入版本控制。

弦月岬用于验收工坊出图和战斗交互。空场与布防均须正常结算，同一换防输入在不同速度与宿主下应得出一致结果。胜负、结束步数和击退数随平衡调整而变化，当前观测值见[跨端对照](docs/architecture.md#combat-hosts)。历史回放另作规则对照。

## 目录与指南

开发或接手一个 Step 时，从[项目知识入口](docs/README.md)按任务查找规格、决策、回归样例和已知问题。

| 路径 | 用途 |
| --- | --- |
| [src/Core](src/Core) | 本地 UPM 包。内容定义、校验与战斗模拟，不引用 UnityEngine |
| [src/Host](src/Host) | 本地 UPM 包。Storage 负责草稿、修订、目录索引和单位包读取，供 Unity 与独立工具共用 |
| [dotnet](dotnet) | 独立构建共享源码的项目文件，入口为 `HxlsNext.sln` |
| [unity/Assets/_Project](unity/Assets/_Project) | 可执行场景、输入、表现、UI Toolkit、编辑器构建工具及 EditMode 测试 |
| [content/base](content/base) | 基础关卡，本地 UPM 包 |
| [examples](examples) | 工坊示例，本地 UPM 包与试玩压缩包共用同一份地图 JSON |
| [tools/Sim](tools/Sim) | 命令行关卡校验器和模拟器 |
| [tests/Core.Tests](tests/Core.Tests) | NUnit 逻辑与数据回归 |

- [架构与约束](docs/architecture.md)
- [关卡格式与创作练习](docs/creator-guide.md)
- [开发里程碑与验收](docs/roadmap.md)
- [工坊能力评估与最终复核](docs/workshop-gap-assessment.md)
- [协作、依赖升级与提交检查](AGENTS.md)

本工程只包含自主示例和 Unity 模板设置。v1 方格地图保留单路单波和空地部署。路网地图兼容 v2–v11。手动编排默认写 v4，使用并排、交替或散列时写 v5，含空中路线时写 v6。使用非默认敌种写 v7。自定义初始余额或名册写 v8。启用基础防守教学写 v9。带[战斗触发器](docs/specs/content.md#stage-triggers)写 v10。引用[单位包](docs/specs/unit-packs.md)写 v11。移除引用、触发器或关闭教学后按剩余内容选择所需格式。地面位和高台只记录位置，出战单位由玩家选择。读取 v2 时会验证原有参数，首次覆盖保存时备份原文件并升级。目前换包后须重启。玩家进度存档与脚本系统留待后续。
