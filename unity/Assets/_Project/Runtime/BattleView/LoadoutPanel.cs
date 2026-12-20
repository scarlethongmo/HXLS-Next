using System;
using System.Collections.Generic;
using System.Linq;
using Hxls.Content;
using Hxls.Simulation;
using UnityEngine;
using UnityEngine.UIElements;
using static Hxls.Player.PlayerText;

namespace Hxls.Player
{
    // Inspect a socket without changing it. Only the choice buttons issue a
    // deployment command. A trial never receives a reference to the editor.
    public sealed class LoadoutPanel
    {
        private readonly ScrollView panel;
        private readonly Label balance;
        private readonly VisualElement options;
        private bool paused, lost;
        private Phase phase;
        private readonly Button[] pins = new Button[RoadNetwork.MaxSites];
        private Vector2Int screen;
        private readonly Rect[] pinBounds = new Rect[RoadNetwork.MaxSites];
        private readonly Vector2[] centers = new Vector2[RoadNetwork.MaxSites];
        private readonly Button[] slots = new Button[RoadNetwork.MaxSites];
        private readonly Dictionary<Defender, Button> cards = new Dictionary<Defender, Button>();
        private readonly Action changed;
        private readonly VisualElement hud;
        private readonly BattleButtons buttons;
        private readonly Action<PlayerActionResult> processed;
        private Button withdraw, cancel;
        private PlayerActions actions;
        private Battle game;
        public int Selected { get; private set; } = -1;
        public bool Visible => game?.Map.Network != null;
        private bool Trading => Visible && (game.State == Phase.Planning || game.State == Phase.Running);
        private bool Inspecting => game.Tutorial?.Step == TutorialStep.InspectGuard;
        public Defender Preview { get; private set; }

        internal static string NoMatchingSite => T("没有匹配站位，请回工坊调整名册或站位。",
            "No matching sites. Edit the roster or sites in Studio.");

        internal static bool HasMatchingSite(Battle battle, SiteKind kind) =>
            battle.AllowedDefenders(kind).Count > 0 && battle.Map.Network.Sites.Any(site => site.Kind == kind);

        // Disabled cards can still preview a tower the player is saving for.
        public bool HoverPanel(Vector2 at)
        {
            Preview = null;
            if (!Visible || !panel.worldBound.Contains(at)) return false;
            if (Trading && Selected >= 0)
                foreach (var unit in game.AllowedDefenders(game.Map.Network.Sites[Selected].Kind))
                {
                    var card = cards[unit];
                    if (card.style.display.value == DisplayStyle.Flex && card.worldBound.Contains(at))
                    {
                        Preview = unit;
                        break;
                    }
                }
            return true;
        }

        internal LoadoutPanel(VisualElement hud, Action onChange, BattleButtons buttons = null,
            Action<PlayerActionResult> processed = null)
        {
            this.hud = hud.Q("battle-controls");
            this.buttons = buttons ?? new BattleButtons();
            this.processed = processed;
            panel = hud.Q<ScrollView>("loadout");
            var selected = panel.Q<Label>("selected-slot");
            selected.enableRichText = false;
            selected.parseEscapeSequences = false;
            balance = hud.Q<Label>("balance");
            options = panel.Q("unit-options");
            changed = onChange;
            panel.Q<Label>("loadout-title").text = T("部署", "Deployment");
        }

        private void BindSites()
        {
            var list = panel.Q("slot-list");
            list.Clear();
            foreach (var old in pins) old?.RemoveFromHierarchy();
            for (int i = 0; i < slots.Length; i++)
            {
                int slot = i;
                var button = slots[i] = new Button { name = "slot-" + i };
                buttons.Bind(button, () => Select(slot));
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

                var pin = pins[i] = new Button
                {
                    name = "pin-" + i,
                    text = (i + 1).ToString(),
                    focusable = false
                };
                buttons.Bind(pin, () => Select(slot));
                pin.AddToClassList("site-pin");
                pin.style.display = DisplayStyle.None;
                hud.Add(pin);
            }
            withdraw = buttons.Replace(panel, "withdraw", () =>
            {
                if (Trading && Selected >= 0 && actions == game.Actions) Trade(actions.Withdraw(Selected));
            });
            cancel = buttons.Replace(panel, "cancel-selection", CancelSelection);
            cancel.text = T("取消选位", "Deselect");
        }

