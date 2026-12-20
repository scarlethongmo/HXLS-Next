using System;
using Hxls.Simulation;
using UnityEngine;
using UnityEngine.UIElements;
using static Hxls.Player.PlayerText;

namespace Hxls.Player
{
    // Knows the visual tree and camera, but has no dependency on the workshop or scene entry.
    public sealed class BattleHud : IDisposable
    {
        private readonly VisualElement hud, incomeFill;
        private readonly Label readout, prompt, income;
        private readonly BattleButtons buttons = new BattleButtons();
        private readonly TutorialPanel lesson;
        private readonly IntelPanel intel;
        private readonly LoadoutPanel loadout;
        private Button beginLesson, play, workshop, pace;
        private int gridHover = -1;
        private BoardView board;
        private Battle battle;

        public LoadoutPanel Loadout => loadout;
        public bool IntelVisible => intel.Visible;
        public bool GuidanceChanged => lesson.Changed(battle);
        private bool Trading => battle.State == Phase.Planning || battle.State == Phase.Running;

        public BattleHud(VisualElement battleRoot, Action syncTrade, Action<PlayerActionResult> process, Action closed)
        {
            hud = battleRoot;
            lesson = new TutorialPanel(hud, buttons, process);
            var controls = hud.Q("battle-controls");
            hud.RegisterCallback<GeometryChangedEvent>(evt =>
                controls.EnableInClassList("compact", evt.newRect.width < 1100));
            loadout = new LoadoutPanel(hud, syncTrade, buttons, process);
            intel = new IntelPanel(hud, buttons, process, closed);
            income = hud.Q<Label>("income");
            incomeFill = hud.Q("income-fill");
            readout = hud.Q<Label>("readout");
            prompt = hud.Q<Label>("prompt");
        }

        public void Attach(Battle game, Material surface, Camera view)
        {
            board?.Dispose();
            battle = game;
            gridHover = -1;
            board = view == null ? null : new BoardView(game, surface, view, hud.Q("combat-overlay"));
            SyncDeployments();
        }

        public void SetVisible(bool visible)
        {
            if (!visible) CancelGestures();
            hud.SetEnabled(visible);
            hud.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            board?.SetVisible(visible);
        }

        public void CancelGestures() => buttons.CancelGestures();
        public void SyncDeployments() => board?.SyncDeployments();
        public void CloseIntel() => intel.Close();
        public void Dispose() => board?.Dispose();

