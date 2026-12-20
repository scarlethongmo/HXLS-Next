# 资源收纳清单

[知识入口](../README.md) · [4.7 范围](../roadmap.md#step47) · [两包验收](../plans/asset-adaptation.md#pack-trial) · [验证口径](../specs/verification.md)

**4.8 示例调整。** 4 名基础守方、4 种基础敌人保持原样，潮湾截击追加 2 名守方和 3 种敌人。工坊首页有 11 张示例。[灯塔湾](../../examples/lantern-bay.json)从场景移到独立导入练习，保留原 JSON 和文件导入验证。[场景与打包清单](../architecture.md#distribution)分开核对。安装 4.7 的两份原创包后另有 2 名守方和同一展示组的 2 种敌人。这两包和浅滩守桥仍通过独立安装及导入使用。

## 按类核对

下表的三个数量列只统计当前登记的可插拔 Next 内容包所含资源。每类按稳定定义 ID 去重。0 表示没有登记项，横线表示不纳入游戏。内置能力与资料侧盘点均不进这三个数。

| 资源类别 | 当前工程与复核入口 | 已转换 | 已接入 | 已验收 | 核收重点 |
| --- | --- | ---: | ---: | ---: | --- |
| 守方与价格 | [定义与价格](../../src/Core/Content/UnitCatalog.cs)和[交易](../../src/Core/Simulation/BattleEconomy.cs) | 2 | 2 | 2 | 站位、资格、费用、余额和对象身份 |
| 敌人与战斗变体 | [敌种](../../content/step47/packs/shoal/pack.json)与[单位卡](../../unity/Assets/_Project/Runtime/Studio/UnitLibraryPanel.cs) | 2 | 2 | 2 | 图鉴分组不代替战斗 ID，具体变体应改变卡面与实战 |
| 技能、状态与 AI | [现有战斗行为](../specs/battle.md)由核心实现 | 0 | 0 | 0 | 区分技能等级、持续状态、区域效果和组行为，缺少必需能力时拒绝 |
| 地图、路线与波次 | [工坊目录](../../unity/Assets/_Project/Runtime/Studio/MapCatalog.cs)与[关卡格式](../specs/content.md#formats) | 0 | 0 | 0 | 稳定引用、重开、波组时序、缺依赖时可修复 |
| 教学与触发器 | [固定教学](../creator-guide.md#author-tutorial)及[关卡触发器](../creator-guide.md#author-triggers)随地图保存 | 0 | 0 | 0 | 站位绑定、暂停、顺序及终局清理 |
| 图标、立绘与卡面 | [单位图鉴](../../unity/Assets/_Project/Runtime/Studio/UnitLibraryPanel.cs)可展示属性 | 0 | 0 | 0 | 缺图回退，外观与战斗身份分开 |
| 单位模型、骨骼与皮肤 | [战斗表现](../../unity/Assets/_Project/Runtime/BattleView/CombatView.cs) | 0 | 0 | 0 | 比例、朝向、骨架和替换前后的行为一致性 |
| 场景、物件与光照 | [战场视图](../../unity/Assets/_Project/Runtime/BattleView/BoardView.cs) | 0 | 0 | 0 | 场景坐标与战斗路网分离 |
| 网格、材质与纹理 | [内置材质](../../unity/Assets/_Project/Runtime/Surface.mat) | 0 | 0 | 0 | 共享依赖、贴图引用与目标平台 |
| 动画与特效 | [表现与结算边界](../architecture.md) | 0 | 0 | 0 | 播放、缺失或跳过均不能改变结算 |
| 音乐、语音与音效 | 尚无该类外部包 | 0 | 0 | 0 | 绑定与静音回退，按音源核对许可 |
| 文本、本地化与字体 | [宿主文案](../../unity/Assets/_Project/Runtime/SharedUI/PlayerText.cs)与系统字体回退 | 0 | 0 | 0 | 缺字回退、纯文本、字体分发范围 |
| 剧情、影像与界面资源 | 尚无该类外部包 | 0 | 0 | 0 | 另行核对用途与来源，不能随单位数据自动带入 |
| 包清单、依赖与版本 | [发现和恢复](../specs/unit-packs.md) | 2 | 2 | 2 | 按包 ID 计数，分别核对版本、摘要和依赖 |
| 研究索引、原始组件与预览缓存 | 仅在资料侧使用 | — | — | — | 不进入内容包、版本库或发行包 |

<a id="counting"></a>
## 登记口径

- **盘点**记录资料侧已有文件、分类和核查范围。文件数、展示分组、战斗定义和局内出场次数分开。一个模型的多种导出格式不能当成多个单位。
- **已转换**要求有可追溯的使用依据、稳定 ID、格式版本和通过离线校验的包产物。候选换算、研究卡、文件复制或只建立字段对照都不计入。
- **已接入**要求目标宿主从包发现并解析该项，在对应入口实际选用。**已验收**还需有对应版本的行为证据和异常检查。只在命令行通过时应注明 Unity 缺口。
- **可分发**单独记录授权范围及发行清单。技术验收不授予分发许可。来源不明的条目留在资料侧。包 ID、版本和摘要由运行时清单提供，本页供人查阅。
- 同一范围内，已验收数不超过已接入数，已接入数不超过已转换数。换版时重新判断哪些证据可沿用。撤回时更新在用数量，保留撤回原因和历史版本。

## 批次记录

总控每次接收、换版、验收或撤回时更新分类表和下方批次。按包、版本、资源类别分行。提供可在仓库中复核的清单与验证入口，原始资料、完整摘要对照、机器路径及许可凭据保留本机。

| 包 ID 与版本 | 资源类别 | 变动与在用数量 | 来源与分发范围 | 清单、证据与缺口 |
| --- | --- | --- | --- | --- |
| jetty v1 | 守方与价格 | 新增 2，护堤手、岸灯塔 | [原创作者输入](../../content/step47/author/jetty.json)，随工程提供，未列入发行包 | [定义](../../content/step47/packs/jetty/pack.json) · [单局交易](../../tests/Core.Tests/Step47PackBattleTests.cs) |
| shoal v1 | 敌人与战斗变体 | 新增 2，轻型与重型浅滩艇 | [原创作者输入](../../content/step47/author/shoal.json)，随工程提供，未列入发行包 | [定义](../../content/step47/packs/shoal/pack.json) · [编队与图鉴](../specs/unit-packs.md#复核两端) |
| jetty v1 | 包清单、依赖与版本 | 新增 1，无外部依赖 | 本批原创，随工程提供 | [SHA-256](../../content/step47/packs/jetty/pack.sha256) · [缺包与恢复](../../unity/Assets/_Project/Tests/EditMode/Step47PackHostTests.cs) |
| shoal v1 | 包清单、依赖与版本 | 新增 1，无外部依赖 | 本批原创，随工程提供 | [SHA-256](../../content/step47/packs/shoal/pack.sha256) · [文件与隔离](../../tests/Core.Tests/Step47InstalledPacksTests.cs) |

[两包同图](../../content/step47/maps/jetty-shoal.json)的 `requires` 保存本批完整摘要。只验收现有战斗模板和双语名称。未接入来源侧战斗表、美术、音频或脚本。

## 4.8 原创战斗样本

| 内容 | 在用数量与用途 | 来源、分发及核对 |
| --- | --- | --- |
| inlet 内容版本 1，包格式 2 | 守方 2 名，守湾卫士和潮鸣炮。地面敌人 3 种，轻型、重型与穿行潮舟 | [原创作者输入](../../content/step48/author/inlet.json) · [定义](../../content/step48/packs/inlet/pack.json) · [摘要](../../content/step48/packs/inlet/pack.sha256)。无外部依赖 |
| 潮湾截击 | 内置示例 1 张，使用上述全部 5 个定义 | [地图 v11](../../content/step48/maps/inlet.json) · [场景资产](../../examples/bundled/inlet-map.json) · [接敌回放](../specs/verification.md#contact-replay) |

地图和 [inlet 包](../../examples/bundled/inlet-pack.json)随 Windows 客户端内置。现有独立包和地图仍可用于 Sim 与包兼容验证。沿用项目原创几何表现。
