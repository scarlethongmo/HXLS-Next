using System;
using Hxls.Simulation;
using UnityEngine;
using UnityEngine.UIElements;
using static Hxls.Player.PlayerText;

namespace Hxls.Player
{
    // Both kinds of guidance use the same strip. Cache the rendered identity
    // to invalidate presses across a transition.
    // The battle owns progress, target identities and the clock.
    internal sealed class TutorialPanel
    {
        private readonly VisualElement strip;
        private readonly Label task, entry, core, site;
        private Vector2Int projectedSize;
        private readonly BattleButtons buttons;
        private readonly Action<PlayerActionResult> processed;
        public TutorialStep? Rendered { get; private set; }
        private TriggerNotice renderedNotice;
        private int renderedCount;

        public bool Changed(Battle battle) => Rendered != battle.Tutorial?.Step ||
            renderedNotice != battle.PendingTrigger || renderedCount != battle.PendingTriggerCount;

        public TutorialPanel(VisualElement hud, BattleButtons buttons, Action<PlayerActionResult> processed)
        {
            this.buttons = buttons;
            this.processed = processed;
            strip = hud.Q("lesson");
            task = strip.Q<Label>("lesson-task");
            entry = hud.Q<Label>("lesson-entry");
            core = hud.Q<Label>("lesson-core");
            site = hud.Q<Label>("lesson-site");
            task.enableRichText = false;
            task.parseEscapeSequences = false;
            foreach (var marker in new[] { entry, core, site })
                marker.generateVisualContent += context => DrawPointer(marker, context.painter2D);
        }

        public static int Target(Battle battle)
        {
            var guide = battle.Tutorial;
            string id = guide?.Step switch
            {
                TutorialStep.PlaceBeacon => guide.PlatformSiteId,
                TutorialStep.PlaceGuard or TutorialStep.WaitForBlock or TutorialStep.ExplainBlock
                    or TutorialStep.InspectGuard or TutorialStep.Summary => guide.GroundSiteId,
                _ => battle.PendingTrigger?.Rule.Highlight == true ? battle.PendingTrigger.Rule.SiteId : null
            };
            if (id == null) return -1;
            var sites = battle.Map.Network.Sites;
            for (int i = 0; i < sites.Count; i++)
                if (sites[i].Id == id) return i;
            return -1;
        }

        public void Refresh(Battle battle, bool rebind)
        {
            var guide = battle.Tutorial;
            var notice = battle.PendingTrigger;
            if (rebind || Changed(battle))
            {
                buttons.CancelGestures();
                Rendered = guide?.Step;
                renderedNotice = notice;
                renderedCount = battle.PendingTriggerCount;
                projectedSize = Vector2Int.zero;
                entry.style.display = core.style.display = site.style.display = DisplayStyle.None;
                var source = battle.Actions;
                var expected = Rendered;
                var confirm = buttons.Replace(strip, "lesson-confirm", () =>
                {
                    if (notice != null) processed(source.ConfirmTrigger(notice));
                    else if (expected.HasValue) processed(source.AdvanceTutorial(expected.Value));
                });
                confirm.text = notice != null
                    ? (renderedCount > 1 ? T($"下一条 · 余 {renderedCount - 1}", $"Next · {renderedCount - 1} left")
                        : T("确认提示", "Got it"))
                    : expected switch
                {
                    TutorialStep.Briefing => T("确认目标", "Got it"),
                    TutorialStep.ExplainBlock => T("继续观察", "Watch battle"),
                    TutorialStep.Summary => T("完成教学", "Finish tutorial"),
                    _ => ""
                };
                confirm.SetEnabled(confirm.text.Length > 0);
                confirm.style.display = confirm.enabledSelf ? DisplayStyle.Flex : DisplayStyle.None;
            }

            bool active = guide != null && !guide.ResultReleased;
            strip.style.display = active || notice != null ? DisplayStyle.Flex : DisplayStyle.None;
            string message = active ? Instruction(battle, guide) : "";
            if (notice != null)
            {
                string state = battle.TriggerPaused ? T("关卡暂停", "Stage paused") : T("关卡提示", "Stage hint");
                if (battle.PlayerPaused) state += T(" · 手动暂停", " · Manually paused");
                message = T($"{state}  ·  第 {notice.Fact.Tick} 步", $"{state}  ·  Tick {notice.Fact.Tick}")
                    + "\n" + notice.Rule.Text;
            }
            var plan = guide?.Plan;
            if (plan != null)
            {
                string note = guide.Step switch
                {
                    TutorialStep.Briefing => plan.Briefing,
                    TutorialStep.PlaceBeacon => plan.Beacon,
                    TutorialStep.PlaceGuard => plan.Guard,
                    TutorialStep.ExplainBlock => plan.Block,
                    TutorialStep.Summary => plan.Summary,
                    _ => ""
                };
                if (note.Length > 0) message += "\n" + note;
            }
            task.text = message;
            core.text = T("防守核心", "Core");
            entry.text = plan == null ? T("敌人入口", "Entry") : T("重点入口", "Key entry");
            int number = Target(battle) + 1;
            site.text = number > 0 ? T($"站位 {number}", $"Site {number}") : "";
            if (number > 0 && plan == null) site.text += "  >";
        }

