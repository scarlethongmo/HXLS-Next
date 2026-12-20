using System;
using Hxls.Content;
using UnityEngine;
using UnityEngine.UIElements;
using static Hxls.Player.PlayerText;
using static Hxls.Player.StudioArt;

namespace Hxls.Player
{
    internal sealed class UnitLibraryPanel
    {
        private readonly UnitCatalog catalog;
        private readonly VisualElement root = Box("panel");
        private readonly ScrollView list = new ScrollView(), card = new ScrollView();
        private readonly Button defenders, enemies, all, ground, other;
        private readonly Label count;
        private Button selected;
        private bool hostile;

        public UnitLibraryPanel(VisualElement host, Action close) : this(host, close, UnitCatalog.BuiltIn) { }

        public UnitLibraryPanel(VisualElement host, Action close, UnitCatalog catalog)
        {
            this.catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            host.Add(root);
            var bar = Box("bar");
            root.Add(bar);
            bar.Add(Text("title", T("单位图鉴", "Unit library")));
            defenders = Choice("defenders", T("守方", "Defenders"), () => Browse(false));
            enemies = Choice("enemies", T("敌人", "Enemies"), () => Browse(true));
            bar.Add(defenders);
            bar.Add(enemies);
            bar.Add(Box("divider"));
            all = Choice("all", T("全部", "All"), () => Filter(null));
            ground = Choice("ground", T("地面", "Ground"), () => Filter(true));
            other = Choice("other", "", () => Filter(false));
            bar.Add(all);
            bar.Add(ground);
            bar.Add(other);
            bar.Add(Box("space"));
            bar.Add(Choice("close", T("关闭", "Close"), close));

            var body = Box("body");
            root.Add(body);
            var index = Box("index");
            body.Add(index);
            count = Text("count", "");
            index.Add(count);
            list.name = "ul46-list";
            index.Add(list);
            card.name = "ul46-card";
            card.AddToClassList("ul46-card");
            body.Add(card);
            Browse(false);
        }

        private static VisualElement Box(string kind)
        {
            var box = new VisualElement();
            box.AddToClassList("ul46-" + kind);
            return box;
        }

        private static Label Text(string kind, string value)
        {
            var label = new Label
                { enableRichText = false, parseEscapeSequences = false, text = value, pickingMode = PickingMode.Ignore };
            label.AddToClassList("ul46-" + kind);
            return label;
        }

        private static Button Choice(string key, string caption, Action action)
        {
            var button = new Button(action) { name = "ul46-" + key, text = caption };
            button.AddToClassList("ul46-choice");
            return button;
        }

        private void Browse(bool showEnemies)
        {
            hostile = showEnemies;
            root.EnableInClassList("ul46-hostile", hostile);
            defenders.EnableInClassList("ul46-active", !hostile);
            enemies.EnableInClassList("ul46-active", hostile);
            other.text = hostile ? T("空中", "Air") : T("高台", "Platform");
            Filter(null);
        }

        private void Filter(bool? onGround)
        {
            all.EnableInClassList("ul46-active", onGround == null);
            ground.EnableInClassList("ul46-active", onGround == true);
            other.EnableInClassList("ul46-active", onGround == false);
            var previous = selected?.userData;
            Action initial = null;
            selected = null;
            list.Clear();
            card.Clear();
            list.scrollOffset = Vector2.zero;
            if (hostile)
            {
                foreach (var enemy in catalog.Enemies)
                    if (onGround == null || onGround == !enemy.Stats.IsAir)
                        Entry(enemy.Id, T(enemy.NameZh, enemy.NameEn), enemy.Stats, null, enemy);
            }
            else
            {
                foreach (var unit in catalog.Defenders)
                    if (onGround == null || onGround == (unit.Terrain == SiteKind.Ground))
                        Entry(unit.Id, T(unit.NameZh, unit.NameEn), unit.Stats, unit);
            }
            initial?.Invoke();
            if (selected != null && Equals(selected.userData, previous))
            {
                var retained = selected;
                retained.schedule.Execute(() => { if (selected == retained) list.ScrollTo(retained); });
            }
            int total = list.childCount;
            count.text = T($"共 {total} 个单位", total == 1 ? "1 unit" : $"{total} units");
            if (total == 0) card.Add(Text("note", T("没有匹配的单位", "No matching units")));

            void Entry(string id, string name, UnitStats stats, DefenderDefinition unit, EnemyDefinition enemy = null)
            {
                var button = new Button { name = "ul46-entry-" + id, userData = id };
                button.AddToClassList("ul46-entry");
                button.Add(Icon(id, false));
                var caption = Box("caption");
                caption.pickingMode = PickingMode.Ignore;
                caption.Add(Text("name", name));
                string kind = unit != null ? unit.Terrain == SiteKind.Ground ? T("地面", "Ground") : T("高台", "Platform")
                    : stats.IsAir ? T("空中", "Air") : T("地面", "Ground");
                caption.Add(Text("muted", kind));
                caption.Add(Text("key", id));
                button.Add(caption);
                list.Add(button);
                button.clicked += Select;
                if (initial == null || Equals(previous, id)) initial = Select;

                void Select()
                {
                    if (!list.Contains(button) || selected == button) return;
                    selected?.RemoveFromClassList("ul46-active");
                    selected = button;
                    selected.AddToClassList("ul46-active");
                    Show(id, name, kind, stats, unit, enemy);
                }
            }
        }

