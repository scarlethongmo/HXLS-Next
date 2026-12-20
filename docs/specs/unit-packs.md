# 单位内容包 v1、v2 与地图 v11

[安装和编图](../creator-guide.md#unit-packs) · [地图版本表](content.md#formats) · [资源清单](../knowledge/resource-inventory.md) · [接入计划](../plans/asset-adaptation.md#pack-trial)

## 从作者输入制包

对照 [jetty 守方](../../content/step47/author/jetty.json)和 [shoal 敌人](../../content/step47/author/shoal.json)。在仓库根执行以下命令，只需 Python 标准库。生成的两个包目录位于 Git 忽略区，可以单独复制。

~~~powershell
python -B tools/Pack/build.py content/step47/author/jetty.json local/demo/Packs/jetty
python -B tools/Pack/build.py content/step47/author/shoal.json local/demo/Packs/shoal
python -B tools/Pack/build.py content/step48/author/inlet.json local/demo/Packs/inlet
~~~

[作者格式](../../schemas/pack-source.v1.schema.json)使用 `sourceVersion=1`、原创声明 `origin=original`、用途 `purpose` 和单位约定 `units`。改作新包时给它独立的 `id`。填写本地 `key` 和敌人展示组 `group`。[制包工具](../../tools/Pack/build.py)检查单包、补包名前缀，按作者数组顺序写出 [pack.json](../../schemas/pack.v1.schema.json) 和 `pack.sha256`。作者元数据留在输入侧。工具只替换同一包 ID 的完整规范输出，遇到额外文件、不同包 ID 或不符合规范输出的产物会拒绝。发布改名失败时尝试还原原目录。修改生成的 JSON 字节会改变摘要，保存旧包供原图重放。

<a id="host"></a>
## 宿主发现

- Unity 在启动时扫描用户数据下的 `Packs`。Sim 仅在传入 `--packs` 时扫描指定目录。宿主读取一级子目录，跳过点号开头的暂存目录，检查根、祖先、包目录及文件的链接或重解析点。根不存在等同于空目录。超出 16 个包目录时整批外部包不加载。
- 包目录必须恰有两份普通文件。JSON 使用严格 UTF-8 无 BOM，1–65536 字节。摘要针对原始 JSON 字节，含所有空白。摘要文件为 64 位小写十六进制，允许末尾一个 LF。制包工具递归排序对象键，保留数组顺序，输出紧凑 UTF-8，两文件各以单个 LF 结尾。不要让传输工具改换行。
- [文件扫描](../../unity/Assets/_Project/Runtime/PackFiles.cs)先隔离损坏的目录。[宿主快照](../../unity/Assets/_Project/Runtime/InstalledPacks.cs)将其余包的标签、原文和摘要交给 [UnitCatalog.Load](../../src/Core/Content/UnitCatalog.cs)。内容层复核原文摘要，在冻结前拒绝重复提供者及依赖错误。无关有效包仍可用。标签只定位目录，目录名与加载顺序不决定身份。
- 仅在客户端退出后变更包目录。摘要可检出内容变化，无法认证提供者。只安装来源可信且有权使用的纯数据。没有脚本、联网回退、压缩包加载、热更新或外部美术资源。
- Windows 客户端随场景加载独立的 `inlet` 包，与潮湾截击锁定的内容版本和摘要一致。它不占外置包的 16 个目录额度。以前手动安装的同摘要包会合并为同一个提供者。同 ID 异摘要文件保留在原位置，内容包面板报告冲突，客户端仍使用内置版本。外置包之间的重复规则不变。Sim 独立运行时仍用 `--packs` 指定所需目录。

## 包字段

字段名和 ID 区分大小写。包内对象字段封闭、禁止重复键和类型强转，最多嵌套 16 层。包名与本地键都匹配 ASCII `[a-z][a-z0-9_-]{0,23}` 整串，包名保留 `base`、`local`、`examples`。

| 字段 | 约束 |
| --- | --- |
| `formatVersion`、`id`、`version` | 格式为 1 或 2，包 ID 唯一，内容版本为 1–2147483647 的整数。内容版本和文件格式独立 |
| `dependencies` | 0–15 项，每项含包 `id`、精确 `version` 与 `sha256`。拒绝自引、重复依赖、环、缺包、版本或摘要不符。无效依赖会阻止依赖方入库 |
| `defenders`、`enemies` | 两数组合计 1–8 个定义。跨阵营的 `id` 也须唯一，写作 `包名:本地键`。每个定义含 `nameZh`、`nameEn` 和 `stats`。名称各 1–32 个 Unicode 标量，不能全空白或含控制字符，按纯文本展示 |
| 守方 | `role` 只接受 `tower`、`duelist`、`trap`。价格 `price` 为 1–2400。高台塔须有正射程，地面决斗员为零射程，两者能攻击且 `holdTicks=0`。地面陷阱不攻击，`holdTicks` 为 1–300。均不移动、不飞行 |
| 敌人 | `speed` 必须为正。地空与实际路线匹配。`groupId` 是包限定的展示分组，多个变体可同组。波组只引用具体敌人 ID |
| `stats` | 整数 `health`、`power`、`range`、`radius`、`speed`、`interval`、`windup` 与布尔 `air`。边界和禁用组合见 [UnitStats](../../src/Core/Content/UnitStats.cs)。每秒 30 步，每格 100 坐标单位，速度 100 表示按地图耗时移动，起手间隔包含前摇 |

Schema 验证字段形状。[包解析](../../src/Core/Content/PackJson.cs)、[定义检查](../../src/Core/Content/PackDefinition.cs)与[依赖解析](../../src/Core/Content/PackLoader.cs)分别验证原文、角色约束及安装集合。不要以单份文件通过 schema 推断整批可加载。

<a id="combat-v2"></a>
## v2 的战斗字段

[作者输入 v2](../../schemas/pack-source.v2.schema.json)写 `sourceVersion=2`，制包后为 [formatVersion=2](../../schemas/pack.v2.schema.json)。其余制作步骤、依赖和单位制同 v1。新增字段直接放在对应守方或敌人的定义上，与 `stats` 同级。**每个字段必填**，无相应能力时显式填 0。数值写作整数字面量，例如 `1`。Schema 可能接受 `1.0`，制包和加载均拒绝这种写法。

| 所属与字段 | v2 约束 | 旧包与内置单位 |
| --- | --- | --- |
| 守方 `blockCapacity` | 地面 1–8，高台 0。总占用量上限 | 地面 1，高台 0 |
| 守方 `blockRange` | 决斗员 0–800，其余 0。0 沿用道路拦截点，正值按地图单位加目标身体半径 | 0 |
| 守方 `areaRadius` | 高台 0–800，其余 0。正值使攻击在固定落点重新取圆，攻击射程仍看 `stats.range` | 0 |
| 敌方 `blockCost` | 地面 0–8，飞行 0。0 不可拦截，仍可被攻击 | 地面 1，飞行 0 |

v1 拒绝上述扩展字段。v1 和 v2 可以在同一目录、同一张地图中使用。只改变单位包版本或格式时仍须重新核对地图引用的版本和摘要。判定细节见[战斗规格](battle.md#contact)，示例见 [inlet 输入](../../content/step48/author/inlet.json)和[成品包](../../content/step48/packs/inlet/pack.json)。[包校验用例](../../tests/Core.Tests/Step48PackV2Tests.cs)和[制包负例](../../tools/Pack/test_build.py)分别从两端验证。

<a id="map"></a>
## 地图引用与兼容

[浅滩守桥](../../content/step47/maps/jetty-shoal.json)是独立的 v11 地图。[草稿](../../schemas/draft.v11.schema.json)和[关卡](../../schemas/stage.v11.schema.json)沿用 v10 路网结构，必填 `rules`、`triggers` 和非空 `requires`，可选 `tutorial`。没有触发器时写空数组。名册至少一名，可只选包内守方。最多 132 个互不重复的 ID，包含至多 4 个内置守方和 16 个包各至多 8 个守方。

- `requires` 恰好覆盖名册与所有编队使用的外部定义和它们的传递依赖。按包 ID 的 Ordinal 顺序去重，每项格式与包依赖相同。内置定义与未用包不写入。禁止多写、漏写、重复或乱序。
- v1–v10 拒绝包字段和外部单位引用。正常读入旧路网后可在副本选用包内单位。删去最后一个外部引用后，按剩余能力写回适用版本。装包本身不改变默认名册和存档。
- `StageDraft.TryParse` 加载失败时不产生可保存的替代草稿。缺包、错版、错摘要分别返回 `MissingPack`、`PackVersionMismatch`、`PackDigestMismatch`，带 `requires[i]`、包名和要求的版本。原图保持原样，恢复精确版本和摘要并重启即可重开。未声明的依赖可追到实际使用的守方或敌人字段。

## 复核两端

~~~powershell
dotnet run -c Release --project tools/Sim -- content/step47/maps/jetty-shoal.json --packs content/step47/packs --validate
dotnet run -c Release --project tools/Sim -- content/step47/maps/jetty-shoal.json --packs content/step47/packs platform1=jetty:lamp ground1=jetty:guard
~~~

在部署参数前加 `--trace` 可输出所需包的版本与摘要、成交和战斗事实、每步实例与终局。普通输出保留原有胜负退出码 0 和 1，输入错误为 2。仓库的 [核心检查](../../tools/check.ps1)与 [Studio 无图形检查](../../tools/unity.ps1)各自驱动同一张图。玩家侧从 [真实部署按钮](../../unity/Assets/_Project/Runtime/PackSmoke.cs)发出操作，双方只共享被动记录格式。比对先核包摘要和输入顺序，再查首个不同的事实或状态。不把这张图的胜利步数设成跨层常量。

可从[真实文件与目录](../../tests/Core.Tests/Step47InstalledPacksTests.cs)、[格式与引用](../../tests/Core.Tests/Step47MapPacksTests.cs)、[交易和实例](../../tests/Core.Tests/Step47PackBattleTests.cs)和[玩家文件保护](../../unity/Assets/_Project/Tests/EditMode/Step47PackHostTests.cs)分别复核。
