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
        private Defender preview;
        public int Selected { get; private set; } = -1;
        public bool Visible => game?.Map.Network != null && game.State == Phase.Planning;
        public Defender Preview => Visible ? preview : null;
        public bool Contains(Vector2 at) => Visible && panel.worldBound.Contains(at);

        public LoadoutPanel(VisualElement hud, Action onChange)
        {
            panel = hud.Q<ScrollView>("loadout");
            changed = onChange;
            panel.Q<Label>("loadout-title").text = T("战前部署", "Deployment");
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
            withdraw.text = T("撤回单位", "Withdraw");
            withdraw.clicked += () =>
            {
                if (Visible && game.Withdraw(Selected)) changed();
            };
            panel.Q<Label>("choice-help").text = T("点地图或编号选位，再点卡片部署。\n开战前可随时更换或撤回。",
                "Pick a site on the map or above. Choose a unit to deploy or replace it before the wave.");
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
                return T($"拦住一个地面目标直到击退\n每 {interval:0.##} 秒攻击一次", $"Duels one ground foe\nHits every {interval:0.##} s");
            float range = unit.Range / (float)MapPosition.Scale;
            return T($"对地对空 · 射程 {range:0.##} 格\n每 {interval:0.##} 秒攻击一次", $"Ground + air · {range:0.##} tiles\nFires every {interval:0.##} s");
        }

        private void AddCard(Defender unit)
        {
            var card = new Button(() =>
            {
                if (Visible && game.Deploy(Selected, unit)) changed();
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
            card.RegisterCallback<PointerEnterEvent>(_ => preview = unit);
            card.RegisterCallback<PointerLeaveEvent>(_ => { if (preview == unit) preview = null; });
            cards.Add(unit, card);
            panel.Q("unit-options").Add(card);
        }

        public void Select(int slot)
        {
            if (!Visible || slot < 0 || slot >= game.Map.Network.Sites.Count) return;
            Selected = slot;
            preview = null;
            Refresh(game);
        }

        // The camera is fixed during planning except when the window changes size.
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
                preview = null;
                panel.scrollOffset = Vector2.zero;
            }
            panel.style.display = Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!Visible)
            {
                preview = null;
                foreach (var pin in pins) pin.style.display = DisplayStyle.None;
                return;
            }
            var sites = game.Map.Network.Sites;
            var terrain = sites[Selected].Kind;
            var deployed = game.UnitAt(Selected);
            panel.Q<Label>("loadout-count").text = $"{game.DeploymentOrder.Count} / {sites.Count}";
            for (int i = 0; i < slots.Length; i++)
            {
                slots[i].style.display = i < sites.Count ? DisplayStyle.Flex : DisplayStyle.None;
                pins[i].EnableInClassList("current", i == Selected);
                pins[i].EnableInClassList("filled", game.UnitAt(i) != null);
                slots[i].EnableInClassList("current", i == Selected);
                slots[i].EnableInClassList("filled", game.UnitAt(i) != null);
                slots[i][0].MarkDirtyRepaint();
            }
            string kind = terrain == SiteKind.Ground ? T("地面位", "Ground") : T("高台位", "Platform");
            panel.Q<Label>("selected-slot").text = $"{kind}  {Selected + 1}   /   " +
                (deployed == null ? T("空位", "Empty") : NameOf(deployed));
            foreach (var pair in cards)
            {
                var card = pair.Value;
                card.style.display = pair.Key.Terrain == terrain ? DisplayStyle.Flex : DisplayStyle.None;
                card.EnableInClassList("equipped", pair.Key == deployed);
                ((Label)card[0][1]).text = pair.Key == deployed ? T("已部署", "Active")
                    : deployed == null ? T("部署", "Deploy") : T("替换", "Swap");
            }
            withdraw.SetEnabled(deployed != null);
        }
    }
}