        private static string Targets(UnitStats stats, DefenderDefinition unit, EnemyDefinition enemy)
        {
            if (!stats.CanAttack) return T("无（不攻击）", "None (unarmed)");
            if (unit == null)
                return stats.IsAir ? T("射程内最近的守方", "Nearest defender in range")
                    : enemy.BlockCost == 0 ? T("无法被拦截，没有近战目标", "No blocker to engage")
                    : T("拦住自己的守方", "Own blocker");
            if (unit.AreaRadius > 0) return T("生效时重选圈内全部地面与空中敌人", "All ground and air enemies inside at impact");
            if (unit.BlockCapacity > 1) return T("每次攻击一名被拦截的敌人", "One blocked enemy per strike");
            return unit.Kind == DefenderKind.Tower ? T("地面和空中敌人", "Ground and air enemies")
                : T("拦住的地面敌人", "Blocked ground enemy");
        }

        private static string Ticks(int ticks) => ticks + T(" 帧", ticks == 1 ? " tick" : " ticks");
        private static string Tiles(int value) => (value / (decimal)MapPosition.Scale).ToString("0.##") +
            T(" 格", value == MapPosition.Scale ? " tile" : " tiles");

        private void Show(string id, string name, string kind, UnitStats stats, DefenderDefinition unit, EnemyDefinition enemy)
        {
            card.Clear();
            card.scrollOffset = Vector2.zero;
            var header = Box("header");
            card.Add(header);
            header.Add(Icon(id, true));
            var identity = Box("caption");
            header.Add(identity);
            identity.Add(Text("headline", name));
            identity.Add(Text("id", id));
            if (enemy != null && !id.StartsWith("base:", StringComparison.Ordinal))
                identity.Add(Text("group", T("展示组  ·  ", "Group  ·  ") + enemy.GroupId));
            var grid = Box("grid");
            card.Add(grid);
            string na = T("不适用", "N/A");
            Field("health", T("生命", "Health"), stats.MaxHealth + T(" 点", " HP"));
            Field("power", T("攻击力", "Attack power"), stats.AttackPower + T(" 点", " DMG"));
            Field("radius", T("碰撞半径", "Collision radius"), Tiles(stats.CollisionRadius));
            Field("range", T("攻击范围", "Range"), !stats.CanAttack ? na : Tiles(stats.AttackRange)
                + (stats.AttackRange == 0 ? T("（接触）", " (contact)") : ""));
            Field("interval", T("攻击间隔", "Interval"), stats.CanAttack ? Ticks(stats.AttackIntervalTicks) : na);
            Field("windup", T("攻击前摇", "Windup"), stats.CanAttack ? Ticks(stats.WindupTicks) : na);
            string rule = null;
            if (unit != null)
            {
                Field("terrain", T("部署位置", "Deployment"), kind);
                Field("cost", T("部署费用", "Cost"), unit.Price + T(" 点", " funds"));
                string capacity = T($"容量 {unit.BlockCapacity}", $"Capacity {unit.BlockCapacity}");
                string limit = unit.BlockCapacity == 1 ? T("1 人", "1 foe") : capacity;
                Field("block", T("拦截", "Blocking"), unit.Kind switch
                {
                    DefenderKind.Trap => limit + " · " + Ticks(unit.HoldTicks),
                    DefenderKind.Duelist => limit + T(" · 决斗", " · duel"),
                    DefenderKind.Tower => T("不拦截", "None"),
                    _ => T("未知", "Unknown")
                });
                if (unit.BlockCapacity > 0)
                    rule = capacity + "  ·  " + (unit.BlockRange == 0
                        ? T("仅在道路拦截点接敌。", "Intercepts at the road stop only.")
                        : T($"阻挡范围 {Tiles(unit.BlockRange)}，另加敌人半径。", $"Block range {Tiles(unit.BlockRange)} plus enemy radius."));
                else if (unit.AreaRadius > 0)
                    rule = T($"起手固定落点，半径 {Tiles(unit.AreaRadius)}。敌人中心在圈内或边界即命中。",
                        $"Aim locks at windup. Radius {Tiles(unit.AreaRadius)}. Enemy centers on the edge count.");
            }
            else
            {
                Field("movement", T("通行方式", "Movement"), kind);
                Field("speed", T("相对移速", "Base speed"), $"{stats.MoveSpeed * 100m / UnitStats.NormalSpeed:0.##}%");
                Field("blockable", T("可被拦截", "Blockable"), enemy.BlockCost == 0 ? T("否", "No") : T("是", "Yes"));
                rule = enemy.BlockCost == 0 ? T("阻挡占用 0  ·  不可拦截。", "Block cost 0  ·  Cannot be stopped.")
                    : T($"阻挡占用 {enemy.BlockCost}  ·  剩余容量不足时通过。", $"Block cost {enemy.BlockCost}  ·  Passes if too little capacity remains.");
            }

            var target = Box("target");
            card.Add(target);
            target.Add(Text("muted", T("攻击目标", "Targets")));
            target.Add(Text("targets", Targets(stats, unit, enemy)));
            var timing = T($"每秒 {UnitStats.TicksPerSecond} 帧。攻击间隔从起手算起，已包含前摇。",
                $"{UnitStats.TicksPerSecond} ticks per second. The interval between attack starts includes windup.");
            var note = Text("note", rule == null ? timing : rule + "\n" + timing);
            note.name = "ul48-rule";
            card.Add(note);

            void Field(string key, string title, string value)
            {
                var cell = Box("field");
                cell.Add(Text("muted", title));
                var label = Text("value", value);
                label.name = "ul46-" + key;
                cell.Add(label);
                grid.Add(cell);
            }
        }

