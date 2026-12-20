using System;
using System.Collections.Generic;
using System.Linq;
using Hxls.Content;
using UnityEngine.UIElements;
using static Hxls.Player.PlayerText;

namespace Hxls.Player
{
    internal static class ProblemText
    {
        public static string Advice(DraftProblemCode code) => code switch
        {
            DraftProblemCode.TutorialEntry => T("选择本图的重点入口。", "Choose a focus entry on this map."),
            DraftProblemCode.TutorialCore => T("选择本图的核心。", "Select the map’s core."),
            DraftProblemCode.TutorialPlatform => T("指定真实高台。需要时在「部署点」采用推荐或新建。", "Pick a platform. Use layout or add one in Sites first."),
            DraftProblemCode.TutorialGround => T("指定真实地面位。需要时在「部署点」采用推荐或新建。", "Pick a ground site. Use layout or add one in Sites first."),
            DraftProblemCode.TutorialEntryUnused => T("首波未走此入口。换入口或在「编排」调整首波。", "No first-wave group uses this entry. Change it or edit wave 1 in Plan."),
            DraftProblemCode.TutorialGroundUnused => T("没有地面编队经过此位。换地面位或修改编排。", "No ground group passes here. Change the site or edit groups in Plan."),
            DraftProblemCode.TutorialBeaconUnavailable => T("在守方名册中勾选信标塔。", "Enable Beacon in the roster."),
            DraftProblemCode.TutorialGuardUnavailable => T("在守方名册中勾选决斗员。", "Enable Duelist in the roster."),
            DraftProblemCode.TutorialBalance => T($"教学初始余额至少为 {TutorialPlan.MinimumOpeningBalance}。", $"Tutorials need at least {TutorialPlan.MinimumOpeningBalance} starting funds."),
            DraftProblemCode.GridTooShort => T("路线太短。用绘制工具连接至少两个相邻方格。", "Path too short. Draw across at least two adjacent tiles."),
            DraftProblemCode.MissingEntrance => T("缺少入口。选择入口后点击空地或起点。", "Missing entry. Use Entry on open space or a starting point."),
            DraftProblemCode.MissingCore => T("缺少核心。选择核心后点击空地或终点。", "Missing core. Use Core on open space or a dead end."),
            DraftProblemCode.DeadEnd => T("断头路。从红圈继续画路，通往核心。", "Dead end. Link the circled point towards the core."),
            DraftProblemCode.Unreachable => T("没有来路。接入一条道路，或标为入口。", "Unreachable. Link a road into this point or mark it as an entry."),
            DraftProblemCode.Cycle => T("道路成环。删除环上的一段，让道路单向通往核心。", "Loop detected. Delete one link so roads lead to the core."),
            DraftProblemCode.TooManyRoutes => T("自动路线超过 8 条。在编排中点「自行选路」。", "Over 8 paths. Choose Trace first in Plan."),
            DraftProblemCode.NoSite => T("缺少部署点。在部署点页布设地面位或高台。", "No sites. Add a ground site or platform in Sites."),
            DraftProblemCode.UnknownReference => T("找不到引用对象。请核对标识或恢复缺失对象。", "Missing reference. Check the ID or restore the missing object."),
            DraftProblemCode.UnknownDefender => T("未知守方。请核对守方 ID 和大小写。", "Unknown defender. Check the ID and its letter case."),
            DraftProblemCode.UnknownEnemy => T("未知敌种。请检查敌种标识。", "Unknown enemy. Check the enemy ID."),
            DraftProblemCode.EnemyRouteMismatch => T("敌种与路线不符。请核对地面或空中类别。", "Enemy and route differ. Check the ground or air type."),
            DraftProblemCode.InvalidPattern => T("波形无效。请检查预设和散列参数。", "Invalid formation. Check the preset and scatter settings."),
            DraftProblemCode.InvalidGroup => T("编队无效。请核对人数、间隔和延迟。", "Invalid group. Check size, interval and delay."),
            DraftProblemCode.InvalidJson => T("文件语法有误。请检查 JSON 或重新获取完整文件。", "Invalid JSON. Check the syntax or get a complete copy."),
            DraftProblemCode.UnsupportedVersion => T("版本不兼容。请使用支持此版本的工坊。", "Unsupported version. Use a compatible studio."),
            _ => T("地图数据无效。请检查格式和字段，或恢复备份。", "Invalid map. Check the format and fields or restore a backup.")
        };