        private void Trade(PlayerActionResult result)
        {
            if (result.Source != game.Actions) return;
            if (result.Accepted)
            {
                buttons.CancelGestures();
                changed();
            }
            else
            {
                Refresh(game);
                panel.Q<Label>("choice-help").text = result.Quote is DeploymentQuote quote && !quote.Allowed
                    ? Reason(quote) : T("交易未完成，请重试。", "Trade failed. Try again.");
            }
            processed?.Invoke(result);
        }

        public static string Reason(DeploymentQuote quote)
        {
            if (quote.Placement != PlacementIssue.None)
                return quote.Placement switch
                {
                    PlacementIssue.OnPath => T("道路不可建造", "Cannot build on the path"),
                    PlacementIssue.TowerLimit => T("信标已满，先撤回一座", "Tower limit reached. Withdraw one first."),
                    PlacementIssue.Busy => T("结算中", "Busy"),
                    PlacementIssue.TutorialLocked => T("教学锁定", "Tutorial lock"),
                    PlacementIssue.NotInRoster => T("本关不可用", "Not in this roster"),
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

        private DefenderDefinition Definition(Defender unit) => game.Map.Catalog.TryGetDefender(unit.Id, out var value)
            ? value : throw new InvalidOperationException($"Missing battle definition: {unit.Id}");

        private static string Description(DefenderDefinition unit, Deployment deployed = null)
        {
            string Tiles(int value) => (value / (float)MapPosition.Scale).ToString("0.##") +
                (value == MapPosition.Scale ? " tile" : " tiles");
            float interval = unit.Stats.AttackIntervalTicks / (float)Battle.TickRate;
            if (unit.BlockCapacity > 0)
            {
                string block = deployed == null ? T($"阻挡容量 {unit.BlockCapacity}", $"Capacity {unit.BlockCapacity}")
                    : T($"已挡 {deployed.Occupants.Count} 人 · 占用 {deployed.BlockUsed}/{unit.BlockCapacity}",
                        $"Held {deployed.Occupants.Count} · Used {deployed.BlockUsed}/{unit.BlockCapacity}");
                float radius = unit.BlockRange / (float)MapPosition.Scale;
                block += unit.BlockRange == 0 ? T(" · 路点", " · Road stop")
                    : T($"\n阻挡 {radius:0.##} 格 + 敌人半径", $"\nBlock {Tiles(unit.BlockRange)} + foe radius");
                if (unit.Kind == DefenderKind.Trap)
                {
                    float hold = unit.HoldTicks / (float)Battle.TickRate;
                    return block + T($"\n延缓 {hold:0.##} 秒 · 无伤害", $"\nHolds {hold:0.##} s · No damage");
                }
                return block + T($"\n每 {interval:0.##} 秒攻击一人", $"\nHits one every {interval:0.##} s");
            }
            float range = unit.Stats.AttackRange / (float)MapPosition.Scale;
            if (unit.AreaRadius > 0)
            {
                float area = unit.AreaRadius / (float)MapPosition.Scale;
                return T($"对地对空 · 射程 {range:0.##} 格\n起手固定落点 · 半径 {area:0.##} 格\n生效时重选圈内全部敌人\n每 {interval:0.##} 秒攻击一次",
                    $"Ground + air · {Tiles(unit.Stats.AttackRange)}\nFixed aim · Radius {Tiles(unit.AreaRadius)}\nHits all inside at impact\nFires every {interval:0.##} s");
            }
            return T($"对地对空 · 射程 {range:0.##} 格\n每 {interval:0.##} 秒攻击一次", $"Ground + air · {Tiles(unit.Stats.AttackRange)}\nFires every {interval:0.##} s");
        }

        private void AddCard(Defender unit)
        {
            var card = CreateCard(Definition(unit));
            buttons.Bind(card, () =>
            {
                if (Trading && Selected >= 0 && actions == game.Actions) Trade(actions.Deploy(Selected, unit));
            });
            cards.Add(unit, card);
            options.Add(card);
        }

        // The catalog owns the caption and list price. Only a battle quote enables the action.
        internal static Button CreateCard(DefenderDefinition unit)
        {
            string key = unit.Id.StartsWith("base:", StringComparison.Ordinal) ? unit.Id.Substring("base:".Length) : unit.Id;
            var card = new Button { name = "unit-" + key };
            card.AddToClassList("unit-card");
            var head = new VisualElement { pickingMode = PickingMode.Ignore };
            head.AddToClassList("row");
            head.Add(Caption("unit-name", $"{T(unit.NameZh, unit.NameEn)}  {unit.Price}"));
            head.Add(Caption("unit-state", ""));
            card.Add(head);
            card.Add(Caption("unit-id", unit.Id));
            card.Add(Caption("unit-stats", Description(unit)));
            return card;

            static Label Caption(string style, string text)
            {
                var label = new Label
                    { enableRichText = false, parseEscapeSequences = false, text = text, pickingMode = PickingMode.Ignore };
                label.AddToClassList(style);
                return label;
            }
        }

        public void Select(int slot)
        {
            if (!Visible || slot < 0 || slot >= game.Map.Network.Sites.Count ||
                actions != game.Actions || !panel.enabledInHierarchy) return;
            if (Inspecting && game.Tutorial.GuardInstanceId is long instance)
            {
                var result = actions.InspectGuard(slot, instance);
                if (result.Issue == PlayerActionIssue.WrongTarget)
                    panel.Q<Label>("choice-help").text = T("请点选标出的决斗员。", "Pick the marked Duelist.");
                processed?.Invoke(result);
            }
            else if (Trading) Choose(actions.SelectSite(slot), slot);
        }

        internal void CancelSelection()
        {
            if (Trading && Selected >= 0 && actions == game.Actions && panel.enabledInHierarchy)
                Choose(actions.CancelSelection(Selected), -1);
        }

        private void Choose(PlayerActionResult result, int slot)
        {
            if (result.Source != game.Actions) return;
            if (result.Accepted)
            {
                buttons.CancelGestures();
                Selected = slot;
                lost = false;
                Preview = null;
                Refresh(game);
            }
            processed?.Invoke(result);
        }

        public void ClearPreview() => Preview = null;

        // Never let a pending card release buy a replacement for a casualty.
        public void Lost(int slot)
        {
            if (slot != Selected) return;
            buttons.CancelGestures();
            lost = true;
            Selected = -1;
            Preview = null;
        }

        // The camera stays fixed throughout the trial unless the window changes size.
        // Keep the numbered buttons on the near rim of their respective sockets.
        internal void ProjectSites(BoardView board)
        {
            if (!Visible) return;
            var size = board.ViewSize;
            if (size == screen) return;
            screen = size;
            var offset = new Vector2(.39f, .25f) * board.PixelsPerTile;
            int count = game.Map.Network.Sites.Count;
            if (game.Tutorial?.Plan != null && offset.magnitude < 21)
                offset = offset.normalized * 21;
            for (int i = 0; i < count; i++)
            {
                var point = board.ScreenPoint(i);
                centers[i] = board.PanelPoint(panel.panel, point);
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
                var bounds = new Rect(Mathf.Round(at.x) - 12, Mathf.Round(at.y) - 12, 24, 24);
                pinBounds[i] = clear ? bounds : default;
                pins[i].style.left = bounds.x;
                pins[i].style.top = bounds.y;
            }
        }

        internal bool CoversSite(Rect label)
        {
            for (int i = 0; i < game.Map.Network.Sites.Count; i++)
            {
                if (label.Overlaps(new Rect(centers[i] - Vector2.one * 18, Vector2.one * 36))) return true;
                if (label.Overlaps(pinBounds[i])) return true;
            }
            return false;
        }

        public void Refresh(Battle battle, bool rebind = false)
        {
            balance.text = T("现款", "Funds") + $"  {battle.Balance} / {BattleEconomy.BalanceCap}";
            if (!rebind && actions == battle.Actions && !Visible) return;
            if (rebind || actions != battle.Actions)
            {
                game = battle;
                actions = battle.Actions;
                buttons.CancelGestures();
                BindSites();
                lost = false;
                // Retire old click targets before binding the new battle's immutable roster.
                foreach (var card in cards.Values) card.SetEnabled(false);
                options.Clear();
                cards.Clear();
                if (Visible)
                    foreach (var terrain in new[] { SiteKind.Ground, SiteKind.Platform })
                        foreach (var unit in game.AllowedDefenders(terrain)) AddCard(unit);
                screen = Vector2Int.zero;
                foreach (var pin in pins) pin.style.display = DisplayStyle.None;
                Selected = Visible && game.Map.Network.Sites.Count > 0 ? 0 : -1;
                Preview = null;
                panel.scrollOffset = Vector2.zero;
            }
            if (!Trading || paused != game.IsPaused || phase != game.State) Preview = null;
            paused = game.IsPaused;
            phase = game.State;
            if (!Trading)
            {
                Selected = -1;
                if (game.Tutorial != null) panel.scrollOffset = Vector2.zero;
            }
            panel.style.display = Visible ? DisplayStyle.Flex : DisplayStyle.None;
            cancel.SetEnabled(Trading && Selected >= 0);
            cancel.style.display = Visible ? DisplayStyle.Flex : DisplayStyle.None;
            var sites = game.Map.Network?.Sites;
            int count = sites?.Count ?? 0;
            panel.Q<Label>("loadout-count").text = Visible ? $"{game.DeploymentOrder.Count} / {count}" : "";
            int target = TutorialPanel.Target(game);
            for (int i = 0; i < slots.Length; i++)
            {
                bool filled = i < count && game.UnitAt(i) != null;
                slots[i].style.display = i < count ? DisplayStyle.Flex : DisplayStyle.None;
                bool selectable = (Trading || Inspecting) && i < count;
                slots[i].SetEnabled(selectable);
                pins[i].SetEnabled(selectable);
                slots[i].EnableInClassList("lesson-target", i == target);
                pins[i].EnableInClassList("lesson-target", i == target);
                pins[i].EnableInClassList("current", i == Selected);
                pins[i].EnableInClassList("filled", filled);
                slots[i].EnableInClassList("current", i == Selected);
                slots[i].EnableInClassList("filled", filled);
                slots[i][0].MarkDirtyRepaint();
            }
            var help = panel.Q<Label>("choice-help");
            var title = panel.Q<Label>("selected-slot");
            var allowed = Selected < 0 ? Array.Empty<Defender>() : game.AllowedDefenders(sites[Selected].Kind);
            var deployed = game.DeploymentAt(Selected);
            RefreshTrades(allowed, deployed);
            help.EnableInClassList("lesson-details", game.Tutorial?.Step == TutorialStep.Summary);
            if (Inspecting)
            {
                title.text = T("战后查看", "Inspect defender");
                help.text = T("点地图、战场编号或上方站位，查看决斗员。", "Click the map, a map number or a site above to inspect.");
                return;
            }
            if (game.Tutorial?.Step == TutorialStep.Summary && game.Tutorial.Guard is TutorialGuardInfo guard)
            {
                title.text = T($"决斗员   ·   实例 #{guard.InstanceId}", $"Duelist   ·   Instance #{guard.InstanceId}");
                string blocking = $"{guard.Occupied}/{guard.Capacity}";
                help.text = T($"耐久  {guard.Life}     拦截  {blocking}\n核心耐久  {game.Health}\n\n若在战中撤回，可返还 {guard.RunningRefund}。\n战斗已结束，无法撤回。",
                    $"Life  {guard.Life}     Blocking  {blocking}\nCore health  {game.Health}\n\nIn-battle refund: {guard.RunningRefund}.\nBattle over. Cannot withdraw.");
                return;
            }
            if (!Visible)
            {
                title.text = help.text = "";
                return;
            }
            help.text = !Trading ? T("战斗结束，无法调整部署。", "Battle over. Trading closed.")
                : T("点地图或编号选位，点卡片部署。", "Pick a site, then a unit.");
            if (Selected < 0)
            {
                title.text = !lost ? "" : Trading ? T("单位阵亡，请重新选位", "Unit lost. Select a site.")
                    : T("该单位已阵亡", "Unit lost.");
                if (Trading && count == 0) help.text = T("本关没有站位。", "No sites on this map.");
                return;
            }

            string kind = sites[Selected].Kind == SiteKind.Ground ? T("地面", "Ground") : T("高台", "Platform");
            if (deployed == null) title.text = $"{kind} {Selected + 1}   /   " + T("空位", "Empty");
            else
            {
                var unit = Definition(deployed.Unit);
                string key = unit.Id.StartsWith("base:", StringComparison.Ordinal) ? "" : "\n" + unit.Id;
                title.text = $"#{Selected + 1}   {T(unit.NameZh, unit.NameEn)}   {deployed.Life}/{deployed.Stats.MaxHealth}{key}";
            }
            if (allowed.Count == 0)
            {
                help.text = HasMatchingSite(game, SiteKind.Ground) || HasMatchingSite(game, SiteKind.Platform)
                    ? T("本关名册中没有适合此地形的单位。请换个站位。", "No units in this roster fit this terrain. Try another site.")
                    : NoMatchingSite;
                return;
            }
            var rules = game.Map.Rules;
            if (game.Tutorial != null)
                help.text = T("教学中仅可按提示部署，不能换防或撤回。", "Follow the tutorial to deploy. No swaps or withdrawals.");
            else if (phase == Phase.Planning && !rules.IsDefault)
                help.text = T($"初始 {rules.InitialBalance} 点 · 战前撤回全额返还。",
                    $"Start with {rules.InitialBalance}. Full refund before battle.");
        }

        private void RefreshTrades(IReadOnlyList<Defender> allowed, Deployment deployed)
        {
            bool hasCards = allowed.Count > 0;
            options.style.display = hasCards ? DisplayStyle.Flex : DisplayStyle.None;
            withdraw.style.display = options.style.display;
            var back = hasCards ? game.QuoteWithdraw(Selected) : default;
            withdraw.SetEnabled(back.Allowed);
            withdraw.text = back.Allowed ? Refund(back.Trade.Value) : T("撤回", "Withdraw");
            foreach (var pair in cards)
            {
                if (allowed.Contains(pair.Key)) continue;
                var card = pair.Value;
                card.style.display = DisplayStyle.None;
                card.SetEnabled(false);
                card.RemoveFromClassList("lesson-target");
                card.RemoveFromClassList("equipped");
                card.RemoveFromClassList("short");
                ((Label)card[0][1]).text = "";
            }
            foreach (var unit in allowed)
            {
                var card = cards[unit];
                card.style.display = DisplayStyle.Flex;
                var quote = game.QuoteDeploy(Selected, unit);
                card.SetEnabled(quote.Allowed);
                card.EnableInClassList("lesson-target", game.Tutorial != null && quote.Allowed);
                card.EnableInClassList("equipped", unit == deployed?.Unit);
                if (unit.BlockCapacity > 0)
                    ((Label)card[2]).text = Description(Definition(unit), unit == deployed?.Unit ? deployed : null);
                card.EnableInClassList("short", quote.Issue == TradeIssue.InsufficientFunds);
                ((Label)card[0][1]).text = !quote.Allowed ? Reason(quote)
                    : deployed == null ? T("部署", "Deploy")
                    : T($"换 {quote.Trade.Value.BalanceDelta:+0;-0;0}", $"Swap {quote.Trade.Value.BalanceDelta:+0;-0;0}");
            }
        }
    }
}