        public void Bind(Func<bool> isCurrent, Action begin, Action startOrPause, Action retry,
            Action openStudio, Action changeSpeed)
        {
            buttons.IsCurrent = isCurrent;
            buttons.IgnoreMultiClick = battle.Tutorial != null;
            beginLesson = buttons.Replace(hud, "lesson-begin", begin);
            beginLesson.text = T("开始教学", "Start tutorial");
            intel.Bind(battle);
            play = buttons.Replace(hud, "start", startOrPause);
            // Only suppress a second pointer press on the button that just
            // changed from Start to Pause. Navigation submits are independent.
            bool startedHere = false;
            play.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.button != 0) return;
                if (startedHere && battle.State == Phase.Running && evt.clickCount > 1)
                    evt.StopImmediatePropagation();
                startedHere = battle.State == Phase.Planning;
            }, TrickleDown.TrickleDown);
            play.RegisterCallback<NavigationSubmitEvent>(_ => startedHere = false, TrickleDown.TrickleDown);
            var reset = buttons.Replace(hud, "reset", retry);
            reset.text = battle.Tutorial == null ? T("重置   R", "Reset   R") : T("重试   R", "Retry   R");
            workshop = buttons.Replace(hud, "workshop", openStudio);
            pace = buttons.Replace(hud, "pace", changeSpeed);
        }

        public void ShowOffer(bool visible)
        {
            beginLesson.SetEnabled(visible);
            beginLesson.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }

        // Only refresh labels when their displayed values change, even at 4x speed.
        public (int Balance, int Health, int Defeated, int Spawned, int Blocks, int Wave, int? Life, int? Used) Readout()
        {
            var selected = battle.DeploymentAt(loadout.Selected);
            return (battle.Balance, battle.Health, battle.Defeated, battle.Spawned, battle.Blocks,
                battle.WaveIndex, selected?.Life, selected?.BlockUsed);
        }

        public void ShowIncome()
        {
            float left = battle.NextIncomeTick - battle.Tick;
            incomeFill.style.width = Length.Percent(100 * (1 - left / BattleEconomy.IncomeInterval));
        }

        public void Refresh(bool rebind, bool offer, bool inTrial, bool fromCatalog, int multiplier, bool needsIntel)
        {
            lesson.Refresh(battle, rebind);
            ShowOffer(offer);
            loadout.Refresh(battle, rebind);
            intel.Refresh(Trading);
            string rate = $"+{BattleEconomy.IncomeAmount} / {BattleEconomy.IncomeInterval / (float)Battle.TickRate:0.##}";
            income.text = !Trading ? T("已结算", "Final balance")
                : battle.Balance == BattleEconomy.BalanceCap ? T("已达上限", "At capacity")
                : rate + T(" 秒", " s") + (battle.State == Phase.Planning ? T(" · 开战后", " · in battle")
                    : battle.IsPaused ? T(" · 暂停", " · paused") : T(" · 模拟时间", " · game time"));
            ShowIncome();
            hud.Q<Label>("title").text = battle.Map.Title;
            hud.Q<Label>("mode").text = inTrial ? T("关卡工坊    /    试玩", "STAGE STUDIO   /   PLAYTEST") : "HXLS   /   NEXT      +      01";
            workshop.text = !inTrial ? T("关卡工坊", "Stage Studio") : fromCatalog
                ? T("返回工坊   Esc", "Back to studio   Esc") : T("返回编辑   Esc", "Back to editor   Esc");
            pace.style.display = inTrial ? DisplayStyle.Flex : DisplayStyle.None;
            pace.text = T($"{multiplier}×  速度", $"{multiplier}×  Speed");
            readout.text = T($"核心  {battle.Health}    ·    击退  {battle.Defeated:D2}/{battle.Map.UnitCount:D2}",
                $"CORE  {battle.Health}   ·   KOs  {battle.Defeated:D2}/{battle.Map.UnitCount:D2}");
            var guide = battle.Tutorial;
            bool pending = !Trading && guide?.ResultReleased == false;
            play.SetEnabled(!pending && (guide == null || battle.State != Phase.Planning || guide.Step == TutorialStep.Start));
            play.text = pending ? T("已结束", "Battle over") : battle.State switch
            {
                Phase.Planning => T("开始波次", "Start wave"),
                Phase.Running => battle.PlayerPaused ? T("继续", "Resume") : T("暂停", "Pause"),
                _ => T("再来一次", "Play again")
            };
            var net = battle.Map.Network;
            if (net != null)
            {
                string wave = $"{battle.WaveIndex+1} / {net.Waves.Count}";
                hud.Q<Label>("mode").text = T($"关卡工坊    /    试玩      ·      波次  {wave}", $"PLAYTEST    /    WAVE  {wave}");
                prompt.text = guide != null ? TutorialPanel.Status(battle)
                    : needsIntel ? T("请先查看敌情", "View enemy intel first") : BattlePrompts.Road(battle);
                return;
            }
            RefreshGrid();
        }

        private void RefreshGrid()
        {
            if (!Trading)
            {
                prompt.text = battle.State == Phase.Victory ? T("防守成功", "Route secured    /    Victory")
                    : T("核心失守     /     试试覆盖更多弯道。", "Core offline    /    Try covering more bends.");
                return;
            }
            string count = $"{battle.DeploymentOrder.Count}/{Battle.TowerLimit}";
            string prefix = battle.IsPaused ? T("暂停   ·   ", "Paused   ·   ") : "";
            string hint = T("点击空地部署，再次点击撤回", "Click open tiles to place or remove");
            if (gridHover >= 0)
            {
                var quote = battle.QuoteToggleTower(gridHover);
                hint = !quote.Allowed ? LoadoutPanel.Reason(quote)
                    : battle.DeploymentAt(gridHover) != null ? LoadoutPanel.Refund(quote.Trade.Value)
                    : T($"部署  {quote.Trade.Value.NewPrice}", $"Deploy  {quote.Trade.Value.NewPrice}");
                hint = $"#{gridHover}   {hint}";
            }
            prompt.text = prefix + T($"信标 {count}   ·   ", $"Beacons {count}   ·   ") + hint;
        }

        public Vector2 ScreenPoint(int cell) => board.ScreenPoint(cell);

        public bool TryPick(Vector2 cursor, out int cell)
        {
            cell = -1;
            if (board == null) return false;
            var point = board.PanelPoint(hud.panel, cursor);
            if (loadout.HoverPanel(point)) return false;
            var hit = hud.panel.Pick(point);
            if (hit != null && hud.Contains(hit)) return false;
            board.FrameCamera();
            cell = board.Pick(cursor);
            return true;
        }

        public void Draw(int hover, double debt)
        {
            if (battle.Map.Network == null && gridHover != hover)
            {
                gridHover = hover;
                RefreshGrid();
            }
            if (board == null) return;
            int target = !Trading || intel.Visible ? -1 : loadout.Visible && hover < 0 ? loadout.Selected : hover;
            board.Draw(target, (float)Math.Min(1, debt), target == loadout.Selected ? loadout.Preview : null);
            loadout.ProjectSites(board);
            lesson.Project(battle, board, loadout);
        }
    }
}