        public static bool IsTrigger(DraftProblem problem) =>
            problem.FieldPath?.StartsWith("triggers", StringComparison.Ordinal) == true;

        public static string Advice(DraftProblem problem) => IsTrigger(problem)
            ? T("打开战斗触发器，检查事件和站位引用，重新选择目标或移除这一条。",
                "Open Battle triggers, check the event and site, then choose a valid site or remove the rule.")
            : Advice(problem.Code);

        public static string TutorialState(StageDraft draft, bool originalDrill = false)
        {
            if (draft.Tutorial == null && !originalDrill) return T("普通图", "Free play");
            return NeedsTutorialRepair(draft) ? T("教学待修", "Fix tutorial") : T("可选教学", "Tutorial optional");
        }

        public static bool NeedsTutorialRepair(StageDraft draft) => !draft.IsPlayable &&
            (draft.Triggers.Count == 0 || !DraftDiagnostics.Inspect(draft).All(IsTrigger));

        public static bool NeedsTriggerRepair(StageDraft draft) =>
            draft.Triggers.Count != 0 && !draft.IsPlayable && DraftDiagnostics.Inspect(draft).Any(IsTrigger);

        public static string CatalogStatus(StageDraft draft, bool originalDrill)
        {
            if (draft.Triggers.Count == 0) return TutorialState(draft, originalDrill);
            if (NeedsTriggerRepair(draft)) return T("触发器待修", "Fix triggers");
            if (draft.Tutorial == null) return T("含战斗触发器", "Battle triggers");
            return draft.IsPlayable ? T("教学与触发器", "Tutorial + triggers") : TutorialState(draft);
        }

        public static string First(StageDraft draft)
        {
            var problem = DraftDiagnostics.Inspect(draft)[0];
            return (problem.FieldPath == null ? "" : problem.FieldPath + "  ·  ") + Advice(problem);
        }

        // Display identifiers, never arbitrary paths, control sequences or unbounded input.
        internal static string Token(string value)
        {
            if (value.Contains('/') || value.Contains('\\') || value.Any(char.IsControl))
                return T("（已隐藏）", "(hidden)");
            return value.Length <= 80 ? value : value.Substring(0, 79) + "…";
        }

        public static string Location(DraftProblem p, StageDraft draft = null)
        {
            if (p.ExpectedPackVersion > 0)
                return $"{Token(p.ReferenceId)}  v{p.ExpectedPackVersion}    ·    {Token(p.FieldPath)}";
            var parts = new List<string>();
            if (p.WaveIndex >= 0) parts.Add(T($"第 {p.WaveIndex + 1} 波", $"Wave {p.WaveIndex + 1}"));
            if (p.GroupIndex >= 0) parts.Add(T($"第 {p.GroupIndex + 1} 队", $"Group {p.GroupIndex + 1}"));
            if (p.PointId != null)
            {
                var point = (draft?.Sketch?.Points ?? draft?.Network?.Points)?.FirstOrDefault(x => x.Id == p.PointId);
                if (point?.Id != null)
                {
                    var at = point.Value.Position;
                    int x = at.X / MapPosition.Scale;
                    parts.Add((x >= 26 ? "A" : "") + (char)('A' + x % 26) + (at.Y / MapPosition.Scale + 1));
                }
                parts.Add(T("路点 ", "Point ") + Token(p.PointId));
            }
            if (p.SiteId != null) parts.Add(T("部署点 ", "Site ") + Token(p.SiteId));
            if (p.RoadId != null) parts.Add(T("道路 ", "Link ") + Token(p.RoadId));
            if (p.RouteId != null) parts.Add(T("路线 ", "Route ") + Token(p.RouteId));
            if (p.FieldPath != null) parts.Add(Token(p.FieldPath));
            if (p.ReferenceId != null) parts.Add((p.FieldPath == "rules.defenders"
                ? T("缺少 ", "Missing ") : T("失效标识 ", "Invalid ID ")) + Token(p.ReferenceId));
            return string.Join("  ·  ", parts);
        }

