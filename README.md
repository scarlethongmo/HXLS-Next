# HXLS Next

一个面向玩家创作的 3D 策略塔防原型。使用 Unity 6.3 LTS 的独立工程，离线运行。首个原创示例 **Tideway** 包含一条路径、一波移动目标、两座可部署信标和一个需要守住的核心。

## 五分钟试玩

1. 安装 Unity **6000.3.30f1**（含 Windows Build Support / Mono）和 .NET 8 SDK。首次恢复依赖需要访问 Unity 包仓库及 NuGet。
2. 在 Unity Hub 添加本仓库的 **`unity/` 子目录**。保留它与 `src/`、`content/` 的相对位置。
3. 打开 `Assets/_Project/Scenes/Tideway.unity`，点击 Play。棋盘在运行时生成。
4. 点击空地放置信标，再点同格撤回。点击 **Start wave** 开始，**Pause** 暂停，**R** 重置。信标覆盖周围八格。橙色目标抵达青色核心会扣除生命。

试试把两座信标放在从上数第三排、从左数第四格和第七格。对应索引 21 和 24，能无损过关。Windows 构建后运行 `builds/Windows/HxlsNext.exe`，保留同目录的依赖文件。普通试玩不需要 Python、服务端、原版客户端或 Unity 编辑器。

## 本地验证

在仓库根目录执行，命令行 Unity 任务运行时先关闭此工程的编辑器窗口。可用 `-Editor` 或环境变量 `UNITY_EDITOR` 指定 Unity.exe。

```powershell
# 不启动 Unity，恢复锁定依赖、构建、运行单测、检查内容、执行标准回放
powershell -NoProfile -ExecutionPolicy Bypass -File tools/check.ps1

# 以下任务分别执行，日志在 local/
powershell -NoProfile -ExecutionPolicy Bypass -File tools/unity.ps1 Validate
powershell -NoProfile -ExecutionPolicy Bypass -File tools/unity.ps1 Test
powershell -NoProfile -ExecutionPolicy Bypass -File tools/unity.ps1 Build
powershell -NoProfile -ExecutionPolicy Bypass -File tools/unity.ps1 Smoke
# 可选，在有图形设备的 Windows 会话中输出 local/tideway.png
powershell -NoProfile -ExecutionPolicy Bypass -File tools/unity.ps1 Preview
```

也可在 Unity 菜单 **HXLS** 中检查工程、构建 Windows x64。完整回归会验证标准回放在独立 .NET、Unity 编辑器和 Windows Player 的结果。不要把 `local/` 或 `builds/` 加入版本控制。

## 目录与指南

| 路径 | 用途 |
| --- | --- |
| [src/Core](src/Core) | 本地 UPM 包。内容定义、校验与战斗模拟，不引用 UnityEngine |
| [dotnet](dotnet) | 独立构建共享源码的项目文件，入口为 `HxlsNext.sln` |
| [unity/Assets/_Project](unity/Assets/_Project) | 可执行场景、输入、表现、UI Toolkit、编辑器构建工具及 EditMode 测试 |
| [content/base](content/base) | 内置示例关卡，作为第二个本地 UPM 包引用 |
| [tools/Sim](tools/Sim) | 命令行关卡校验器和模拟器 |
| [tests/Core.Tests](tests/Core.Tests) | NUnit 逻辑与数据回归 |

- [架构与约束](docs/architecture.md)
- [关卡格式与创作练习](docs/creator-guide.md)
- [开发里程碑与验收](docs/roadmap.md)
- [协作、依赖升级与提交检查](AGENTS.md)

本工程只包含自主示例和 Unity 模板设置。当前还没有玩家地编、动态内容包加载、存档或脚本系统。
