using System;
using System.Collections.Generic;
using Hxls.Content;
using UnityEngine;
using UnityEngine.UIElements;
using static Hxls.Player.PlayerText;
using static Hxls.Player.StudioArt;

namespace Hxls.Player
{
    // One selector follows the active group. The route only filters the choices.
    internal sealed class EnemyPicker
    {
        private readonly VisualElement panel, ground, air;
        private readonly Action<string> select;
        private readonly List<Button> choices = new List<Button>();
        private readonly Label current, rule, vitals, geometry, timing;
        private UnitCatalog catalog;
        private ScrollView extra;

        internal static string Name(EnemyDefinition enemy) => T(enemy.NameZh, enemy.NameEn);

        internal EnemyPicker(VisualElement panel, Action<string> select)
        {
            this.panel = panel;
            this.select = select;
            current = panel.Q<Label>("enemy-current");
            current.enableRichText = current.parseEscapeSequences = false;
            rule = panel.Q<Label>("enemy-rule");
            vitals = panel.Q<Label>("enemy-vitals");
            geometry = panel.Q<Label>("enemy-geometry");
            timing = panel.Q<Label>("enemy-timing");
            ground = panel.Q("enemy-ground");
            air = panel.Q("enemy-air");
            ground.Q<Label>().text = T("地面", "Ground");
            air.Q<Label>().text = T("空中", "Air");
            BuildChoices(UnitCatalog.BuiltIn);
        }

        private static Label Caption(string text) => new Label(text)
            { pickingMode = PickingMode.Ignore, enableRichText = false, parseEscapeSequences = false };

        private static string Speed(UnitStats stats) => $"{stats.MoveSpeed * 100 / UnitStats.NormalSpeed}%";

        private void BuildChoices(UnitCatalog source)
        {
            foreach (var old in choices) old.RemoveFromHierarchy();
            choices.Clear();
            extra?.RemoveFromHierarchy();
            extra = null;
            catalog = source;
            foreach (var enemy in source.Enemies)
            {
                bool builtIn = UnitCatalog.BuiltIn.TryGetEnemy(enemy.Id, out _);
                var button = new Button(() =>
                {
                    if (source == catalog) select(enemy.Id);
                }) { name = "enemy-" + (builtIn ? enemy.Id.Substring("base:".Length) : enemy.Id) };
                choices.Add(button);
                if (!builtIn)
                {
                    if (extra == null)
                    {
                        extra = new ScrollView(ScrollViewMode.Vertical)
                            { name = "pack-enemies", horizontalScrollerVisibility = ScrollerVisibility.Hidden };
                        panel.Insert(panel.IndexOf(air) + 1, extra);
                    }
                    var stats = enemy.Stats;
                    string layer = stats.IsAir ? T("空中", "Air") : T("地面", "Ground");
                    button.AddToClassList("pack-enemy");
                    button.Add(Caption(Name(enemy)));
                    var description = Caption(enemy.Id + "\n" + layer +
                        T($"  ·  耐久 {stats.MaxHealth}  ·  移速 {Speed(stats)}",
                            $"  ·  HP {stats.MaxHealth}  ·  Speed {Speed(stats)}"));
                    description.AddToClassList("pack-detail");
                    button.Add(description);
                    extra.Add(button);
                    continue;
                }
                var icon = new VisualElement { pickingMode = PickingMode.Ignore };
                icon.AddToClassList("enemy-icon");
                icon.generateVisualContent += c => Symbol(c.painter2D, enemy, button.resolvedStyle.color);
                button.Add(icon);
                button.Add(Caption(Name(enemy)));
                (enemy.Stats.IsAir ? air : ground).Add(button);
            }
        }

        internal void Bind(SpawnGroup group, RoadRoute route) => Bind(group, route, UnitCatalog.BuiltIn);