        public static string NoteAdvice => T($"说明为单行纯文本，每条 0–{TutorialPlan.MaxNoteLength} 个 Unicode 标量，禁控制符、换行和 U+FFFD。",
            $"Plain text, 0–{TutorialPlan.MaxNoteLength} Unicode scalars per note. No controls, line breaks or U+FFFD.");

        public static string BalanceAdvice => T($"初始余额须为 0–{StageRules.MaxInitialBalance} 的整数。",
            $"Enter a whole number from 0 to {StageRules.MaxInitialBalance} for the starting balance.");

        private static string FileAdvice(DraftProblem problem)
        {
            if (problem.Code == DraftProblemCode.MissingPack)
                return T("缺少内容包。请在「内容包」放回原包，重启后再打开。", "Pack missing. Restore the original in Packs and restart.");
            if (problem.Code == DraftProblemCode.PackVersionMismatch)
                return T("内容包版本不符。请放回指定版本并重启。", "Pack version mismatch. Restore this version and restart.");
            if (problem.Code == DraftProblemCode.PackDigestMismatch)
                return T("同版本内容包的摘要不符。请放回原包并重启。", "Pack digest mismatch. Restore the original and restart.");
            if (problem.FieldPath?.StartsWith("requires", StringComparison.Ordinal) == true)
                return T("请核对 v11 地图的包清单、版本和摘要。", "Check the v11 map’s required packs, versions and digests.");
            if (IsTrigger(problem)) return T("请检查 v10–v11 的触发器列表、唯一标识、站位条件和提示文本。",
                "Check the v10–v11 trigger list, unique IDs, site conditions and hint text.");
            if (problem.Code != DraftProblemCode.InvalidData) return Advice(problem.Code);
            string field = problem.FieldPath;
            if (field == "tutorial" || field?.StartsWith("tutorial.", StringComparison.Ordinal) == true)
                return T("v9–v11 路网支持教学。tutorial 和九个字段各一次，无额外字段。引用用本图 ID，未指定用 null。",
                    "Use a v9–v11 road map. Include tutorial and all nine fields once, no extras. Use local IDs or null for unset anchors.") + " " + NoteAdvice;
            if (field == "rules.initialBalance")
                return T("initialBalance 必须且只能出现一次。", "Include initialBalance exactly once. ") + BalanceAdvice;
            if (field == "rules.defenders" || field?.StartsWith("rules.defenders[", StringComparison.Ordinal) == true)
                return T($"defenders 必须且只能出现一次，至少选择一名，ID 不重复。旧版可选 1–{StageRules.Default.DefenderIds.Count} 名内置守方，v11 也可只选包内守方。",
                    $"Include defenders exactly once. Choose distinct IDs. Select 1–{StageRules.Default.DefenderIds.Count} built-ins on older maps. v11 can also use pack units alone.");
            if (field == "rules" || field?.StartsWith("rules.", StringComparison.Ordinal) == true)
                return T("版本 8–11 的路网需要 rules，且只含 initialBalance 和 defenders，各一次。",
                    "Road maps v8–v11 require rules. Include initialBalance and defenders exactly once and no other fields.");
            return Advice(problem.Code);
        }

        public static string FileMessage(string name, DraftProblem problem)
        {
            string detail = problem == null
                ? T("请检查文件权限、UTF-8 编码和 64 KiB 大小限制。", "Check access, UTF-8 encoding and the 64 KiB limit.")
                : (Location(problem) + "\n" + FileAdvice(problem)).TrimStart();
            return T("无法读取  ", "Unreadable  ") + System.IO.Path.GetFileName(name) + "\n" + detail;
        }
    }

