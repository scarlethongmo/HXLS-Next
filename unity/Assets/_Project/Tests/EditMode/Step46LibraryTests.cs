using System.Linq;
using System.Reflection;
using Hxls.Content;
using Hxls.Player;
using Hxls.Simulation;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using static Hxls.Player.PlayerText;

namespace Hxls.Tests
{
    public sealed class Step46LibraryTests
    {
        private static readonly FieldInfo Chinese = typeof(PlayerText).GetField("chinese",
            BindingFlags.Static | BindingFlags.NonPublic);
        private bool original;
        private GameObject host;
        private PanelSettings settings;
        private RenderTexture texture;
        private VisualElement root;
        private int closed;

        [SetUp]
        public void Setup()
        {
            original = (bool)Chinese.GetValue(null);
            closed = 0;
        }

        [TearDown]
        public void TearDown()
        {
            Chinese.SetValue(null, original);
            Object.DestroyImmediate(host);
            Object.DestroyImmediate(settings);
            Object.DestroyImmediate(texture);
        }

        private void Open(bool chinese, int width)
        {
            Chinese.SetValue(null, chinese);
            host = new GameObject("Unit library") { hideFlags = HideFlags.HideAndDontSave };
            settings = Object.Instantiate(AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/_Project/UI/Panel.asset"));
            texture = new RenderTexture(width, width * 5 / 8, 0);
            settings.targetTexture = texture;
            var document = host.AddComponent<UIDocument>();
            document.panelSettings = settings;
            root = document.rootVisualElement;
            root.AddToClassList("studio");
            foreach (string sheet in new[] { "Hud", "Studio", "Catalog", "Plan" })
                root.styleSheets.Add(AssetDatabase.LoadAssetAtPath<StyleSheet>("Assets/_Project/UI/" + sheet + ".uss"));
            new UnitLibraryPanel(root, () => { closed++; root.Clear(); });
            Layout();
            Assert.AreEqual(width, root.worldBound.width, 1);
            Assert.AreEqual(texture.height, root.worldBound.height, 1);
            Assert.AreEqual(chinese ? "单位图鉴" : "Unit library", Caption("title"));
        }

        private void Layout()
        {
            root.panel.Pick(Vector2.zero);
            root.panel.Pick(Vector2.zero);
        }

        private Button Control(string key) => root.Q<Button>("ul46-" + key);
        private string Caption(string key) => root.Q<Label>(className: "ul46-" + key).text;
        private string Field(string key) => root.Q<Label>("ul46-" + key).text;

        private void Click(string key)
        {
            Layout();
            var button = Control(key);
            Assert.IsNotNull(button, key);
            Assert.IsTrue(button.enabledInHierarchy, key);
            var point = button.worldBound.center;
            Assert.IsTrue(root.worldBound.Contains(point), $"{key} at {point}");
            Assert.AreSame(button, root.panel.Pick(point), $"{key} at {point}");
            Event Mouse(EventType type) => new Event { type = type, mousePosition = point, button = 0, clickCount = 1 };
            using (var move = PointerMoveEvent.GetPooled(Mouse(EventType.MouseMove))) button.SendEvent(move);
            using (var down = PointerDownEvent.GetPooled(Mouse(EventType.MouseDown))) button.SendEvent(down);
            using (var up = PointerUpEvent.GetPooled(Mouse(EventType.MouseUp))) button.SendEvent(up);
            Layout();
            if (key != "close") Assert.IsTrue(button.ClassListContains("ul46-active"), key);
        }

        private void Entries(params string[] ids)
        {
            var list = root.Q<ScrollView>("ul46-list");
            CollectionAssert.AreEqual(ids, list.Children().Select(row => row.userData));
            var selected = list.Children().Single(row => row.ClassListContains("ul46-active"));
            Assert.AreEqual(selected.userData, Caption("id"));
            Assert.AreEqual(ids.Length, list.Query(className: "ul46-icon").ToList().Count);
        }

        private void CheckCard(string id, string name, UnitStats stats, string targets)
        {
            Click("entry-" + id);
            Assert.AreEqual(name, Caption("headline"));
            Assert.AreEqual(id, Caption("id"));
            Assert.AreEqual(targets, Caption("targets"));
            Assert.AreEqual(stats.MaxHealth + T(" 点", " HP"), Field("health"));
            Assert.AreEqual(stats.AttackPower + T(" 点", " DMG"), Field("power"));
            string Tiles(int value) => $"{(float)value / MapPosition.Scale:0.##}" + T(" 格", " tiles");
            Assert.AreEqual(Tiles(stats.CollisionRadius), Field("radius"));
            if (stats.CanAttack)
            {
                Assert.AreEqual(Tiles(stats.AttackRange) + (stats.AttackRange == 0 ? T("（接触）", " (contact)") : ""),
                    Field("range"));
                Assert.AreEqual(stats.AttackIntervalTicks + T(" 帧", " ticks"), Field("interval"));
                Assert.AreEqual(stats.WindupTicks + T(" 帧", " ticks"), Field("windup"));
            }
            else
            {
                Assert.AreEqual(T("无（不攻击）", "None (unarmed)"), Caption("targets"));
                foreach (string key in new[] { "range", "interval", "windup" })
                    Assert.AreEqual(T("不适用", "N/A"), Field(key));
            }

            var card = root.Q<ScrollView>("ul46-card");
            var bounds = card.contentViewport.worldBound;
            Assert.Greater(bounds.width, texture.width / 2);
            Assert.Greater(card.Q(className: "ul46-portrait").worldBound.width, 0);
            foreach (var label in card.Query<Label>().ToList())
            {
                var rect = label.worldBound;
                Assert.Greater(rect.height, 0, label.text);
                Assert.GreaterOrEqual(rect.xMin, bounds.xMin - 1, label.text);
                Assert.LessOrEqual(rect.xMax, bounds.xMax + 1, label.text);
                Assert.LessOrEqual(rect.yMax, bounds.yMax + 1, label.text);
            }
            var cells = card.Query(className: "ul46-field").ToList();
            Assert.AreEqual(9, cells.Count);
            for (int i = 0; i < cells.Count; i++)
            {
                Assert.AreEqual(cells[i / 3 * 3].worldBound.y, cells[i].worldBound.y, 1);
                for (int j = 0; j < i; j++)
                    Assert.IsFalse(cells[i].worldBound.Overlaps(cells[j].worldBound), id);
            }
        }

        [Test]
        public void LongTextScrollsIndependentlyAndResetsOnSelection()
        {
            Open(false, 960);
            var card = root.Q<ScrollView>("ul46-card");
            var note = card.Q<Label>(className: "ul46-note");
            note.text = string.Join(" ", Enumerable.Repeat(note.text, 40));
            Layout();
            Assert.Greater(note.worldBound.height, card.contentViewport.worldBound.height);
            Assert.LessOrEqual(note.worldBound.xMax, card.contentViewport.worldBound.xMax + 1);
            card.scrollOffset = new Vector2(0, 100);
            Layout();
            Assert.Greater(card.scrollOffset.y, 0);
            Click("entry-" + Roster.Guard.Id);
            Assert.AreEqual(Roster.Guard.Id, Caption("id"));
            Assert.AreEqual(0, card.scrollOffset.y);
            Click("close");
            Assert.AreEqual(1, closed);
        }

        [TestCase(true, 960)]
        [TestCase(false, 960)]
        [TestCase(true, 1440)]
        [TestCase(false, 1440)]
        public void BrowseBothCatalogs(bool chinese, int width)
        {
            Open(chinese, width);
            var ground = Roster.For(SiteKind.Ground);
            var platform = Roster.For(SiteKind.Platform);
            var defenders = ground.Concat(platform).ToArray();
            Entries(defenders.Select(unit => unit.Id).ToArray());
            Assert.AreEqual(T("高台", "Platform"), Control("other").text);
            foreach (var unit in defenders)
            {
                string name = unit == Roster.Snare ? T("迟滞陷阱", "Snare") : unit == Roster.Guard ? T("决斗员", "Duelist")
                    : unit == Roster.Beacon ? T("信标塔", "Beacon") : T("瞭望塔", "Watchtower");
                string targets = !unit.CanHit(false) ? T("无（不攻击）", "None (unarmed)")
                    : unit.CanHit(true) ? T("地面和空中敌人", "Ground and air enemies")
                    : T("拦住的地面敌人", "Blocked ground enemy");
                CheckCard(unit.Id, name, unit.Stats, targets);
                Assert.AreEqual(unit.Terrain == SiteKind.Ground ? T("地面", "Ground") : T("高台", "Platform"),
                    Field("terrain"));
                Assert.IsTrue(BattleEconomy.TryGetPrice(unit.Id, out int cost));
                Assert.AreEqual(cost + T(" 点", " funds"), Field("cost"));
                Assert.AreEqual(unit == Roster.Snare ? T($"1 人 · {unit.HoldTicks} 帧", $"1 foe · {unit.HoldTicks} ticks")
                    : unit == Roster.Guard ? T("1 人 · 决斗", "1 foe · duel") : T("不拦截", "None"), Field("block"));
                Assert.IsNull(root.Q("ul46-speed"));
            }
            Click("other");
            Entries(platform.Select(unit => unit.Id).ToArray());
            Assert.AreEqual(platform.Last().Id, Caption("id"));
            Click("ground");
            Entries(ground.Select(unit => unit.Id).ToArray());
            Assert.AreEqual(ground.First().Id, Caption("id"));

            Click("enemies");
            var enemies = EnemyCatalog.All;
            Entries(enemies.Select(enemy => enemy.Id).ToArray());
            Assert.AreEqual(T("空中", "Air"), Control("other").text);
            foreach (var enemy in enemies)
            {
                var stats = enemy.Stats;
                string targets = !stats.CanAttack ? T("无（不攻击）", "None (unarmed)")
                    : stats.IsAir ? T("射程内最近的守方", "Nearest defender in range") : T("拦住自己的守方", "Own blocker");
                CheckCard(enemy.Id, EnemyPicker.Name(enemy), stats, targets);
                Assert.AreEqual(stats.IsAir ? T("空中", "Air") : T("地面", "Ground"), Field("movement"));
                Assert.AreEqual(stats.IsAir ? T("否", "No") : T("是", "Yes"), Field("blockable"));
                Assert.AreEqual($"{100f * stats.MoveSpeed / UnitStats.NormalSpeed:0.##}%", Field("speed"));
                Assert.IsNull(root.Q("ul46-cost"));
            }
            Click("ground");
            Entries(enemies.Where(enemy => !enemy.Stats.IsAir).Select(enemy => enemy.Id).ToArray());
            Click("other");
            Entries(enemies.Where(enemy => enemy.Stats.IsAir).Select(enemy => enemy.Id).ToArray());
            Click("all");
            Entries(enemies.Select(enemy => enemy.Id).ToArray());
            Click("defenders");
            Entries(defenders.Select(unit => unit.Id).ToArray());
            Assert.AreEqual(0, closed);
            Click("close");
            Assert.AreEqual(1, closed);
            Assert.IsNull(root.Q(className: "ul46-panel"));
        }
    }
}
