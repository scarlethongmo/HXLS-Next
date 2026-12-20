# 战斗规格 · 从玩家意图到结算

[知识入口](../README.md) · [战斗与经济决策](../architecture.md#combat-replays) · [P01–P10 操作表](../architecture.md#player-actions)

适用基线为 Step 4.1–4.3 的路网局。方格图继续走 `ToggleTower` 等原入口。这里列宿主和核心之间可验证的约定。价格、属性和时间常量分别由[经济](../../src/Core/Simulation/BattleEconomy.cs)、[守方名册](../../src/Core/Simulation/Defender.cs)和[敌种目录](../../src/Core/Content/EnemyCatalog.cs)维护。

<a id="actions"></a>
## 操作来源和过期请求

[Battle](../../src/Core/Simulation/Battle.cs) 每局持有自己的 [PlayerActions](../../src/Core/Simulation/PlayerActions.cs)。宿主保存选位、筛选和焦点。接收结果时，先确认 `Source` 仍是当前 `Battle.Actions`，再看操作类型、是否接受和该操作的结果字段。

| 输入或情境 | 应观察到 | 最小反例 |
| --- | --- | --- |
| `QueryIntel` 自动刷新 | 当前波计划，沿用入口筛选。计划人数不因已出发而减少 | 只查询不产生开场查看事实 |
| `ViewIntel` 主动查看 | 校验预期波号，按实际组和路线起点过滤。准备期有效查看可以满足开战条件 | 旧波号为 `StaleWave`，合法空入口为 `NoGroups`，未知入口为 `UnknownEntrance` |
| `ConfirmStart` | 独立确认。普通局允许空场开战。开启查看前置时须先主动查看有效分组 | 重复确认不得转成暂停。关窗也不会开战 |
| 选位和取消 | 地图、战场编号、部署栏落到同一站位，取消只清界面选择 | 取消后原驻守、实例和余额不变 |
| 重置、切图或回调内重入 | 重置换操作来源，旧请求拒绝。结算中禁止重入 | 两局可同图、同站位、同实例号，旧结果仍须丢弃 |

核对[跨波筛选](../../tests/Core.Tests/Step42C2IntelTests.cs)、[来源和重入](../../tests/Core.Tests/Step42C2RunTests.cs)和[按住后重置](../../unity/Assets/_Project/Tests/EditMode/Step42PlayerTests.cs)。显示层的手势失效另见[界面反例](../pitfalls/README.md#input)。

<a id="trade"></a>
## 交易、时钟与实例

1. **报价**。名册和站位地形先决定可选项。缺款仍可显示价格及差额。`QuoteDeploy`、`QuoteWithdraw` 是预览。执行时由[部署逻辑](../../src/Core/Simulation/Deployment.cs)同步重验。名册外、错误地形、伪造同 ID 的定义分别处理。
2. **成交**。以本局成功结果中的变更、站位、单位和实例为准。换防一次结算净额，保留出手顺序并换实例。撤回结果指向原实例，撤后新购排至末尾。战前全退，开战后主动撤回按半价向下取整，阵亡无退款。
3. **拒绝**。缺款或重复购买要保留原驻守、已绑定目标和攻击时钟。`TradeRejected` 带执行时的拒绝报价。`CommitFailed` 只用于报价允许但提交失败的情形。普通缺款用例不能证明后者已覆盖。[交易回归](../../tests/Core.Tests/Step42C2TradeTests.cs)
4. **逻辑步**。两次 `Step` 之间处理玩家输入。一步中先出发、战斗，再按规则移动和处理到达，推进时钟、判定胜负、同步经济，最后检查教学边界。暂停或终局不继续推进。暂停期间普通运行局仍能交易，已结算的胜负不允许继续买卖。
5. **锁定**。攻击起手绑定实际实例。撤换、死亡或脱靶会使原命中失效，不能把待结算攻击转给新占位者。地面阻挡按实际路线与空席判断。飞行单位穿过站位投影也不会被拦。[战斗用例](../../tests/Core.Tests/Pre34CombatTests.cs) · [交易原子性](../../tests/Core.Tests/BattleTradeTests.cs)

<a id="tutorial"></a>
## 可选教学 · 从 4.0 的问题到可执行检查

4.0 将教学拆成八个玩家问题。下表给出跨 Step 的验收方法。各轮任务卡中的 T 编号仅在该轮有效，引用时附带 Step。

| 4.0 的问题 | 已集成行为与观察点 | 判断失败的反例 |
| --- | --- | --- |
| T01 目标 | 4.3 在内置码头演练直接试玩、未交易的准备期可选，指向本局入口和核心 | 同名、同 ID 的外来副本冒领内置入口 |
| T02 敌情与开战 | 确认目标后，主动查看和独立开始分两次输入 | 默认筛选、自动刷新或空组解锁 |
| T03 名册与资源 | 4.1 规则传入实际战斗。部署首塔后按当前收入决定是否等待 | 在余额未够时停住逻辑时钟导致永远无法购买 |
| T04 部署 | 教学按指定站位和单位的成功成交推进 | 点错站、取消、报价或旧回调触发下一步 |
| T05 查看与调整 | 观察指定实例首次真实拦截，战后主动查看该实例 | 仅凭选中、累计拦截数或位置相同便放行 |
| T06 引导与权限 | [TutorialStatus](../../src/Core/Simulation/Tutorial.cs) 持有唯一进度，旧入口和新命令共享限制 | UI 禁用了操作，其他公开入口却可绕过 |
| T07 暂停与推进 | 玩家暂停与教学停时分开记录。批量推进到停点即止 | 解除一路连带解除另一路，恢复时追赶多余时间 |
| T08 结束与重试 | 胜负由模拟器决定。正常胜利只读查看、确认后放行一次。异常进入恢复，可重试或返回 | 早胜、失守、目标丢失被当作教学完成 |

复现用[码头演练](../../examples/quay-drill.json)。按[操作步骤](../creator-guide.md#在码头演练体验教学)行动，依次核对第 30 步可买、第 154 步首次拦截、第 322 步胜利。实际推进取决于余额、实例和状态。回归检查见[逐步及事件差分](../../tests/Core.Tests/Step43C2ClockTests.cs)、[异常优先级](../../tests/Core.Tests/Step43C2RecoveryTests.cs)与[真实组件](../../unity/Assets/_Project/Tests/EditMode/Step43PlayerTests.cs)。

**4.4 候选的交界**。在具备[可配置教学核心](content.md#candidate)的版本上，单参数 `Battle.CreateTutorial(map)` 使用图内配置。显式站位工厂保持旧行为。普通构造和 CLI 继续自由开战。核收时还要验证编辑器试玩、目录、副本和关闭配置的路径，不能用核心通过推断 UI 已交付。
