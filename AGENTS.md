# HXLS Next 协作规约

## 边界

- 这是独立仓库。所有开发与构建在仓库内完成，禁止向历史工程写入或引入历史客户端文件、逆向转储、个人存档与日志。只采用原创、明确授权或允许随工程分发的内容。
- `src/Core/` 共享代码以 C# 9 和 .NET Standard 2.1 为上限。同时接受 Unity 和独立构建验证。禁止依赖 UnityEngine、UnityEditor、帧时间、设备输入、文件路径和全局随机数。内容读取由宿主提供文本。
- `Hxls.Simulation` 依赖 `Hxls.Content`。UI、摄像机、引擎物理、动画、音效只在 Unity 侧出现。逻辑结算不依赖表现回调。保留 asmdef 的 `noEngineReferences`。新增依赖同步审查 .csproj 和 asmdef。草稿允许空路径和单格，模拟器只接收已校验的完整 Stage。
- 玩家创作界面使用运行时 API。仅开发者使用的工具放在 Editor 程序集。每项能力先交付可验证的小例子，再决定是否抽象。
- 内容源用稳定的命名空间 ID。格式变更同步更新 schema、校验器、样例、兼容策略与测试。修改目标选择、时钟和结算顺序时解释回放差异，禁止只改期望值消除失败。

## 日常维护

1. 先看 `git status -sb`，保留已有修改。日常运行 `tools/check.ps1`。命令见 [README](README.md)。
2. 共享代码、内容、Unity 资源或程序集变化后运行 `tools/unity.ps1 Test`。场景与打包链改动还需依次运行 Build 和 Smoke。工坊变更还需运行 `tools/unity.ps1 Studio -Headless`，涉及画面时运行 `tools/unity.ps1 Studio` 核对截图。记录未覆盖的交互。
3. 编辑器版本见 `unity/ProjectSettings/ProjectVersion.txt`。升级时单独提交版本、包和自动迁移差异。在同一变更中验证编辑器与独立版本。添加 NuGet 包后运行 `dotnet restore --force-evaluate`，检查各项目 `packages.lock.json`。Unity 依赖检查 manifest 和 packages-lock.json。
4. Unity 资产和本地 UPM 包下的文件与目录要携带匹配的 `.meta`。移动资源保留 GUID。不要提交 Library、用户设置、构建产物、密钥、调试日志或机器绝对路径。大型自制资源先确定许可证和存储方式。
5. 提交前检查 `git diff --cached --stat` 和 `git diff --cached --check`。使用 Conventional Commits。未经要求不推送远端。

## 集成验收

总控按[分级验收与并行核收](docs/specs/acceptance.md)先锁定起点、角色权限、实测提交、风险和玩家路径。优先使用 `python -B tools/acceptance` 生成计划、批量核收、归档自动结果和比对两版原件。日常维护的必测项仍适用，组合链包含的步骤不再单跑。根据玩家影响选轻量、标准或完整实操，风险升高时补验。保留失败轮次和未覆盖项，旧证据只在输入与结果可核实时沿用。

V 并行核对只读证据，K 并行核对文档影响并拟稿。默认由工具和总控完成，需分会话时按当次派工安排。合流、Unity、构建目录、普通窗口和签收由总控串行协调。工具草稿不自动推进任务状态。验收工具变更后运行 `python -B -m unittest discover -s tools/acceptance` 并复核可取得的历史样本。

## 项目知识与交接

1. **接手**。先确认本树的分支、HEAD、修改和任务范围。从[知识入口](docs/README.md)按问题选读相关规格、反例、源码和测试。续接本机任务时，总控另查 `local/knowledge/README.md` 和本轮交接。分会话使用自己树内的任务卡和核准基线。新克隆没有本地记录也能按仓库文档开发，无法核实的历史验收要标明。
2. **判断**。用户指令和本次核准边界决定可做什么。查现行行为时核对当前分支的实现、测试和适用版本。候选与已合入行为分开写。发现文档、测试和运行结果冲突时，保留最小复现，列出首个分歧与影响范围，交总控协调。禁止用旧报告替新版本背书。
3. **分工**。总控负责知识体系的持续维护。派工只引用角色基线能读取的材料，尚未合入的必要约定随卡提供。分会话按卡限定的范围修改，在交付报告补充有变化的约定、可复用结论、失败复现、证据和未测项。已有内容直接给链接。总控在核收和集成时合并重复结论、修正失效内容，更新受影响的入口与交接。独立任务由执行者按相同原则维护。
4. **归档**。[架构](docs/architecture.md)记录已实施的边界和原因，[创作指南](docs/creator-guide.md)只描述可用的创作方式，[路线图](docs/roadmap.md)统一维护计划状态。跨模块验收约定写入 `docs/specs/`，复杂计划的设计与验收写入 `docs/plans/`，跨步骤的判断方法写成[知识卡](docs/knowledge/cards.md)，可复现的故障写入[踩坑记录](docs/pitfalls/README.md)。一项结论只在一处维护，其余地方链接。没有新增知识时无需凑卡片。
5. **收尾**。按[验证约定](docs/specs/verification.md)记录实际测试版本、结果与缺口。原始日志、截图、工作树清单、机器路径、个人信息和参考资料留在本地，受跟踪文档只能依赖仓库内可读内容或公开来源。改动文档后从根目录运行 `pwsh -NoProfile -File tools/check-docs.ps1`，并人工核对变更涉及的事实。检查通过只说明文档结构有效。
