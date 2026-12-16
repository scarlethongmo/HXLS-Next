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

## 文档职责

[架构](docs/architecture.md) 记录已实施的边界和原因，[路线图](docs/roadmap.md) 记录未完成事项和验收标准，[创作指南](docs/creator-guide.md) 只描述可用的创作方式。
