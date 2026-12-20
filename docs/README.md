# HXLS Next 项目知识入口

接手时先看[协作规约](../AGENTS.md)和[路线图](roadmap.md)。按下面的问题选一行，读约定，再沿链接核对源码和测试。要自己做一张图，直接从[创作指南](creator-guide.md)开始。

## 我现在要做什么

| 任务或现象 | 先读 | 用什么复核 |
| --- | --- | --- |
| 改共享代码、引入依赖或切换工坊与战斗 | [架构决策 001–005](architecture.md) | [内容程序集](../src/Core/Content/Hxls.Content.asmdef) · [模拟程序集](../src/Core/Simulation/Hxls.Simulation.asmdef) · [开发检查](../AGENTS.md#日常维护) |
| 定位存储、工坊、战斗界面与游戏入口 | [运行时依赖图](architecture.md#modules) · [4.9 职责表](plans/step49-architecture.md#boundaries) | [拆分顺序](plans/step49-architecture.md#sequence) · [验收](plans/step49-architecture.md#checks) · [留给 5.x 的决定](plans/step49-architecture.md#handoff) |
| 旧图升级、保存后版本降低、导入失败 | [内容与版本](specs/content.md#formats) | [存档与诊断反例](pitfalls/README.md#storage) |
| 道路相交、站位复用、地图能预览却不能开战 | [图的三层判断](specs/content.md#validation) | [地图对象与出兵](knowledge/cards.md#references) · [错绑与失效](pitfalls/README.md#rebind) |
| 加敌种、改波次或排查空中单位 | [编排约定](specs/content.md#schedule) | [同图对照](knowledge/history.md#maps) |
| 攻击差一帧、收入差一步、换防后误命中 | [战斗和交易](specs/battle.md#trade) | [找到首差](knowledge/cards.md#replay) |
| 已被拦住却不交战、阵亡后仍能撤回，或要规划新的攻击判定 | [4.8 修复与优化](roadmap.md#step48) · [战斗逻辑清单](plans/step48-repairs.md#logic) | [两个反例](pitfalls/README.md#step48-combat) · [验收矩阵](plans/step48-repairs.md#checks) |
| 多人如何占位、邻路是否拦得住、定点攻击落地打到谁 | [接敌与区域规则](specs/battle.md#contact) · [单位包 v2](specs/unit-packs.md#combat-v2) | [潮湾截击练习](creator-guide.md#inlet) · [双端回放](specs/verification.md#contact-replay) |
| 敌情、按钮、暂停、重置或旧回调 | [操作来源](specs/battle.md#actions) | [界面与输入反例](pitfalls/README.md#input) |
| 设置教学、定位待修项或重绑站位 | [配置步骤](creator-guide.md#author-tutorial) · [v9 约定](specs/content.md#tutorial-map) | [图内目标与当局进度](architecture.md#authored-tutorial) · [同名重建](pitfalls/README.md#rebind) |
| 判断是教学卡住还是对局已结束 | [教学验收](specs/battle.md#tutorial) | [双暂停与收尾](knowledge/cards.md#clock) |
| 编辑战斗提示、查找触发时机或接入观察者 | [雾灯桥](creator-guide.md#author-triggers) · [v10 字段](specs/content.md#stage-triggers) | [时钟与事件](specs/battle.md#trigger-runtime) · [提交顺序](architecture.md#battle-facts) |
| 制作和安装单位包、定位缺包 | [工坊操作](creator-guide.md#unit-packs) · [制包与 v11](specs/unit-packs.md) | [启动快照](architecture.md#pack-snapshot) · [两端回放](specs/verification.md#pack-replay) |
| 查询各类资源收纳情况、接入新的单位或资源 | [资源收纳清单](knowledge/resource-inventory.md) · [分批接入计划](plans/asset-adaptation.md) · [实测与推断](knowledge/cards.md#research) | [内容与实例](architecture.md#combat-replays) · [换算与拒绝条件](plans/asset-adaptation.md#换算与拒绝条件) |
| 定验收范围、并行核收候选、失败后补验 | [分级与分工](specs/acceptance.md#tiers) | [执行入口](specs/acceptance.md#commands) · [补验条件](specs/acceptance.md#retry) |
| 比较宿主、确认输入、验证 Windows 包 | [证据与验证层次](specs/verification.md) | [验收反例](pitfalls/README.md#verification) |
| 调查角色与敌人数据、规划迁移、核实战场尺度 | [Step 5.x](roadmap.md#step5) · [调查方案](plans/pre-step5-research.md) · [分批迁移](plans/asset-adaptation.md#unit-migration) | [尺度校准](scale-calibration.md) · [研究证据如何分级](knowledge/cards.md#research) |

## 这条结论归哪里

| 想回答的问题 | 维护位置 |
| --- | --- |
| 为什么这样设计 | [架构决策](architecture.md)。新决定改变旧决定时，注明取代范围和原因 |
| 当前可以依赖哪些行为 | [内容](specs/content.md)、[战斗](specs/battle.md)和[验证](specs/verification.md)规格。给出可观察的输入、结果、失败和兼容条件，指向实现与测试 |
| 何时做，怎样算完成 | [路线图](roadmap.md)拥有进度和验收状态。需要拆解时从待办链接到 `plans/`，详细方案不另设进度表 |
| 过去哪个例子能帮我判断 | [Step 索引](knowledge/history.md)按里程碑定位样例与证据。[知识卡](knowledge/cards.md)讲可迁移的判断方法，[踩坑记录](pitfalls/README.md)讲具体故障与回归 |
| 玩家实际怎样使用 | [创作指南](creator-guide.md)与试玩包的[说明](play.txt)。未合入的候选功能留在任务约定里 |
| 核收过哪个版本，证据在哪里 | 公开行为由同版本的测试、样例和脚本复核。本机总控通过 `local/knowledge/README.md` 找交接、原始结果和资料。缺少本地目录时仍可使用[仓库验证命令](../README.md#本地验证) |

## 怎样维护一条记录

一条记录解决一个可以重新判断的问题。先检索相关术语、API、示例 ID 或测试名。能补到已有条目时直接修订。只保留会影响下次实现或验收的事实。

- **规格**写适用范围、入口、成功和拒绝的可观察结果、兼容样本及测试。候选约定标清范围，合入时核对实现再更新。
- **计划**写触发条件、输入、产出、验收和明确留待以后处理的事项。勾选只改路线图。
- **知识卡**写一个问题、判断依据、能推翻它的条件和证据链接。**踩坑记录**另写最小复现、实际原因、处理措施与防回归入口。
- **换版本时**，行为已改变就更新现行规格。仍能解释旧档案或回放的历史差异放在原例旁，注明适用时期。过期且无复用价值的建议删掉。不要让多篇文档各自维护一套数值表。

文档使用仓库相对路径。经常引用的小节优先用稳定的显式锚点。修改后运行 [check-docs.ps1](../tools/check-docs.ps1)，再沿一条实际任务路径从入口读到测试。脚本的检查范围见[验证约定](specs/verification.md#docs)。
