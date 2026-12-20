# Step 索引 · 用哪张图复核

[知识入口](../README.md) · [路线图](../roadmap.md) · [如何复用验收](../specs/verification.md#reuse)

按问题选一个最小样本。下列短提交号用于在迁移后的 Git 历史中定位变更。交接和派工另查完整 SHA、父关系与当前分支。示例结果按 **4.5 集成版** 的默认输入描述，历史提交中的格式或数值可能不同。`tick` 指已推进的逻辑步数。

<a id="maps"></a>
## 从方格到编队

| 阶段与历史入口 | 建议动手做的对照 | 能查出的错误 |
| --- | --- | --- |
| 独立原型 `3ea8fdd` | [Tideway](../../content/base/stages/tideway.json) 在 21、24 部署，再用[对照表](../creator-guide.md#对照结果)换掉一座 | 只验证能启动，漏掉坐标、结算顺序和跨宿主差异 |
| 运行时工坊 `90867c5` | 导入[灯塔湾](../../examples/lantern-bay.json)副本，在 C3、F4 部署。半成品另存、重开，验证原文件不变 | 混淆方格坐标与行优先索引，或把未完成草稿送进战斗 |
| 双汐汇流 `1eaa2ca` | [原图](../../content/base/stages/twinwake.json)从 v2 演进到 v3。两塔加地面迟滞与只上两塔均在第 665 步结束，前者胜、后者负 | 只对结束步数，漏掉共享道路的阻挡、漏怪与核心生命 |
| 3.1 `8e14413` | [折光湾](../creator-guide.md#折光湾练习)点 E4，再撤销。自动路线数应为 3 → 5 → 3 | 将视觉交叉当作连通，拆路后丢失拓扑或历史 |
| 3.1.5 `4e2f69d`、`12744f5` | [目录](../../unity/Assets/_Project/Tests/EditMode/MapFolderTests.cs)跨层拖放、重开、试玩返回。另测未保存时关窗 | 目录索引与地图文件混写、重复退出。[相关反例](../pitfalls/README.md#storage) |
| 3.2 `c3c7418`、`e9e311f` | 在[潮闸](../../examples/tidegate.json)滑动地面位，观察[路形和阻挡](../../tests/Core.Tests/SlidingBlockTests.cs)，再将手动位置清空重开 | 改了道路长度、在交叉道路上误拦、空表被当成自动推荐 |
| 3.3 `bafee14` | [钟楼港](../creator-guide.md#钟楼港练习)有六种走法，只选了三条。给一队换路，重查原路线的引用 | 把所有可通行路径都当作实际出兵，重排后仍按旧下标定位 |
| 3.3 补充 `189298a` | [叠浪堤](../../examples/breakwater.json)比较并排、种子和出发时间。[掠风港](../../examples/skyreach.json)在同一投影点观察地空两组 | 将排数当人数、重开散列漂移或飞行单位被地面位截获 |

## 从战斗到教学

| 阶段与历史入口 | 可以复用的判断方法 | 去哪里复核 |
| --- | --- | --- |
| 3.4 前置至 `801e708` | 横风渡比较不同敌种和阵容，弦月岬比较战中交易和逐步轨迹。旧例先找第一处事件差别 | [横风渡](../creator-guide.md#横风渡练习) · [弦月岬](../../tests/Core.Tests/MoonhookTests.cs) · [回放卡](cards.md#replay) |
| 3.4 `ed07d38`、`4f30fc9` | 空白图点诊断，断路图跳转到对象。修复后检查问题刷新、预览与试玩。截图要采到实际反馈区 | [修复流程](../creator-guide.md#检查和修复断路) · [诊断与截图](../pitfalls/README.md#verification) |
| 4.0 研究 | 从目标、敌情和独立确认起逐项问玩家能否做完。保留当时能力边界，按当前实现复查 | [S0 工坊评估](../workshop-gap-assessment.md#sample)记录较早的研究，4.0 教学问题与后续实现的映射见[教学验收](../specs/battle.md#tutorial) |
| 4.1 `201e89d`、`8ea33c6` | [码头演练](../../examples/quay-drill.json)限制两个守方和初始余额，检查规则保存、选择、报价和拒绝 | [读写](../../tests/Core.Tests/Step41RulesTests.cs) · [核心](../../tests/Core.Tests/Step41BattleTests.cs) · [界面](../../unity/Assets/_Project/Tests/EditMode/Step41PlayerTests.cs) |
| 4.2 `ac48ae6`、`64fbc50` | 钟楼港跨波保持筛选。双汐汇流的南入口从首波空组到下波有兵。另测快速双击开始、取消不撤防和重置 | [操作步骤](../creator-guide.md#试玩时核对本波敌情) · [输入反例](../pitfalls/README.md#input) |
| 4.2 收尾与 4.3 启动 `3290a54` | 射程、地图单位与吸附精度分开测量。缩放镜头不能改变命中 | [尺度校准](../scale-calibration.md) · [研究卡](cards.md#research) |
| 4.3 `ef652d9`、`c1caeb4` | 码头演练用同组部署分别跑教学与普通局。比较收入、指定实例、首次拦截和结算，再核对战后放行 | [教学步骤](../creator-guide.md#在码头演练体验教学) · [时钟卡](cards.md#clock) · [异常路径](../../tests/Core.Tests/Step43C2RecoveryTests.cs) |
| 4.4 `67e91ef`、`3bbb956`、`0fbb3aa` | [岔口哨所](../../examples/forkwatch.json)指定第二入口、共用坡道中的地面位。另用码头副本保存缺项、定位修正、试玩、关闭教学再保存 | [作者步骤](../creator-guide.md#author-tutorial) · [教学对照](../specs/battle.md#tutorial) · [同名重建](../pitfalls/README.md#rebind) · [窄屏回归](../pitfalls/README.md#input) |
| 4.4.1 `102c8b9` | 大图先分路测能否起手，再同时出兵看是否来得及。漏敌按出发减击败减仍在场计算，核心生命封底时只看扣血会少算 | [尺度与选点](../scale-calibration.md) · [独立复算](../../tools/Calibration/Program.cs) |
| 4.5 `8a46182` | [双溪桥](../creator-guide.md#twinbrook)重开后临时改名并撤销。战后返回，重做应恢复临时标题，再撤销应恢复已保存状态。这样能区分返回原会话与重新载入同一文件 | [工坊旅程](../../unity/Assets/_Project/Tests/EditMode/Step45WorkshopTests.cs) · [教学与空场](../specs/battle.md#tutorial) · [两路覆盖](../scale-calibration.md#twinbrook) |
| 4.6 触发器与图鉴 | [雾灯桥](../../examples/trigger-bridge.json)开战先提示，决斗员实际拦截才高亮。切换敌人和守方卡片，修改规则、整批撤销、保存重开再试玩 | [规则格式](../specs/content.md#stage-triggers) · [时钟和订阅](../specs/battle.md#trigger-runtime) · [工作台](../../unity/Assets/_Project/Tests/EditMode/Step46WorkbenchTests.cs) · [图鉴](../../unity/Assets/_Project/Tests/EditMode/Step46LibraryTests.cs) |