        private static string Instruction(Battle battle, TutorialStatus guide)
        {
            int number = Target(battle) + 1;
            switch (guide.Step)
            {
                case TutorialStep.Briefing when guide.Plan != null:
                    return T("留意标出的重点入口，守住绿色核心。确认目标后查看敌情。",
                        "Watch the key entry. Defend the green core. Confirm to check intel.");
                case TutorialStep.Briefing:
                    return T("敌人从红色入口出发。守住绿色核心，别让敌人通过。",
                        "Enemies enter at the red marker. Defend the green core.");
                case TutorialStep.Intel:
                    return T("点击上方「查看敌情」，看看本波敌人的数量和路线。",
                        "Open Enemy intel above to check the wave size and route.");
                case TutorialStep.Start:
                    return T("看完敌情后关闭详情，再点击「开始波次」。",
                        "Close intel, then click Start wave.");
                case TutorialStep.PlaceBeacon:
                    return T($"选中高台 {number}，再点击信标塔卡片，覆盖来路。",
                        $"Select platform {number}, then click Beacon to cover the approach.");
                case TutorialStep.WaitForFunds:
                    return T("等待收入到账。攒够部署决斗员的费用时，教学会自动暂停。",
                        "Wait for income. The tutorial will pause when you can afford a Duelist.");
                case TutorialStep.PlaceGuard:
                    return T($"选中地面 {number}，再点击决斗员卡片，拦住敌人。",
                        $"Select ground site {number}, then click Duelist to block the road.");
                case TutorialStep.WaitForBlock:
                    return T($"观察 {number} 号位，等待决斗员拦住第一个敌人。",
                        $"Watch site {number} for the Duelist's first block.");
                case TutorialStep.ExplainBlock:
                    var guard = guide.Guard;
                    string count = $"{guard.Occupied}/{guard.Capacity}";
                    return T($"决斗员正在拦截 {count}。拦截满员时，后面的敌人可以通过。",
                        $"Blocking {count}. Other enemies can pass while the Duelist is busy.");
                case TutorialStep.Observe:
                    return T("观察战斗直到结束，留意核心生命和击退数。",
                        "Watch the core and KO count until the battle ends.");
                case TutorialStep.InspectGuard:
                    return T($"战斗已结束。请重新点击 {number} 号位的决斗员，查看战后状态。",
                        $"Battle over. Click the Duelist at site {number} again to inspect.");
                case TutorialStep.Summary:
                    return T("右侧显示决斗员的战后状态。查看后确认完成教学。",
                        "Review the Duelist's final stats on the right, then finish.");
                default:
                    return guide.Failure switch
                    {
                        TutorialFailure.CannotDeploy => T("无法完成指定部署。", "Required deployment unavailable."),
                        TutorialFailure.TargetLost => T("决斗员已阵亡。", "The Duelist was lost."),
                        TutorialFailure.EarlyVictory => T("提前获胜，未完成拦截讲解。", "Victory before the blocking lesson."),
                        _ => T("核心失守。", "Core lost.")
                    } + T(" 请重试或返回工坊。", " Retry or return to Studio.");
            }
        }

        public static string Status(Battle battle)
        {
            var guide = battle.Tutorial;
            if (guide.ResultReleased) return TidewayPlayer.RoadPrompt(battle);
            string label = guide.Step == TutorialStep.Recovery ? T("教学未完成", "Tutorial incomplete")
                : guide.PausesClock ? T("教学停时", "Tutorial hold") : T("教学", "Tutorial");
            if (battle.PlayerPaused) label += T("   ·   手动暂停", "   ·   Player paused");
            return label;
        }

