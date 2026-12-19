using System;
using System.Collections.Generic;
using Hxls.Content;
using Hxls.Simulation;
using UnityEngine;
using UnityEngine.UIElements;
using static Hxls.Player.PlayerText;

namespace Hxls.Player
{
    // Inspect a socket without changing it. Only the choice buttons issue a
    // deployment command. A trial never receives a reference to the editor.
    internal sealed class LoadoutPanel
    {
        private readonly ScrollView panel;
        private readonly Button[] pins = new Button[RoadNetwork.MaxSites];
        private Vector2Int screen;
        private readonly Button[] slots = new Button[RoadNetwork.MaxSites];
        private readonly Dictionary<Defender, Button> cards = new Dictionary<Defender, Button>();
        private readonly Action changed;
        private readonly Button withdraw;
        private Battle game;
        public int Selected { get; private set; } = -1;
        public bool Visible => game?.Map.Network != null;
        private bool Trading => Visible && (game.State == Phase.Planning || game.State == Phase.Running);
        public Defender Preview { get; private set; }

        // Disabled cards can still preview a tower the player is saving for.
        public bool HoverPanel(Vector2 at)
        {
            Preview = null;
            if (!Visible || !panel.worldBound.Contains(at)) return false;
            if (Trading && Selected >= 0)
                foreach (var pair in cards)
                    if (pair.Key.Terrain == game.Map.Network.Sites[Selected].Kind &&
                        pair.Value.worldBound.Contains(at)) Preview = pair.Key;
            return true;
        }

        public LoadoutPanel(VisualElement hud, Action onChange)
        {
            panel = hud.Q<ScrollView>("loadout");
            changed = onChange;
            panel.Q<Label>("loadout-title").text = T("部署", "Deployment");
            var list = panel.Q("slot-list");
            for (int i = 0; i < slots.Length; i++)
            {
                int slot = i;
                var button = slots[i] = new Button(() => Select(slot)) { name = "slot-" + i };
                button.AddToClassList("slot");
                var mark = new VisualElement { pickingMode = PickingMode.Ignore };
                mark.AddToClassList("slot-mark");
                mark.generateVisualContent += ctx =>
                {
                    if (!Visible || slot >= game.Map.Network.Sites.Count) return;
                    StudioArt.Post(ctx.painter2D, new Vector2(9, 9), 7,
                        game.Map.Network.Sites[slot].Kind == SiteKind.Ground);
                };
                button.Add(mark);
                button.Add(new Label((i + 1).ToString()) { pickingMode = PickingMode.Ignore });
                list.Add(button);

                var pin = pins[i] = new Button(() => Select(slot))
                {
                    name = "pin-" + i,
                    text = (i + 1).ToString(),
                    focusable = false
                };
                pin.AddToClassList("site-pin");
                pin.style.display = DisplayStyle.None;
                hud.Add(pin);
            }
            foreach (var terrain in new[] { SiteKind.Ground, SiteKind.Platform })
                foreach (var unit in Roster.For(terrain)) AddCard(unit);

            withdraw = panel.Q<Button>("withdraw");
            withdraw.clicked += () =>
            {
                if (Trading && game.Withdraw(Selected)) changed();
            };
        }

        public static string Reason(DeploymentQuote quote)
        {
            if (quote.Placement != PlacementIssue.None)
                return quote.Placement switch
                {
                    PlacementIssue.OnPath => T("道路不可建造", "Cannot build on the path"),
                    PlacementIssue.TowerLimit => T("信标已满，先撤回一座", "Tower limit reached. Withdraw one first."),
                    PlacementIssue.Busy => T("结算中", "Busy"),
                    PlacementIssue.Empty => T("空位", "Empty"),
                    _ => T("位置不可用", "Invalid site")
                };
            return quote.Issue switch
            {
                TradeIssue.InsufficientFunds => T($"差 {quote.Trade.Value.Shortfall}", $"Short {quote.Trade.Value.Shortfall}"),
                TradeIssue.SameDefender => T("已部署", "Active"),
                TradeIssue.BattleEnded => T("已结束", "Ended"),
                _ => T("不可用", "Unavailable")
            };
        }

