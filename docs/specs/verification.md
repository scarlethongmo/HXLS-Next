# 验证规格 · 一份证据能说明什么

[知识入口](../README.md) · [项目检查要求](../../AGENTS.md#日常维护) · [启动命令](../../README.md#本地验证)

总控在合流前先问两个问题。报告对应哪个提交和输入？它实际观察到了哪一层？角色定向测试可以复用，集成后的交界和普通窗口仍要各自验收。

日常独立检查和集成验收共用以下证据标准。多角色任务先看[分级与分工](acceptance.md#roles)，用[通用工具](acceptance.md#commands)登记原件和生成差异草稿，最后由总控确认适用范围。旧版报告和新补验的准入条件见[失败后如何补验](acceptance.md#retry)。

## 按问题选择证据

| 要判断的事 | 首选证据 | 仍需另外证实 |
| --- | --- | --- |
| 改动是否在卡片范围 | 工作树登记、分支、完整候选 SHA、父关系、逐提交触及路径和净差异、资源 GUID | 构建和行为是否正确 |
| JSON、交易或结算是否正确 | [核心检查](../../tools/check.ps1)、定向 NUnit 用例、真实示例的 CLI 校验和回放 | Unity 实际加载、控件绑定和画面 |
| 操作是否到达预期组件 | [EditMode](../../unity/Assets/_Project/Tests/EditMode)、已构建玩家的 Studio 无图形测试 | 正常窗口、布局可读性与实体按键 |
| 中英界面或窄屏是否可用 | [Studio 与 Actions](../../tools/unity.ps1) 对应截图、实际目标命中及操作前后状态 | 输入设备、焦点和未覆盖分辨率。Actions 覆盖玩家操作及教学配置子集 |
| 玩家能否独立走通 | 无冒烟参数的普通窗口，记录入口、动作、反馈、退出与返回。分别注明鼠标、实体键、桌面合成键或 Unity 虚拟设备 | 全新的玩家、异机和发行包需要独立记录 |
| 可以交付哪些文件 | [包清单](../../tools/package.ps1)、解压到新目录并用 `-PlayerDirectory` 复验 | 工程内的构建通过不能代替解压后的实测 |

日常工程命令沿用 README，按[协作规约](../../AGENTS.md)和当前任务范围执行。对已验证的上层组合记录核实其包含哪些步骤，避免机械地重复执行下层命令。需要 Unity 时同机串行，保留已有工程修改和自动迁移差异。

<a id="pack-replay"></a>
## 单位包回放

仓库内的组合链在 Core 由 Sim 读取两份原包，运行[浅滩守桥](../../content/step47/maps/jetty-shoal.json)。玩家侧只在 Studio 无图形检查时加跑一次，从 HUD 购买相同的塔和地面守方。核对版本、摘要、购买、两种变体出场以及每步事实和实例。报告同时归档 `PacksCore.trace` 与 `PacksPlayer.trace`，补验需核原件，首差要解释。原有弦月岬轨迹与旧 CLI 组保留原口径。[Storage](../../src/Host/Storage)、回放记录器及其依赖有变，不能按纯界面变化沿用 Core。

4.8 起两端在上述同一局另记 `HXLS_TRIGGER`。核对一次 `tide` 匹配和一次成功确认，规则、来源、触发事实序号、触发步、操作步、余项和三种暂停状态逐行一致。[Sim](../../tools/Sim/Program.cs) 使用 `--trace --include-inputs`，玩家侧通过 [HUD 确认按钮](../../unity/Assets/_Project/Runtime/PackSmoke.cs)取得回执。`run` 是本次记录内按观察到的操作来源编号的局次。`matched` 的时刻按记录器采样，`fired` 按原事实。`confirm` 记录请求的提示及处理后的队列和暂停状态。终局自动清空队列不算玩家确认。

两份战斗轨迹继续只含原有行。单项脚本另比 `packs-inputs-core.trace` 和 `packs-inputs-unity.trace`，组合报告按 [Core 与 Headless 原日志](../../tools/acceptance/traces.py)核对。历史两端均无记录时只能证明旧轨迹一致。用[非停时提示对照](../../tests/Core.Tests/Step46TriggerRuntimeTests.cs)验证立即确认、延迟确认和没有确认即使战斗逐步相同也能区分。只缺一端、重复、拒绝或确认步不符均须排查。

普通窗口还需确认包目录入口、工坊选取、保存重开、缺包不覆盖、单包地图不受牵连和原包恢复。独立发行目录的内容清单与异机操作各自验收，详见[两包验收](../plans/asset-adaptation.md#pack-trial)。

<a id="contact-replay"></a>
### 潮湾截击与接敌回放

[检查脚本](../../tools/check.ps1)用 [inlet](../../content/step48/packs/inlet) 和[潮湾截击](../../content/step48/maps/inlet.json)生成 `contact-core.trace`。Studio 的无图形、中文和英文路径在独立临时用户目录中运行，经[真实控件](../../unity/Assets/_Project/Runtime/PackSmoke.cs)从内置示例直接试玩，购买相同守方。解压目录可用 `-PlayerDirectory` 走相同路径。核对穿行艇离开落点、后续敌人受击、同站两人及加权占用，回到工坊仍选中该图。图形路径另看 `contact-aim`、`contact-pair` 和 `contact-weight`。

逐行比较每步实例和事实。扩展守方追加 `used=已用/上限` 和按建立顺序列出的 `occupants=实例:占用量,...`，区域前摇追加 `aim=x,y radius=半径`。旧回放保留原字段。`shot`、`hit` 用起始步号，已提交的 `Hit` 事实和状态用完成步号。首个不同的对象、落点、出手步或去向都要解释。

[自动归档](../../tools/acceptance/capture.py)自报告格式 4 起记录 `ContactTraceSHA256`、`ContactCore.trace` 及本轮实际运行的 `ContactHeadless.trace`、`ContactStudio.trace`、`ContactEnglish.trace`。[复核](../../tools/acceptance/traces.py)检查通过标记和双端原件。旧报告按原版能力核实，不能替当前接敌回放背书。

<a id="reuse"></a>
## 跨程序集变更

按[运行时依赖图](../architecture.md#modules)核对 asmdef、独立项目和 Windows 构建中各 DLL 的实际引用。新旧报告分别按实测提交核对[构建指纹](acceptance.md#commands)，再比相同输入的轨迹。可复用的反例有[跨草稿目录保存](../../tests/Core.Tests/Step49StorageTests.cs)、[提交回调中切局](../../unity/Assets/_Project/Tests/EditMode/Step49SessionTests.cs)、[旧目录卡片](../../unity/Assets/_Project/Tests/EditMode/Step48CatalogTests.cs)、[另存与恢复点](../../unity/Assets/_Project/Tests/EditMode/Step49DocumentTests.cs)和[延迟输入与弹窗](../../unity/Assets/_Project/Tests/EditMode/Step49StudioInputTests.cs)。

## 合流时怎样复用结果

1. **锁定对象**。核对实际树根、分支、提交身份、候选、父、源码和输入。分支可能继续前进，记录交付 SHA 和当前树头。使用 `git diff --name-status A B` 核对构建版本到交付版本的变化。历史迁移后先按当前 Git 图核对提交与树内容。
2. **校验结果**。确认首次失败与修复轮次、退出码、日志时间、真实套件和用例身份。TRX 用 `testId` 联结定义和结果，参数化用例保留参数。Unity XML 核对用例全名和每项结果。区分全套汇总、名单枚举和真实执行，不把定向数与全套数相加。[核心检查](../../tools/check.ps1)生成 `local/TestResults/core-tests.trx`，下次运行前先按验证版本归档。
3. **校验输入**。比较源码、依赖、样例、构建选项和验证脚本。提交前运行的测试可用 DLL 与 PDB 的标识及源码摘要补证。只动文档也要留意随包分发的 [play.txt](../play.txt)。不能证明同一输入时补验受影响项。
4. **查首差**。先确认双方使用相同地图、阵容、动作和时间单位，再比较每步状态、事件次序及终局。保留第一处差异和原因。[弦月岬记录器](../../unity/Assets/_Project/Runtime/MoonhookTrace.cs)共享输出格式，两个宿主的驱动独立。教学阶段记录还要比较停时来源、实例与放行。区分码头 `HXLS_LESSON` 与岔口 `HXLS_AUTHORED`，后者额外记录地图和四个绑定。通过标记仅代表运行到检查终点，仍要逐项核对中间记录。
5. **写清结论**。首轮失败原样保留。记录修复改了哪些输入、补验覆盖什么、哪些证据仍有效。未执行、失败和通过分开写。新版本引入的问题回到负责该行为的实现与测试。

本地交接的最小字段为任务与状态、基线与候选、变更范围、命令与输入、结果与原始位置、未测项与风险、下一接收人及进入条件。它们只随工作现场维护。仓库内只留下可复核的通用约定和有价值的反例。

<a id="docs"></a>
## 文档自检

从仓库根执行以下只读检查。

~~~powershell
pwsh -NoProfile -File tools/check-docs.ps1
~~~

需要 PowerShell 7 和 Git 工作树。检查范围为根目录 AGENTS、README 与 `docs/` 内的 Markdown，含 Git 可见且未暂存的新文件。两个根文件都应指向知识入口，所有文档都能从入口在 `docs/` 内逐层找到。

检查行内相对链接的目标、路径大小写、显式锚点、简单标题及源码行号范围，拦截误指向忽略区或机器路径的链接。复杂标题优先使用独立的 `<a id="example"></a>`。脚本只处理本仓库使用的简单行内链接，代码围栏、行内代码、引用式链接和外部网址不参与检查。不会联网或运行产品。行号有效也未必指向正确逻辑，历史行号应随版本标注在文字中。

人工再抽查一条路径。比如从“旧图升级”找到 v2 转换，再读库测试，确认备份在首次覆盖时发生。若结论和源码不符，修正负责该事实的文档，并更新相关交接。