        public void Project(Battle battle, BoardView board, LoadoutPanel loadout)
        {
            var guide = battle.Tutorial;
            if ((guide == null && battle.PendingTrigger?.Rule.Highlight != true) ||
                projectedSize == board.ViewSize) return;
            projectedSize = board.ViewSize;
            var net = battle.Map.Network;
            Vector2 Point(int index) => board.PanelPoint(entry.panel, board.NodeScreenPoint(index));
            Vector2 Resolve(string id)
            {
                for (int i = 0; i < net.Points.Count; i++)
                    if (net.Points[i].Id == id) return Point(i);
                throw new InvalidOperationException("Missing tutorial point " + id);
            }

            var area = Rect.MinMaxRect(12, BoardView.LessonTop,
                projectedSize.x - 294, projectedSize.y - BoardView.Footer);
            if (guide?.Step == TutorialStep.Briefing)
            {
                if (guide.Plan == null)
                {
                    Mark(entry, Point(net.Entrances[0]) + new Vector2(-45, 26));
                    Mark(core, Point(net.Core) + new Vector2(-45, 26));
                    return;
                }
                var from = Resolve(guide.Plan.EntryId);
                var to = Resolve(guide.Plan.CoreId);
                var first = Place(entry, from, to, area, loadout);
                Place(core, to, from, area, loadout, first);
            }
            int slot = Target(battle);
            if (slot < 0) return;
            var at = board.PanelPoint(site.panel, board.ScreenPoint(slot));
            if (guide != null && guide.Plan == null) Mark(site, at + new Vector2(-120, -13));
            else Place(site, at, at, area, loadout);
        }

        // Match .lesson-marker. Try the near edge first, then search clear rows
        // on either side of the projected point on crowded or zoomed-out maps.
        private static Rect Place(Label label, Vector2 at, Vector2 other, Rect area,
            LoadoutPanel loadout, Rect previous = default)
        {
            var size = new Vector2(90, 26);
            var target = new Rect(at - Vector2.one * 22, Vector2.one * 44);
            var avoid = new Rect(other - Vector2.one * 22, Vector2.one * 44);
            var best = new Rect(area.min, size);
            float distance = float.PositiveInfinity;
            void Try(float x, float y)
            {
                var rect = new Rect(Mathf.Round(Mathf.Clamp(x, area.xMin, area.xMax - size.x)),
                    Mathf.Round(Mathf.Clamp(y, area.yMin, area.yMax - size.y)), size.x, size.y);
                float d = (rect.center - at).sqrMagnitude;
                if (d >= distance || rect.Overlaps(target) || rect.Overlaps(avoid) || loadout.CoversSite(rect))
                    return;
                // Include the pointer in the clearance check for the second landmark.
                var extent = Rect.MinMaxRect(Mathf.Min(at.x, rect.xMin), Mathf.Min(at.y, rect.yMin),
                    Mathf.Max(at.x, rect.xMax), Mathf.Max(at.y, rect.yMax));
                if (extent.Overlaps(previous)) return;
                if (other != at)
                {
                    // A leader pointing back across a nearby landmark identifies the wrong object.
                    var line = rect.position + PointerEdge(at - rect.position) - at;
                    float t = Mathf.Clamp01(Vector2.Dot(other - at, line) / line.sqrMagnitude);
                    if (Vector2.Distance(other, at + t * line) < Mathf.Min(6, (other - at).magnitude * .8f)) return;
                }
                distance = d;
                best = rect;
            }

            Try(at.x - 45, at.y + 26);
            if (float.IsInfinity(distance))
            {
                Try(at.x - 118, at.y - 13);
                Try(at.x + 28, at.y - 13);
                Try(at.x - 45, at.y - 62);
                Try(at.x - 118, at.y - 48);
                Try(at.x + 28, at.y - 48);
                if (float.IsInfinity(distance))
                    for (float y = area.yMin; y <= area.yMax; y += 30)
                        for (float x = area.xMin; x <= area.xMax; x += 48) Try(x, y);
            }
            Mark(label, best.position, at - best.position);
            return best;
        }

        private static void Mark(Label label, Vector2 origin, Vector2? pointer = null)
        {
            label.style.left = Mathf.Round(origin.x);
            label.style.top = Mathf.Round(origin.y);
            label.style.display = DisplayStyle.Flex;
            label.userData = pointer;
            label.MarkDirtyRepaint();
        }

        private static Vector2 PointerEdge(Vector2 point) =>
            new Vector2(Mathf.Clamp(point.x, 6, 84), Mathf.Clamp(point.y, 0, 26));

        private static void DrawPointer(Label marker, Painter2D pen)
        {
            if (!(marker.userData is Vector2 point)) return;
            var edge = PointerEdge(point);
            var end = Vector2.MoveTowards(point, edge, 9);
            var color = marker.resolvedStyle.backgroundColor;
            StudioArt.Line(pen, color, 2, edge, end);
            StudioArt.Dot(pen, color, end, 3);
        }
    }
}