        public static string Refund(TradeQuote trade)
        {
            string label = T($"撤回  +{trade.BalanceDelta}", $"Withdraw  +{trade.BalanceDelta}");
            return trade.Refund == trade.BalanceDelta ? label : label + T("  (已封顶)", "  (cap)");
        }

        private static string NameOf(Defender unit)
        {
            if (unit == Roster.Snare) return T("迟滞陷阱", "Snare");
            if (unit == Roster.Guard) return T("决斗员", "Duelist");
            if (unit == Roster.Beacon) return T("信标塔", "Beacon");
            if (unit == Roster.Watch) return T("瞭望塔", "Watchtower");
            return unit.Id;
        }

        private static string Description(Defender unit)
        {
            float interval = unit.Interval / (float)Battle.TickRate;
            if (unit.Role == DefenderRole.Trap)
            {
                float hold = unit.HoldTicks / (float)Battle.TickRate;
                return T($"拦住地面目标 {hold:0.##} 秒\n仅延缓，不造成伤害", $"Holds ground foe {hold:0.##} s\nDelays without damage");
            }
            if (unit.Role == DefenderRole.Duelist)
                return T($"拦住并攻击一个地面目标\n每 {interval:0.##} 秒攻击一次", $"Duels one ground foe\nHits every {interval:0.##} s");
            float range = unit.Range / (float)MapPosition.Scale;
            return T($"对地对空 · 射程 {range:0.##} 格\n每 {interval:0.##} 秒攻击一次", $"Ground + air · {range:0.##} tiles\nFires every {interval:0.##} s");
        }

        private void AddCard(Defender unit)
        {
            var card = new Button(() =>
            {
                if (Trading && game.Deploy(Selected, unit)) changed();
            }) { name = "unit-" + unit.Id.Substring(unit.Id.IndexOf(':') + 1) };
            card.AddToClassList("unit-card");
            var head = new VisualElement { pickingMode = PickingMode.Ignore };
            head.AddToClassList("row");
            head.Add(new Label(NameOf(unit)) { pickingMode = PickingMode.Ignore });
            var state = new Label { pickingMode = PickingMode.Ignore };
            state.AddToClassList("unit-state");
            head.Add(state);
            card.Add(head);
            var stats = new Label(Description(unit)) { pickingMode = PickingMode.Ignore };
            stats.AddToClassList("unit-stats");
            card.Add(stats);
            cards.Add(unit, card);
            panel.Q("unit-options").Add(card);
        }

        public void Select(int slot)
        {
            if (!Trading || slot < 0 || slot >= game.Map.Network.Sites.Count) return;
            Selected = slot;
            Preview = null;
            Refresh(game);
        }

        // Never let a pending card release buy a replacement for a casualty.
        public void Lost(int slot)
        {
            if (slot != Selected) return;
            Selected = -1;
            Preview = null;
        }

        // The camera stays fixed throughout the trial unless the window changes size.
        // Keep the numbered buttons on the near rim of their respective sockets.
        public void ProjectSites(BoardView board)
        {
            if (!Visible) return;
            var size = new Vector2Int(Screen.width, Screen.height);
            if (size == screen) return;
            screen = size;
            var offset = new Vector2(.39f, .25f) * board.PixelsPerTile;
            int count = game.Map.Network.Sites.Count;
            var centers = new Vector2[count];
            for (int i = 0; i < count; i++)
            {
                var point = board.ScreenPoint(i);
                centers[i] = RuntimePanelUtils.ScreenToPanel(panel.panel, new Vector2(point.x, size.y - point.y));
            }
            for (int i = 0; i < count; i++)
            {
                var at = centers[i] + offset;
                // On crowded, zoomed-out boards keep the underlying sockets clickable.
                // All numbers remain available in the deployment panel.
                bool clear = true;
                for (int j = 0; j < count; j++)
                    if ((centers[j] - at).sqrMagnitude < 18 * 18 ||
                        (i != j && (centers[i] - centers[j]).sqrMagnitude < 27 * 27)) clear = false;
                pins[i].style.display = clear ? DisplayStyle.Flex : DisplayStyle.None;
                pins[i].style.left = Mathf.Round(at.x) - 12;
                pins[i].style.top = Mathf.Round(at.y) - 12;
            }
        }