    internal sealed partial class StudioDialogs
    {
        public bool TryOpen(string name, out DraftFile file, out Label error, CatalogCache previews = null)
        {
            error = null;
            DraftProblem problem = null;
            try
            {
                if (previews == null ? library.TryRead(name, out file, out problem)
                    : previews.TryRead(library, name, out file, out problem)) return true;
            }
            catch (Exception e) when (FileError(e)) { file = null; }
            error = new Label(ProblemText.FileMessage(name, problem)) { enableRichText = false, parseEscapeSequences = false };
            error.AddToClassList("file-error");
            return false;
        }

        public void OpenProblem(Label error)
        {
            Show(T("打开失败", "Could not open"));
            Message(T("原文件和当前地图已保留。", "The file and your current map are unchanged."));
            var list = List();
            list.Add(error);
            ActionButton("cancel", T("返回", "Back"));
        }

        private ScrollView List()
        {
            var list = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            list.AddToClassList("library");
            Body(list);
            return list;
        }

        private void Choice(ScrollView list, string id, string title, string detail, Action select)
        {
            var row = new Button(() => { Close(); select(); }) { name = id };
            row.AddToClassList("jump");
            var text = new VisualElement { pickingMode = PickingMode.Ignore };
            text.AddToClassList("spacer");
            void Add(string value, string style)
            {
                if (value.Length == 0) return;
                var label = new Label(value) { enableRichText = false, pickingMode = PickingMode.Ignore };
                label.AddToClassList(style);
                text.Add(label);
            }
            Add(title, "jump-title");
            Add(detail, "body");
            row.Add(text);
            row.Add(new Label("›") { pickingMode = PickingMode.Ignore });
            list.Add(row);
        }

        public void Inspect(StageDraft draft, Action<DraftProblem> locate)
        {
            var problems = DraftDiagnostics.Inspect(draft);
            Show(T("地图检查", "Map check"), true);
            Message(problems.Count == 0 ? T("可以试玩。当前地图没有阻塞问题。", "Ready to playtest. No blocking issues.")
                : T($"有 {problems.Count} 项问题，暂时无法试玩，仍可保存。点击问题定位。",
                    $"Playtest blocked. You can still save. Select an issue to locate it ({problems.Count})."));
            if (problems.Count > 0)
            {
                var list = List();
                foreach (var problem in problems)
                {
                    string location = ProblemText.Location(problem, draft);
                    string advice = problem.Code == DraftProblemCode.GridTooShort
                        ? draft.Route.Count == 0 ? T("尚无路线。点击方格放置入口，再拖到相邻格。", "Empty path. Place an entry and drag to the next tile.")
                            : T("只有入口。选择相邻格作为核心。", "Entry only. Draw to an adjacent tile for the core.")
                        : ProblemText.Advice(problem);
                    Choice(list, "issue-" + list.childCount, location, advice, () => locate(problem));
                }
            }
            ActionButton("cancel", T("返回", "Back"));
        }

        public void Uses(StageDraft draft, RoadRoute route, Action<RouteUse> select)
        {
            var uses = DraftDiagnostics.RouteUses(draft, route.Id);
            Show(T("引用编队", "Groups on route"));
            Message(StudioArt.RouteLabel(route) + "\n" + (uses.Count == 0
                ? T("尚无编队使用，可继续预览。", "No groups assigned. Preview is still available.")
                : T("选择编队，跳转到对应波次。", "Select a group to open its wave.")));
            if (uses.Count != 0)
            {
                var list = List();
                foreach (var use in uses)
                {
                    int w = use.WaveIndex, g = use.GroupIndex;
                    var group = draft.Plan.Waves[w].Groups[g];
                    Choice(list, $"use-{w}-{g}", T($"第 {w + 1} 波   ·   第 {g + 1} 队", $"Wave {w + 1}   ·   Group {g + 1}"),
                        $"{EnemyPicker.Name(group.Enemy)}  ×  {group.Count}", () => select(use));
                }
            }
            ActionButton("cancel", T("返回", "Back"));
        }
    }
}