        internal void Bind(SpawnGroup group, RoadRoute route, UnitCatalog source)
        {
            if (source != catalog) BuildChoices(source);
            for (int i = 0; i < choices.Count; i++)
            {
                var option = catalog.Enemies[i];
                var button = choices[i];
                button.SetEnabled(option.Stats.IsAir == route.IsAir);
                bool selected = option == group.Enemy;
                if (selected && !button.ClassListContains("selected") && button.ClassListContains("pack-enemy"))
                    button.schedule.Execute(() => { if (button.ClassListContains("selected")) extra.ScrollTo(button); });
                button.EnableInClassList("selected", selected);
                button[0].MarkDirtyRepaint();
            }
            rule.text = route.IsAir ? T("航线仅限空中单位", "Air units only")
                : T("道路仅限地面单位", "Ground units only");
            bool external = !UnitCatalog.BuiltIn.TryGetEnemy(group.EnemyId, out _);
            panel.EnableInClassList("pack-current", external);
            if (!catalog.TryGetEnemy(group.EnemyId, out var enemy) || group.Enemy != enemy)
            {
                current.text = T("未知敌种", "Unknown enemy") + "\n" + group.EnemyId;
                vitals.text = geometry.text = timing.text = "";
                return;
            }
            var s = enemy.Stats;
            current.text = T("敌种  ·  ", "Enemy  ·  ") + Name(enemy) + (external ? "\n" + enemy.Id : "");
            string speed = Speed(s);
            string radius = Tiles(s.CollisionRadius);
            string attack = s.CanAttack ? T($"攻击 {s.AttackPower}", $"ATK {s.AttackPower}") : T("不攻击", "Unarmed");
            vitals.text = T($"耐久 {s.MaxHealth}     {attack}     移速 {speed}",
                $"HP {s.MaxHealth}     {attack}     Speed {speed}");
            geometry.text = (s.CanAttack ? T("射程 ", "Range ") + Tiles(s.AttackRange) + "   ·   " : "")
                + T("半径 ", "Radius ") + radius;
            if (external)
                geometry.text += "\n" + (enemy.BlockCost == 0 ? T("不可拦截", "Unblockable")
                    : T($"阻挡占用 {enemy.BlockCost}", $"Block cost {enemy.BlockCost}"));
            if (!s.CanAttack && !s.IsAir)
                timing.text = T("地面单位，不发动攻击。", "Ground unit. Does not attack.");
            else if (!s.CanAttack)
                timing.text = T("飞越阻挡，只有远程攻击能命中。", "Flies over blockers. Ranged hits only.");
            else if (s.IsAir)
                timing.text = T($"间隔 {s.AttackIntervalTicks} 帧   ·   仅前摇 {s.WindupTicks} 帧停飞",
                    $"Interval {s.AttackIntervalTicks} t   ·   Hovers for {s.WindupTicks} t windup");
            else
                timing.text = T($"间隔 {s.AttackIntervalTicks} 帧   ·   前摇 {s.WindupTicks} 帧",
                    $"Interval {s.AttackIntervalTicks} ticks   ·   Windup {s.WindupTicks} ticks");
        }

        private static string Tiles(int units) => $"{units / (float)MapPosition.Scale:0.##}" + T(" 格", " tiles");

        private static void Symbol(Painter2D p, EnemyDefinition enemy, Color color)
        {
            Vector2 V(float x, float y) => new Vector2(x, y);
            if (enemy == EnemyCatalog.Raider)
            {
                Line(p, color, 2, V(3, 5), V(9, 9), V(15, 5));
                Line(p, color, 2, V(3, 10), V(9, 14), V(15, 10));
            }
            else if (enemy == EnemyCatalog.Brute)
            {
                Polygon(p, color, V(2, 4), V(9, 2), V(16, 4), V(15, 11), V(9, 16), V(3, 11));
                Line(p, Ink, 2, V(6, 8), V(12, 8));
            }
            else if (enemy == EnemyCatalog.Glider)
            {
                Line(p, color, 2, V(1, 6), V(6, 7), V(9, 11), V(12, 7), V(17, 6));
                Line(p, color, 2, V(9, 11), V(9, 14));
            }
            else if (enemy == EnemyCatalog.Striker)
                Polygon(p, color, V(9, 1), V(17, 14), V(11, 12), V(9, 17), V(7, 12), V(1, 14));
        }
    }
}
