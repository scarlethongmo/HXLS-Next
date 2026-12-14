# 制作第一条路线

当前版本用 JSON 进行创作，玩家可视化工具在路线图中。先保持基准关卡 `base:tideway` 不变，在仓库根目录用副本做实验。

```powershell
New-Item -ItemType Directory -Force local | Out-Null
Copy-Item content/base/stages/tideway.json local/experiment.json
dotnet run --project tools/Sim -- local/experiment.json --validate
dotnet run --project tools/Sim -- local/experiment.json 21 24
```

退出码 0 表示校验成功或胜利，1 表示战斗失败，2 表示输入有误。模拟时不填格子编号即可观察无信标的失败路径。模拟器仅读取指定文件，当前 Unity 场景固定引用内置示例。

## 地图

左上角编号 0，向右增加，下一行从 `width` 开始。9 × 6 示例中，`S` 是入口，`E` 是核心，`+` 是建议部署点，`o` 串成路径。

```text
 .  .  .  .  .  .  .  .  .
 S  o  o  .  .  o  o  o  .
 .  .  o  +  .  o  +  o  .
 .  .  o  o  o  o  .  o  E
 .  .  .  .  .  .  .  .  .
 .  .  .  .  .  .  .  .  .
```

格子编号为 `row * width + column`，行列从 0 开始。格子 21 与 24 位于两处弯道内侧。置于同一编号两次会撤回该信标。

## v1 字段

| 字段 | 规则 |
| --- | --- |
| formatVersion | 整数 1 |
| id | 形如 `garden:morning`，两段以小写字母开头，允许小写字母、数字、点、下划线和短横线，总长不超过 96 |
| title | 1–48 个字符，不能全为空白。当前内置界面字体使用英文示例 |
| width / height | 各为 2–32 |
| route | 顺序格子编号，首格入口、末格核心。至少 2 格，每步共边，不能重复、越界或跨行跳跃。留至少 2 个部署格 |
| waveSize | 1–100 个移动目标 |
| spawnInterval | 每次生成间隔 1–300 帧 |
| travelTicks | 每段移动 1–120 帧 |
| health | 核心生命 1–100 |

参考 [JSON Schema](../schemas/stage.v1.schema.json)。版本 1 只接受上述字段，重复键和未知字段会失败。请使用标准 JSON。建议先改 `id` 和 `title`，再把 `spawnInterval` 从 40 改为 15，比较回放结果。然后试着交换部署位置，观察射程与路径覆盖的关系。

## 对照结果

在示例副本中保持路径和其他数值不变，用下面三组结果检查改动。间隔缩短后，目标来得更密，信标仍有 17 帧的冷却时间。

| 生成间隔 | 部署格 | 结果 | 结束帧 | 击退数 | 剩余生命 |
| --- | --- | --- | --- | --- | --- |
| 40 | 空 | 失败 | 304 | 0 | 0 |
| 40 | 21、24 | 胜利 | 393 | 8 | 3 |
| 15 | 21、24 | 失败 | 314 | 4 | 0 |