        public void Refresh(Battle battle)
        {
            if (game != battle)
            {
                game = battle;
                screen = Vector2Int.zero;
                foreach (var pin in pins) pin.style.display = DisplayStyle.None;
                Selected = Visible ? 0 : -1;
                Preview = null;
                panel.scrollOffset = Vector2.zero;
            }
            panel.style.display = Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!Visible)
            {
                Preview = null;
                foreach (var pin in pins) pin.style.display = DisplayStyle.None;
                return;
            }
            var sites = game.Map.Network.Sites;
            if (!Trading) Preview = null;
            var deployed = game.DeploymentAt(Selected);
            panel.Q<Label>("loadout-count").text = $"{game.DeploymentOrder.Count} / {sites.Count}";
            for (int i = 0; i < slots.Length; i++)
            {
                slots[i].style.display = i < sites.Count ? DisplayStyle.Flex : DisplayStyle.None;
                slots[i].SetEnabled(Trading);
                pins[i].SetEnabled(Trading);
                pins[i].EnableInClassList("current", i == Selected);
                pins[i].EnableInClassList("filled", game.UnitAt(i) != null);
                slots[i].EnableInClassList("current", i == Selected);
                slots[i].EnableInClassList("filled", game.UnitAt(i) != null);
                slots[i][0].MarkDirtyRepaint();
            }
            var help = panel.Q<Label>("choice-help");
            var title = panel.Q<Label>("selected-slot");
            panel.Q("unit-options").style.display = Selected < 0 ? DisplayStyle.None : DisplayStyle.Flex;
            withdraw.style.display = Selected < 0 ? DisplayStyle.None : DisplayStyle.Flex;
            help.text = !Trading ? T("战斗结束，无法调整部署。", "Battle over. Trading closed.")
                : T("点地图或编号选位，点卡片部署。", "Pick a site, then a unit.");
            if (Selected < 0)
            {
                title.text = Trading ? T("单位阵亡，请重新选位", "Unit lost. Select a site.")
                    : T("该单位已阵亡", "Unit lost.");
                withdraw.SetEnabled(false);
                foreach (var card in cards.Values) card.SetEnabled(false);
                return;
            }

            var terrain = sites[Selected].Kind;
            string kind = terrain == SiteKind.Ground ? T("地面", "Ground") : T("高台", "Platform");
            title.text = deployed == null ? $"{kind} {Selected + 1}   /   " + T("空位", "Empty")
                : $"#{Selected + 1}   {NameOf(deployed.Unit)}   {deployed.Life}/{deployed.Stats.MaxHealth}";
            foreach (var pair in cards)
            {
                var card = pair.Value;
                bool show = pair.Key.Terrain == terrain;
                card.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
                if (!show) continue;
                var quote = game.QuoteDeploy(Selected, pair.Key);
                card.SetEnabled(quote.Allowed);
                card.EnableInClassList("equipped", pair.Key == deployed?.Unit);
                card.EnableInClassList("short", quote.Issue == TradeIssue.InsufficientFunds);
                ((Label)card[0][0]).text = $"{NameOf(pair.Key)}  {quote.Trade?.NewPrice}";
                ((Label)card[0][1]).text = !quote.Allowed ? Reason(quote)
                    : deployed == null ? T("部署", "Deploy")
                    : T($"换 {quote.Trade.Value.BalanceDelta:+0;-0;0}", $"Swap {quote.Trade.Value.BalanceDelta:+0;-0;0}");
            }
            var back = game.QuoteWithdraw(Selected);
            withdraw.SetEnabled(back.Allowed);
            withdraw.text = back.Allowed ? Refund(back.Trade.Value) : T("撤回", "Withdraw");
        }
    }
}
