# 分级验收与并行核收

[知识入口](../README.md) · [证据的适用范围](verification.md) · [命令入口](../../tools/acceptance/__main__.py) · [自测](../../tools/acceptance/test_acceptance.py)

总控先锁定本轮起点、候选、允许范围和玩家要完成的动作。按影响确定自动验证和普通窗口范围，记录已有证据能回答哪些问题。合流后集中跑一次组合验证。保留失败现场，修复后只沿用输入和结果都能核实的部分。

<a id="tiers"></a>
## 验收怎么分级

[影响判断](../../tools/acceptance/workflow.py)查起点到目标的逐提交历史，包含已撤回的改动和重命名两端。自动链按下表累积，上一级已包含的步骤不用单独再跑。

| 自动链 | 新增步骤 | 常见触发条件 |
| --- | --- | --- |
| Inspect | 核对当前树、分支、SHA、main、差异、UPM 路径、程序集约束和资源 GUID。相关改动另跑文档检查与工具自测 | 只改文档或本工具 |
| Core | [核心检查](../../tools/check.ps1)，归档 TRX、CLI 输入与终局、弦月岬逐步轨迹和[单位包轨迹](verification.md#pack-replay) | 独立 .NET 工程、CLI、核心测试 |
| Unity | [EditMode Test](../../tools/unity.ps1)，核对每项结果 | 共享库、schema、Unity 测试 |
| Player | Build → Smoke，记录玩家程序、该版本全部自研运行时程序集与两份资源的摘要 | 模拟行为、编辑器构建入口、项目设置、打包链 |
| Studio | Preview → Studio 无图形 → 中文 1440 × 900 → 英文 960 × 600。完整档再串行跑中文窄屏、英文宽屏 Actions | 界面、场景、工坊、玩家、内容和样例。未知路径先按这一档复核 |

| 普通窗口 | 何时用 | 最小记录 |
| --- | --- | --- |
| 轻量 `light` | 内部重构、测试、工具和说明。共享输入仍执行相应自动链 | 无玩家变化时写明免实操理由。有可见行为就升档 |
| 标准 `standard` | 单条可见玩法、输入或布局变化 | 用本轮构建无参数启动，从真实入口走通一条主流程，覆盖返回和一个关键反例。通常选 8–15 张图。自动化已覆盖的独立分支引用原件 |
| 完整 `full` | 工坊和玩家运行时同时变化，或总控判定整关、跨模块、重要输入与发行风险较高 | 贯通创作、保存重开、试玩、异常恢复和返回等受影响路径。检查语言、尺寸和输入来源，保留关键前后状态和全部失败证据 |

**分级依据是风险。** 脚本按路径给出下限，任务约定和实际行为可以升档。显式 `--tier standard` 或 `--tier full` 用于补足路径看不出的风险，过低的请求会被抬高。`--release` 触发完整档，发行仍需另行授权、清点包内容并从隔离解压目录复验。说明随包分发时单独核对 [play.txt](../play.txt)。工具不会自动打包、合并、发布、推送或启动普通窗口。

记录入口、动作、可见结果、退出和反例。分别标记桌面点击、合成键、Unity 虚拟设备与用户回报。实体按键只在本轮实际确认后记通过。输入路径变化、自动与手工结果冲突时补查，未确认项写明缺口。选图数量只是浏览建议，不能抵扣必测路径或代替画面判断。

<a id="roles"></a>
## 谁在什么时候做什么

| 时机 | G 总控 | V 核对证据 | K 核对文档 |
| --- | --- | --- | --- |
| 范围冻结 | 明确角色允许路径、核准父提交、风险和实操路径 | 核实参照报告、失败轮次和需要保留的结果 | 按影响清单查旧约定、指南、样例和知识卡，列变化草稿 |
| 每份交付到达 | 读改动和定向验证，处理交集与版本漂移 | 先查已到候选的直接父、登记树、原件和用例身份。到齐后查路径、GUID 交集 | 用候选注明预期改动，等合入后再写入正式文档 |
| 组合验证及窗口操作 | 唯一合流写入者。独占 Unity、构建目录和桌面，按实操档记录 | 并行核实旧材料。等本轮原件封存后比较结果、首差和沿用范围 | 并行整理受影响章节、未测项与交接草稿 |
| 收尾 | 审阅偏差、合入文档、核对交付版本，决定是否签收和停止点 | 交回证据与缺口，停止 | 交回可直接纳入的短段落和依据，停止 |

默认由工具并行做只读工作。`workers` 按候选并行，`review` 可并行核对两版原件、截图、候选及文档影响，最终由单个写入者出稿。默认 4 个工作线程，`--jobs 1` 可做串行复查。任务卡供确有需要时分派，工具不启动分会话。V、K 只读冻结的输入，用 `--stdout` 把结论交回总控。Unity 角色沿用同一把 `Local\HXLS-Next-Acceptance-Unity` 互斥锁。验证中不要另开会覆盖同一工作树输出的检查。

<a id="cards"></a>
## 普通轮怎样缩短准备

单人任务可直接交代范围和反例。需要并行且各树已从同一基线建好时，总控只维护一份本地清单。写明谁拥有哪条路径，引用已有的规格和测试入口。跨角色共享的规则写一次。能由公开操作直接验证时，省去另造探针、重复标准和专用分工页。

~~~json
{
  "base": "<40 位父提交>",
  "goal": "暂停后不得越过首次拦截。",
  "workers": [{
    "id": "C1", "branch": "codex/example-clock", "allow": ["tests/Core.Tests/ExampleTests.cs"],
    "task": "验证首次真实占用与暂停的关系。",
    "verify": "定向运行 ExampleTests，检查占用前、发生当步和继续请求后的状态。记录时间。"
  }]
}
~~~

`python -B tools/acceptance workers local/round/workers.json --cards` 检查登记、起点、干净状态、可选核准文件和范围重叠，向终端打印可复制的 Markdown。追加 `--stdout` 得到 JSON。命令不会写入工作树、开会话或派发。已有本地修改时保留现场，先核实能否隔离。候选返回后在同一清单补[交付字段](#manifest)，去掉 `--cards` 再核收。不同直接父按批次分开。

对新功能，核心层用受控反例验证前后边界。界面层核实选中的实例和实际发生的事，等待事件要有上限并确认确实到达。普通窗口补发现性、可读性、真实返回等风险。只记录本版的击退数、首次接敌时间等不要再抄成多处固定预期。已有精确回放和整关验收约定仍生效，改动时追溯首差。

<a id="commands"></a>
## 常用流程

从仓库根执行，使用 Python 3.10 以上标准库和 Git。当前工程的自动执行链在 Windows 上使用 PowerShell 7、项目已有的 .NET 与 Unity 环境。日常单项检查仍可按 [README](../../README.md#本地验证) 执行。下面的变量要用本轮已核准的值。`$base` 是本轮起点，`$head` 是实测提交，两者均用 40 位完整 SHA。`$branch` 为预期本地分支名。

~~~powershell
python -B tools/acceptance --help
python -B tools/acceptance plan --base $base --head $head
python -B tools/acceptance workers local/round/workers.json
python -B tools/acceptance run --base $base --head $head --branch $branch
~~~

`plan` 生成影响清单及 V、K 卡。`run` 默认预检，要求当前登记树干净且分支、提交符合预期。确认执行范围后使用相同参数加 `--execute`，如需升档则两次都指定相同档位。执行只调用当前树的工程命令，使用标准构建和日志目录。先归档仍需保留的未封存现场。遇忙、工作树变化或失败就停止，保留现场，不回滚用户修改。

~~~powershell
$capture = python -B tools/acceptance run --base $base --head $head --branch $branch --execute | ConvertFrom-Json
if ($capture.state -ne 'OK') { throw "保留失败报告 $($capture.report) 和摘要 $($capture.sha256)" }
$report = $capture.report
python -B tools/acceptance review $report --before $previous --check-build
python -B tools/acceptance review $report --before $previous --workers local/round/workers.json --window local/round/mouse --final $final
~~~

`run` 在 `local/acceptance/executions/` 下逐次归档，进度写入标准错误流，标准输出是含仓库相对路径和摘要的 JSON。命令行路径从仓库根传入，如 `$report = 'local/acceptance/executions/某轮/report.json'`。`$previous` 和 `$report` 都可用原始报告或下文的清单。`--check-build` 在普通窗口前核对本机文件与实测版本的构建摘要。依据[运行时清单](../../tools/acceptance/runtime.json)和实测提交中的 asmdef 确定文件集。4.9 的七个 DLL 加上程序与两份资源共十项。4.8 及以前的六项指纹只覆盖当时构建，不能替代新程序集的验证。缺失或多出的自研 DLL 均须查明。`--final` 只接受实测后逐提交仅有文档变化的后代。缺少比较对象、窗口或定稿时省略相应参数，报告会写明范围。

新报告用 `StepSeconds` 记录每段实际秒数，失败段也记时，只有成功段进入 `Steps`。复用 Core 时单列 `ReusedCore` 的核验与归档时间。分段耗时不作通过标准，旧报告无数据时不补猜。[核心检查](../../tools/check.ps1)在 Release 构建后只解析一次 Sim 输出路径，再用独立进程逐一校验地图和回放。CLI 参数、退出码和结果断言照旧。

除短卡模式外，`plan`、`workers`、`review` 每次在 `local/acceptance/results/` 下新建一份 `index.html`、`handoff.md`、`result.json`。指定 `--stdout` 只输出 JSON。退出码 0 表示所请求的机器核对完成，1 表示证据错误或执行失败，2 表示需要复核或命令参数错误。以输出中的 `OK`、`FAIL`、`REVIEW` 和错误说明为准。草稿不自动签收或更改工作流状态。发现未暂存的移动端渲染资产迁移时单列复核，保留差异。参见[常见误判](../pitfalls/README.md#verification)。

<a id="manifest"></a>
## 只在本地维护输入

清单内的原件路径从相应工作树的 `local/` 起算。带 `path` 和 `sha256` 的对象会核对固定摘要。不要把本机清单、照片、报告或个人信息加入版本控制。以下为字段示例，使用前替换占位值。

**候选核收。** 一份清单核对同一直接父提交的角色。首份核心交付可单独核对，不需要尚未生成的 `approval`。核准后填入核准文件，集成树和各角色树的文件都必须指向同一 SHA。角色在自己树内提供报告、原始结果及摘要。报告写明父和候选的完整 SHA 及结果目录。允许范围来自任务卡，目录规则以 `/` 结尾，其余为精确文件名。

~~~json
{
  "base": "<核准的直接父提交>",
  "approval": "round/C1-approved.txt",
  "workers": [{
    "id": "D1", "branch": "codex/example-player", "head": "<交付提交>",
    "allow": ["unity/Assets/_Project/Runtime/Example.cs", "unity/Assets/_Project/Runtime/Example.cs.meta"],
    "report": "round/D1-report.md", "test": "round/runs/D1-final/EditMode.xml",
    "sha256": "<原始测试结果的摘要>", "count": 2, "suite": "Hxls.Tests.ExampleTests.",
    "attempts": ["round/runs/D1-first/EditMode.xml"]
  }]
}
~~~

`suite` 为大小写敏感的测试全名前缀。`test` 也接受 TRX。`attempts` 可列先前尝试，单列失败或无结果，禁止与最终用例重复计数。合入后可在该角色加 `merge` 字段核实第二父。`review --workers` 还要求候选属于本轮实测历史。角色树已前进或已移除时引用当时的冻结记录，不能把现在的树当成旧候选。

**自动结果和普通窗口。** 一般直接给 `review` 传原始报告。多次尝试可用 `--attempt` 按时间顺序追加早期失败报告，`--note` 记录输入来源与未测项。`--window` 可指向普通窗口图片目录，自动对文件名排序、计算摘要并选图。`--limit` 默认 12。需要精确题注时在该目录放 `index.json`，使用 `product` 和 `frames`。每帧填 `id`、相对索引的 `src`、`caption`、`source`、`sha256`，可标 `key` 或 `failure` 为真。自动图使用 `Studio`、`Actions`、`Preview` 或 `automated` 标注。无索引目录不能证明拍摄提交与设备。

需要绑定独立的原件时使用可选清单。`actions` 适用于旧轮次另存的附加视图，`markers` 为逐行参照。`picks` 指定选看的帧 ID，失败图和标记的关键图总会保留。

~~~json
{
  "report": "round/verified/report.json", "sha256": "<报告摘要>",
  "attempts": [{"path": "round/first/report.json", "sha256": "<首次失败报告摘要>"}],
  "window": "round/mouse/index.json", "picks": ["entry", "retry"],
  "notes": ["桌面点击完成返回，未确认实体按键。"],
  "markers": {"HXLS_LESSON": "round/expected.trace"}
}
~~~

[原件解析](../../tools/acceptance/evidence.py)支持旧版普通报告、Unity 补验及本工具捕获。旧报告可另给 `trx` 或含 `discovered` 数组的枚举文件 `discovered`。缺全套 TRX 时降低结论强度。两版有名单时按出现次数比较，保留参数。若确有参数更名，清单 `renames` 数组中逐对注明 `before`、`after` 和 `reason`，必须命中原始移除项和新增项。报告同时展示调整前后的差异。CLI 按地图和阵容比对波次与终局。回放逐字节比对，差异定位到首行。单位包样例还要在同一版本内比对 Sim 和玩家的轨迹。教学轨迹区分旧演练、作者自配和工坊编辑，逐环境核对。截图检查文件、尺寸与索引，控件是否可读或可点仍需人工观察。

<a id="retry"></a>
## 失败后如何补验

保留首次报告和当时输出的 SHA-256。修复提交后更新 `$head`，用原基线和相同或更高风险档预检。通过后才加 `--execute`。

~~~powershell
python -B tools/acceptance run --base $base --head $head --branch $branch --reuse $failedReport --sha256 $recordedHash
~~~

- 当前工具生成的失败报告必须记录独立完成的 Core 和后续 Unity 阶段失败，分支、基线、main、验证器和收尾状态都可核实。校验首轮报告、Core 日志、TRX、轨迹、数量和逐提交路径。原件缺失或有疑问就重新执行受影响的自动链。
- 同一 HEAD 重试或只涉及项目 Unity 目录、Unity 驱动与文档的修复才可能沿用 Core。回放记录器、共享代码、依赖、程序集定义、用例、样例和验收器变动不能沿用。补验从 Test 起重跑所需 Unity 链。多次失败始终引用实际跑过 Core 的首轮，并将其他失败放入 `--attempt`。
- 旧报告只用于历史核对，不作为新补验凭证。旧目录没有 Core 副本时追溯声明的来源和摘要，不能原地补写。

工具变动后执行 `python -B -m unittest discover -s tools/acceptance`，用可取得的历史原件对照串行与并行结果，再跑[文档检查](verification.md#docs)。隔离测试只模拟外部命令，不能记录成真实 Unity 或实体操作通过。
