using System;
using Hxls.Simulation;
using UnityEngine;
using UnityEngine.UIElements;
using static Hxls.Player.PlayerText;

namespace Hxls.Player
{
    // Only the rendered step is cached, to invalidate presses across a transition.
    // The battle owns progress, target identities and the clock.
    internal sealed class TutorialPanel
    {
        private readonly VisualElement strip;
        private readonly Label task, entry, core, site;
        private readonly BattleButtons buttons;
        private readonly Action<PlayerActionResult> processed;
        public TutorialStep? Rendered { get; private set; }

        public TutorialPanel(VisualElement hud, BattleButtons buttons, Action<PlayerActionResult> processed)
        {
            this.buttons = buttons;
            this.processed = processed;
            strip = hud.Q("lesson");
            task = strip.Q<Label>("lesson-task");
            entry = hud.Q<Label>("lesson-entry");
            core = hud.Q<Label>("lesson-core");
            site = hud.Q<Label>("lesson-site");
            entry.text = T("敌人入口", "Entry");
            core.text = T("防守核心", "Core");
        }

        public static int Target(Battle battle)
        {
            var guide = battle.Tutorial;
            string id = guide?.Step switch
            {
                TutorialStep.PlaceBeacon => guide.PlatformSiteId,
                TutorialStep.PlaceGuard or TutorialStep.WaitForBlock or TutorialStep.ExplainBlock
                    or TutorialStep.InspectGuard or TutorialStep.Summary => guide.GroundSiteId,
                _ => null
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
            if (rebind || Rendered != guide?.Step)
            {
                buttons.CancelGestures();
                Rendered = guide?.Step;
                entry.style.display = core.style.display = site.style.display = DisplayStyle.None;
                var source = battle.Actions;
                var expected = Rendered;
                var confirm = buttons.Replace(strip, "lesson-confirm", () =>
                {
                    if (expected.HasValue) processed(source.AdvanceTutorial(expected.Value));
                });
                confirm.text = expected switch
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
            strip.style.display = active ? DisplayStyle.Flex : DisplayStyle.None;
            task.text = active ? Instruction(battle, guide) : "";
            int number = Target(battle) + 1;
            site.text = number > 0 ? T($"站位 {number}  >", $"Site {number}  >") : "";
        }

        private static string Instruction(Battle battle, TutorialStatus guide)
        {
            int number = Target(battle) + 1;
            switch (guide.Step)
            {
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

        public void Project(Battle battle, BoardView board)
        {
            if (battle.Tutorial == null) return;
            var net = battle.Map.Network;
            if (battle.Tutorial.Step == TutorialStep.Briefing)
            {
                Mark(entry, board.PanelPoint(entry.panel, board.NodeScreenPoint(net.Entrances[0])));
                Mark(core, board.PanelPoint(core.panel, board.NodeScreenPoint(net.Core)));
            }
            int slot = Target(battle);
            if (slot < 0) return;
            Mark(site, board.PanelPoint(site.panel, board.ScreenPoint(slot)), true);
        }

        private static void Mark(Label label, Vector2 p, bool beside = false)
        {
            label.style.left = Mathf.Round(p.x) - (beside ? 120 : 45);
            label.style.top = Mathf.Round(p.y) + (beside ? -13 : 26);
            label.style.display = DisplayStyle.Flex;
        }
    }
}
