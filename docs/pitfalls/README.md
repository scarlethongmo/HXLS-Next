# 踩坑记录 · 复现、处理和回归

[知识入口](../README.md) · [历史样本](../knowledge/history.md) · [验证规格](../specs/verification.md)

按症状定位。每项说明历史故障或需要主动防守的反例。修改涉及的入口时按最后一列复验。

<a id="storage"></a>
## 保存后原图不见、布局变化或退出异常

| 最小操作与症状 | 判断与处理 | 修改何处时复查 |
| --- | --- | --- |
| 打开 v2 不编辑就关闭，或连续覆盖两次。旧字节丢失 | 读取只做内存转换。首次覆盖保留 `.v2.bak`，后续不能用新内容覆盖备份。外部改写后拒绝旧修订覆盖 | 修改[草稿库](../../src/Host/Storage/DraftLibrary.cs)时跑[首次备份和陈旧写入](../../unity/Assets/_Project/Tests/EditMode/DraftLibraryTests.cs)，校对原始字节 |
| 手动清空站位，保存重开又出现推荐 | 字段省略与显式空表有不同含义。检查序列化是否丢了空表，切换自动模式须有明确操作 | 修改[格式](../specs/content.md#formats)或推荐逻辑时复验[手动空表](../../tests/Core.Tests/SiteTests.cs)和库重开 |
| 拖动整个目录或载入损坏索引后，地图被改写 | 目录索引与地图文件分开。拒绝循环、外部变更与损坏索引，保留原件。改层级前后比较文件内容 | 改[目录操作](../../src/Host/Storage/MapFolders.cs)时复验[拖动和损坏索引](../../unity/Assets/_Project/Tests/EditMode/MapFolderTests.cs) |
| 3.1.5 的 Windows 关窗崩溃。打开有未保存改动的地图，点关闭、取消，再确认关闭 | 在 `wantsToQuit` 判断未保存状态，确认后排队，在更新循环只发起一次退出。避免重复进入原生退出过程 | 修改[退出状态](../../unity/Assets/_Project/Runtime/PlayerLifetime.cs)与[场景回调](../../unity/Assets/_Project/Runtime/TidewayPlayer.cs)或升级 Unity 时，普通窗口验证取消后能继续编辑、确认后进程退出，检查退出日志 |

<a id="rebind"></a>
## 选中了错误对象，或提示把人送到死路

- **4.9 切页与取消输入**。移动高台到合法位置，在抬起前发送 `PointerCancelEvent`。确认回到原修订且保留重做。拖动波次时间轴进入试玩，再松开旧指针，隐藏草稿应保持不变。[手势回归](../../unity/Assets/_Project/Tests/EditMode/Step45WorkshopTests.cs)用面板事件核对。切图后向复用的生命输入框发送上张图的旧值事件，确认[输入控件](../../unity/Assets/_Project/Runtime/Studio/NumberControl.cs)不会把事件值写回当前图，再验证正常输入仍可用。[延迟事件测试](../../unity/Assets/_Project/Tests/EditMode/Step49StudioInputTests.cs)
- **4.9 教学试玩返回**。在目录进入教学后返回工坊，检查教学面板自身隐藏、任务文本清空，退出工坊时恢复原局的暂停状态和时间余量。仅隐藏 HUD 根节点会留下退役对局的面板绑定。复验[教学返回](../../unity/Assets/_Project/Tests/EditMode/Step44PlayerTests.cs)和[切局中的旧回调](../../unity/Assets/_Project/Tests/EditMode/Step49SessionTests.cs)。
- **4.8 目录定位**。准备 32 张可读地图，滚动并选中第 30 张，刷新或直接试玩后返回。只核标题和选中样式会漏掉列表跳回顶部。`ScrollView.Add` 和直接往内容区补行的逻辑父级不同。等卡片布局完成后核实当前选择与实际显示层级，再滚动。改[目录](../../unity/Assets/_Project/Runtime/Studio/MapCatalog.cs)时跑独立窗口 [CheckCatalogReturn](../../unity/Assets/_Project/Runtime/StudioSmoke.cs)，检查选中行中心落在可视区域。
- **3.4 空白图**。连续点缺入口、缺核心两项。两项都可能没有路点 ID，只比较 ID 会跳回第一项。保留当前快照的具体诊断，工具、页面或草稿变化后重新定位。改侧栏时验 [BlankMapKeepsTheSelectedIssueEvenWithoutAPoint](../../unity/Assets/_Project/Tests/EditMode/StudioInspectionTests.cs) 及同文件混合问题用例。
- **4.1 导入规则**。分别制造重复 `initialBalance` 和越界余额。两种错误可能返回同一字段。双语提示应同时说明唯一性和合法取值，保留可安全显示的定位信息。新增格式时检查[提示分派](../../unity/Assets/_Project/Runtime/Studio/StudioDiagnostics.cs)与[损坏文件测试](../../unity/Assets/_Project/Tests/EditMode/Step41StudioTests.cs)。
- **4.1 部署建议**。名册仅含地面单位，地图只有高台。交集为空时，提示回工坊修改名册或站位。再加一个地面位，才可提示换站。缺款另按实际报价提示。改[部署栏](../../unity/Assets/_Project/Runtime/BattleView/LoadoutPanel.cs)时跑[名册与地形](../../unity/Assets/_Project/Tests/EditMode/Step41PlayerTests.cs)。

### 4.4 教学目标的防回归用例

从[可配置路网](../specs/content.md#tutorial-map)开始，用[引用与历史](../../tests/Core.Tests/Step44C2BindingTests.cs)、[覆盖诊断](../../tests/Core.Tests/Step44C2DiagnosticsTests.cs)和[工坊组件](../../unity/Assets/_Project/Tests/EditMode/Step44StudioTests.cs)复验。

1. 在 Forkwatch 删除已绑定高台，保存、重开，再在 `(850, 550)` 放置高台。即使重新分配了 `platform1`，原引用仍须为空，布局可预览，试玩受阻。作者显式选择后才生效。
2. 自动站位可预览，再采用推荐。站位已变成手动，教学引用仍由作者指定。撤销时检查布局与绑定始终来自同一快照。
3. 保留北路，只给南边的路线编队。北侧重点入口和仅北路经过的目标地面位要分别报 `TutorialEntryUnused` 与 `TutorialGroundUnused`。定位时提供修改编排的入口。

<a id="step48-spatial"></a>
## 空间接敌在斜路上立刻解除，或高速回程漏拦

两种故障都可以从[阻挡测试](../../tests/Core.Tests/Step48BlockTests.cs)单独重现。以下步号和坐标针对测试输入。

- **取整误脱离**。从 `(50,50)` 走向 `(850,850)`，守方位于 `(450,450)`，进入距离为 1。旧候选第 57 步停在 `(449,449)`，距离平方 2 已超过外圈的 1.44，第 58 步误放行。只修正接触坐标的整数落点，不改变与其他候选比较的时间。
- **只看步边界**。在 `(450,250)` 处折向 `(450,350)` 再折返，进入距离 50。首次接敌后撤回重购。速度 400、每格耗时 1 时，整次出圈和再入可能在一步内发生。看两个端点会漏掉 `(450,300)` 的第二次接敌。沿拟走路径找到首次越过外圈的进度，再用实际走过的部分决定是否生效。
- **空岗换防**。点位解除时还不知道接替者的范围。若借用名册最大范围，仅加一名从未上场的角色就可能改变回程。若等部署时回扫全部行程，长折返路会在单步内重复取样。沿已走路径记录各站的最远距离平方，同一个编队位置只算一次，空间守方实际到岗时再作比较。

核对[裁决与脱离](../specs/battle.md#contact)时同时记录站位、实例、占用、进度、前后坐标和首次不同的步号。只看胜败无法判断是否重复拦截。

<a id="step48-combat"></a>
## 战斗仍在走时却不再交战，或阵亡后仍能退款

以下是 4.7 代码上的两组复现。处理方案与回归边界见 [4.8 计划](../plans/step48-repairs.md#checks)。步号和余额是这组输入的观测值。

**小半径编队。** 在独立测试目录复制[原创敌方作者输入](../../content/step47/author/shoal.json)，另取包 ID，首名敌人只改 `radius=4`、`range=0`，按[制包说明](../specs/unit-packs.md)生成。用[潮闸](../../examples/tidegate.json)的直路、站位与行进速度，核心生命设 3。按 [v11](../specs/unit-packs.md#map)声明生成的包和摘要，初始 400，只允许 `base:guard`，无触发器。显式路线只走 `channel`，一波一组两名上述敌人，双人并排、间隔 45、两项延迟均为零。只在 `gate` 买决斗员并开战，给实验设置步数上限。

- 第 64 步占位。到第 100,000 步仍未暂停，守方和被挡敌人均可起手，命中次数为零。此时撤回守方可解围。只改为单列或把半径改为 5，均在第 184 步结束。交替编队和散开种子 6 也能触发停滞。
- [拦截](../../src/Core/Simulation/RoadBattle.cs)按道路进度占位并停止移动，[编队](../../src/Core/Content/SpawnGroup.cs)让该敌人保持 25 的横向偏移。[近战检查](../../src/Core/Simulation/Combat.cs)只够到 20 + 4。决斗员没有正常的定时释放，双方都拿不到可攻击目标。回归同时检查占位双方、前摇、实际扣血及无后续输入时能否结算。

**致死命中通知抛错。** 沿用 [重装兵与决斗员](../../tests/Core.Tests/Step46FactTests.cs) 中 `BruteDamageIsClampedAndGuardDestructionFollowsLegacyCallbacks` 的布阵。仅在守方生命首次变零的 `Hit` 订阅中抛出测试异常。调用方捕获后，在下一次 `Step` 前用当局 `Actions.Withdraw(0)` 尝试撤回。

- 正常对照在第 255 步完成移除，拒绝退款。故障组停在第 254 步，生命为零但交易仍接受，余额 380 → 430。把异常移到销毁事实的 `FactCommitted`，内部清理仍能完成。该反例依赖故障注入和命令时机。
- [旧通知](../../src/Core/Simulation/Combat.cs)发生在扣血与清理之间，异常越过[收据作废](../../src/Core/Simulation/Deployment.cs)，[操作收尾](../../src/Core/Simulation/BattleFact.cs)仍会清空待发事实并允许下一条输入。只拒绝零生命退款仍会留下时钟和事实差异。复验需比较完整步骤和下一条交易。

<a id="input"></a>
## 按钮看得见，点击却落错地方

| 复现 | 处理与边界 | 复查 |
| --- | --- | --- |
| 4.2 钟楼港切到南入口再点原位置的“全部”，命中了标题。英文窄屏部署数末位截断 | 居中面板随内容缩短而整体移动。顶部固定，焦点边框预留空间，标题、计数和取消按钮分开检查 | 改[样式](../../unity/Assets/_Project/UI/Hud.uss)和[敌情面板](../../unity/Assets/_Project/Runtime/BattleView/IntelPanel.cs)时检查中英、长短名单与末组的实际命中 |
| 快速双击开始，或在旧局按住、重置后松开 | 开始与暂停虽在同一位置，也要分别识别手势。旧控件和旧来源均须失效。保护期后主动暂停和继续仍应有效 | 修改[战斗按钮](../../unity/Assets/_Project/Runtime/BattleView/BattleButtons.cs)时跑[快速连按与旧指针](../../unity/Assets/_Project/Tests/EditMode/Step42PlayerTests.cs)，再做普通窗口操作 |
| 桌面合成键无反应，组件测试却通过 | 记录版本、焦点、输入路径和实际画面。实体键、桌面合成、Unity 虚拟设备分别验收。4.1 实体 F5 与 Esc、4.2 实体 F5 和快速双击、4.4 岔口哨所实体 F5 试玩和 R 教学重试有确认。只覆盖实际确认的组合 | 改[输入宿主](../../unity/Assets/_Project/Runtime/TidewayPlayer.cs)时按[证据层次](../specs/verification.md)复测。工具拦截的按键列为未测，不推断根因 |
| 4.4 英文 960 × 600。窗口高度缩小 48，首页画布却缩小了 65，Core 与图标分行。定位规则后，选中的 119 难以辨认 | 统计栏新增状态后换行，额外占用 17。缩紧分隔，图例只在整组之间换行，输入框选区保留文字对比度 | 改[目录](../../unity/Assets/_Project/Runtime/Studio/MapCatalog.cs)时保留[原缩放断言](../../unity/Assets/_Project/Runtime/WorkbenchSmoke.cs)，同时看 `authored-home.png` 和 `authored-rules.png`，核实位置与文字 |

### 加入常驻按钮后，敌人卡只剩半行

4.6 在地图属性下另加一行，英文 960 × 600 的编排页切到空中组时，攻击机按钮中心落在滚动区域外，实际拾取到了检查器。把教学与触发器并排，保留原按钮命中检查。以后新增常驻入口时，用[敌种切换](../../unity/Assets/_Project/Runtime/EnemySmoke.cs)核对窄屏最后一行和滚动裁切，别只看新入口本身。单独验证控件和无画面回放都可能漏掉这个问题。

<a id="verification"></a>
## 验收失败，先看测到了什么

- **4.7 内存工坊**。[编辑器诊断测试](../../unity/Assets/_Project/Tests/EditMode/StudioInspectionTests.cs)构建首页时没有绑定草稿库。新增包计数后，两项测试在选择问题前就抛出空引用异常。[首页](../../unity/Assets/_Project/Runtime/Studio/MapCatalog.cs)在这种情况下显示零个外部包，保留原诊断断言。改动依赖磁盘的入口时，同时核对内存编辑器和[真实草稿库](../../unity/Assets/_Project/Tests/EditMode/Step47PackHostTests.cs)。
- **画面取样**。3.4 空白草图的中央只有网格，诊断在右侧。发现颜色种类不足时，先看原图和取样区域。用[截图检查](../../tools/unity.ps1)核对检查器区域，保留原阈值和空图、已有道路两种输入。
- **布局时机**。4.2 截图协程可能在帧末恢复，重建后立即读到 `NaN` 或零尺寸。更改[StudioSmoke](../../unity/Assets/_Project/Runtime/StudioSmoke.cs)等脚本时，先让布局完成，再检查坐标有限、尺寸为正和实际拾取对象。不能用额外推进战斗或直接调用按钮回调来消除失败。
- **自动迁移**。Unity 运行后出现 `Mobile_RPAsset.asset` 差异，先核对启动前状态、实际差异、编辑器版本和构建输入。将自动迁移与功能交付分开报告。保留其他工作树的现场，按[协作规约](../../AGENTS.md#日常维护)处理。候选提交范围正确和工作树干净是两项检查。
- **失败复验**。保留首次失败，记录后续版本改动、补验入口和可沿用部分。测试报告要能追到实际代码版本。迁移前的交接号需用现有 Git 图和文件内容重新定位。详见[合流检查](../specs/verification.md#reuse)。