        private static VisualElement Icon(string id, bool large)
        {
            var icon = Box(large ? "portrait" : "icon");
            icon.pickingMode = PickingMode.Ignore;
            icon.generateVisualContent += context =>
            {
                var p = context.painter2D;
                float scale = icon.contentRect.width / 40;
                Vector2 V(float x, float y) => new Vector2(x, y) * scale;
                void Stroke(Color color, params Vector2[] path) => Line(p, color, 3 * scale, path);
                if (id == "base:snare")
                {
                    Stroke(Mint, V(5, 10), V(5, 25), V(20, 34), V(35, 25), V(35, 10));
                    Stroke(Mint, V(5, 10), V(12, 17), V(5, 22));
                    Stroke(Mint, V(35, 10), V(28, 17), V(35, 22));
                    Dot(p, Gold, V(20, 20), 4 * scale);
                }
                else if (id == "base:guard")
                {
                    Polygon(p, Mint, V(6, 9), V(20, 5), V(34, 9), V(31, 26), V(20, 36), V(9, 26));
                    Polygon(p, Ink, V(20, 10), V(25, 22), V(20, 30), V(15, 22));
                }
                else if (id == "base:beacon")
                {
                    Polygon(p, Mint, V(11, 34), V(20, 14), V(29, 34));
                    Stroke(Gold, V(5, 8), V(12, 12), V(5, 16));
                    Stroke(Gold, V(35, 8), V(28, 12), V(35, 16));
                    Dot(p, Gold, V(20, 11), 4 * scale);
                }
                else if (id == "base:watch")
                {
                    Polygon(p, Mint, V(4, 12), V(20, 4), V(36, 12), V(28, 21), V(12, 21));
                    Dot(p, Ink, V(20, 13), 5 * scale);
                    Dot(p, Gold, V(20, 13), 2 * scale);
                    Stroke(Mint, V(12, 34), V(16, 21), V(24, 21), V(28, 34));
                }
                else if (id == EnemyCatalog.Raider.Id)
                {
                    Stroke(Coral, V(6, 8), V(20, 17), V(34, 8));
                    Polygon(p, Coral, V(6, 17), V(20, 25), V(34, 17), V(20, 35));
                }
                else if (id == EnemyCatalog.Brute.Id)
                {
                    Polygon(p, Coral, V(4, 12), V(12, 5), V(28, 5), V(36, 12), V(32, 32), V(8, 32));
                    Stroke(Ink, V(10, 15), V(20, 19), V(30, 15));
                    Stroke(Ink, V(16, 26), V(24, 26));
                }
                else if (id == EnemyCatalog.Glider.Id)
                {
                    Polygon(p, FlightBlue, V(2, 9), V(16, 13), V(20, 20), V(24, 13), V(38, 9),
                        V(30, 21), V(20, 26), V(10, 21));
                    Stroke(FlightBlue, V(20, 25), V(20, 32));
                }
                else if (id == EnemyCatalog.Striker.Id)
                {
                    Polygon(p, FlightBlue, V(20, 3), V(36, 31), V(20, 24), V(4, 31));
                    Stroke(Ink, V(20, 14), V(20, 20));
                    Stroke(Coral, V(20, 28), V(20, 35));
                }
                else
                {
                    Stroke(Gold, V(20, 4), V(36, 20), V(20, 36), V(4, 20), V(20, 4));
                    Dot(p, Gold, V(20, 20), 4 * scale);
                }
            };
            return icon;
        }
    }
}
