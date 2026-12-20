using System;
using Hxls.Content;
using Hxls.Simulation;
using UnityEngine;
using UnityEngine.UIElements;
using static Hxls.Player.PlayerText;

namespace Hxls.Player
{
    internal sealed class IntelPanel
    {
        private readonly VisualElement panel, controls, filters, groups;
        private readonly ScrollView scroll;
        private Button open, close;
        private readonly BattleButtons buttons;
        private readonly Action<PlayerActionResult> processed;
        private readonly Action closed;
        private Battle game;
        private PlayerActions actions;
        private WaveIntel shown;

        public bool Visible => shown != null;

        public IntelPanel(VisualElement hud, BattleButtons buttons, Action<PlayerActionResult> processed, Action closed)
        {
            this.buttons = buttons;
            this.processed = processed;
            this.closed = closed;
            controls = hud.Q("battle-controls");
            panel = hud.Q("intel-panel");
            filters = panel.Q("intel-filters");
            groups = panel.Q("intel-groups");
            scroll = panel.Q<ScrollView>("intel-scroll");
        }

        public void Bind(Battle battle)
        {
            Hide();
            game = battle;
            actions = game.Actions;
            open = buttons.Replace(controls, "intel-open", () => View(null));
            open.text = T("查看敌情", "Enemy intel");
            close = buttons.Replace(panel, "intel-close", Close);
            close.text = T("关闭   Esc", "Close   Esc");
            filters.Clear();
            var net = game.Map.Network;
            open.style.display = net == null ? DisplayStyle.None : DisplayStyle.Flex;
            if (net == null) return;
            Filter("intel-all", T("全部", "All"), null);
            for (int i = 0; i < net.Entrances.Count; i++)
            {
                string id = net.Points[net.Entrances[i]].Id;
                Filter("intel-entry-" + i, T($"入口 {i + 1}", $"Entry {i + 1}") + "  ·  " + id, id);
            }
        }

        private void Filter(string name, string text, string id)
        {
            var choice = new Button
                { name = name, enableRichText = false, parseEscapeSequences = false, text = text, userData = id };
            buttons.Bind(choice, () => { if (Visible) View(id); });
            filters.Add(choice);
        }

        private void View(string id)
        {
            if (actions != game.Actions) return;
            var result = actions.ViewIntel(game.WaveIndex, id);
            if (result.Intel != null)
            {
                bool opening = !Visible;
                if (opening)
                {
                    buttons.CancelGestures();
                    controls.SetEnabled(false);
                    panel.style.display = DisplayStyle.Flex;
                }
                Render(result.Intel);
                if (opening) close.Focus();
            }
            processed(result);
        }

        public void Refresh(bool trading)
        {
            open.SetEnabled(trading && game.Map.Network != null && game.Tutorial?.Step != TutorialStep.Briefing);
            open.EnableInClassList("lesson-target", game.Tutorial?.Step == TutorialStep.Intel);
            if (!Visible) return;
            if (!trading) Close();
            else if (shown.WaveIndex != game.WaveIndex)
            {
                var next = actions.QueryIntel(shown.EntranceId);
                if (next != null) Render(next);
            }
        }

        private void Render(WaveIntel intel)
        {
            shown = intel;
            string wave = $"{intel.WaveIndex + 1} / {intel.WaveCount}";
            panel.Q<Label>("intel-heading").text = T($"本波敌情    ·    波次 {wave}", $"Enemy intel    ·    Wave {wave}");
            panel.Q<Label>("intel-summary").text = T($"本波计划 {intel.WaveTotal} 人    ·    当前筛选 {intel.Count} 人",
                $"Wave plan  {intel.WaveTotal}    ·    Showing  {intel.Count}");
            foreach (var filter in filters.Children())
                filter.EnableInClassList("current", (string)filter.userData == intel.EntranceId);

            groups.Clear();
            if (intel.Count == 0)
                groups.Add(new Label(T("本波该入口没有出兵。", "No groups from this entry this wave.")) { name = "intel-empty" });
            foreach (var item in intel.Groups)
            {
                var route = item.Route;
                var enemy = item.Group.Enemy;
                string entry = T($"入口 {item.EntranceIndex + 1}", $"Entry {item.EntranceIndex + 1}");
                string kind = route.IsAir ? T("空中", "Air") : T("地面", "Ground");
                string speed = $"{enemy.Stats.MoveSpeed * 100m / UnitStats.NormalSpeed:0.##}%";
                string block = enemy.BlockCost == 0 ? T("不可拦截", "Unblockable")
                    : T($"阻挡占用 {enemy.BlockCost}", $"Block cost {enemy.BlockCost}");
                string stats = T($"生命 {enemy.Stats.MaxHealth}    ·    移速 {speed}",
                    $"HP {enemy.Stats.MaxHealth}    ·    Speed {speed}") + "    ·    " + block;
                var label = new Label
                {
                    name = "intel-group-" + item.GroupIndex,
                    enableRichText = false,
                    parseEscapeSequences = false,
                    text = $"#{item.GroupIndex + 1}    {T(enemy.NameZh, enemy.NameEn)} × {item.Group.Count}    ·    {kind}    ·    {stats}\n" +
                        $"{enemy.Id}    /    {entry}  {item.EntranceId}    /    {route.Name}  [{route.Id}]"
                };
                label.EnableInClassList("air", route.IsAir);
                groups.Add(label);
            }
            scroll.scrollOffset = Vector2.zero;
        }

        private void Hide()
        {
            buttons.CancelGestures();
            shown = null;
            groups.Clear();
            panel.style.display = DisplayStyle.None;
            controls.SetEnabled(true);
        }

        public void Close()
        {
            if (!Visible) return;
            Hide();
            closed();
            if (open.enabledInHierarchy) open.Focus();
            else controls.Q<Button>("start").Focus();
        }
    }
}
