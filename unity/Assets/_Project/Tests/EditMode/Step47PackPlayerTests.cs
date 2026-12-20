using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Hxls.Content;
using Hxls.Editor;
using Hxls.Packs;
using Hxls.Player;
using Hxls.Simulation;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using static Hxls.Player.PlayerText;

namespace Hxls.Tests
{
    public sealed class Step47PackPlayerTests
    {
        private static readonly FieldInfo Chinese = typeof(PlayerText).GetField("chinese",
            BindingFlags.Static | BindingFlags.NonPublic);
        private bool original;
        private GameObject host;
        private PanelSettings settings;
        private RenderTexture texture;
        private VisualElement root;

        [SetUp]
        public void Setup() => original = (bool)Chinese.GetValue(null);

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
            host = new GameObject("Pack player") { hideFlags = HideFlags.HideAndDontSave };
            settings = Object.Instantiate(AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/_Project/UI/Panel.asset"));
            texture = new RenderTexture(width, width * 5 / 8, 0);
            settings.targetTexture = texture;
            var document = host.AddComponent<UIDocument>();
            document.panelSettings = settings;
            document.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/_Project/UI/Hud.uxml");
            root = document.rootVisualElement;
            Layout();
            Assert.AreEqual(width, root.worldBound.width, 1);
            Assert.AreEqual(texture.height, root.worldBound.height, 1);
        }

        private static UnitCatalog Samples()
        {
            var installed = new InstalledPacks(Path.GetFullPath(Path.Combine(Application.dataPath,
                "..", "..", "content", "step47", "packs")));
            Assert.IsEmpty(installed.Issues);
            CollectionAssert.AreEqual(new[] { "jetty", "shoal" }, installed.Catalog.Packages.Select(p => p.Id));
            return installed.Catalog;
        }

        private static StageDraft Map(string asset, UnitCatalog catalog) =>
            StageDraft.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(asset).text).WithCatalog(catalog);

        private TidewayPlayer BattleHud(StageDraft draft)
        {
            var player = host.AddComponent<TidewayPlayer>();
            player.InitializeHud(root.Q("battle"));
            player.Attach(new Battle(new Stage(draft)));
            Layout();
            return player;
        }

        private void Library(UnitCatalog catalog)
        {
            root.Q("battle").style.display = DisplayStyle.None;
            var studio = root.Q("studio");
            studio.Clear();
            studio.style.display = DisplayStyle.Flex;
            new UnitLibraryPanel(studio, () => studio.style.display = DisplayStyle.None, catalog);
            Layout();
        }

        private void Layout()
        {
            root.panel.Pick(Vector2.zero);
            root.panel.Pick(Vector2.zero);
        }

        private void Scroll(ScrollView scroll, VisualElement target)
        {
            Layout();
            scroll.ScrollTo(target);
            Layout();
            var view = scroll.contentViewport.worldBound;
            Assert.IsTrue(view.Contains(target.worldBound.center), $"{target.name} at {target.worldBound} in {view}");
            Assert.LessOrEqual(target.worldBound.yMax, view.yMax + 1, target.name);
        }

        private void Tap(string name)
        {
            Layout();
            var button = root.Q<Button>(name);
            Assert.IsNotNull(button, name);
            Assert.IsTrue(button.enabledInHierarchy, name);
            var point = button.worldBound.center;
            Assert.AreSame(button, root.panel.Pick(point), $"{name} at {point}");
            Event Mouse(EventType type) => new Event { type = type, mousePosition = point, button = 0, clickCount = 1 };
            using (var move = PointerMoveEvent.GetPooled(Mouse(EventType.MouseMove))) button.SendEvent(move);
            using (var down = PointerDownEvent.GetPooled(Mouse(EventType.MouseDown))) button.SendEvent(down);
            using (var up = PointerUpEvent.GetPooled(Mouse(EventType.MouseUp))) button.SendEvent(up);
            Layout();
        }

        private static void Plain(Label label, string expected)
        {
            Assert.IsFalse(label.enableRichText || label.parseEscapeSequences, expected);
            StringAssert.Contains(expected, label.text);
            Assert.IsFalse(label.isElided, expected);
        }

        private ScrollView List => root.Q<ScrollView>("ul46-list");
        private ScrollView Card => root.Q<ScrollView>("ul46-card");
        private string Field(string key) => Card.Q<Label>("ul46-" + key).text;

        private void Entry(string id, string name, UnitStats stats)
        {
            var row = List.Q<Button>("ul46-entry-" + id);
            Scroll(List, row);
            Plain(row.Q<Label>(className: "ul46-name"), name);
            Plain(row.Q<Label>(className: "ul46-key"), id);
            Tap(row.name);
            Assert.AreEqual(id, List.Children().Single(e => e.ClassListContains("ul46-active")).userData);
            Plain(Card.Q<Label>(className: "ul46-headline"), name);
            Assert.AreEqual(id, Card.Q<Label>(className: "ul46-id").text);
            Assert.AreEqual(stats.MaxHealth + T(" 点", " HP"), Field("health"));
            Assert.AreEqual(stats.AttackPower + T(" 点", " DMG"), Field("power"));
            Assert.Greater(Card.Q(className: "ul46-portrait").worldBound.width, 0);
            Assert.IsTrue(Card.contentViewport.worldBound.Contains(Card.Q(className: "ul46-id").worldBound.center));
        }

        [TestCase(true, 960)]
        [TestCase(false, 1440)]
        public void LibrarySelectsQualifiedUnitsAndKeepsVariantsSeparate(bool chinese, int width)
        {
            Open(chinese, width);
            var catalog = Samples();
            Library(catalog);
            CollectionAssert.AreEqual(catalog.Defenders.Select(d => d.Id), List.Children().Select(row => row.userData));
            foreach (string id in new[] { "base:guard", "jetty:guard", "jetty:lamp" })
            {
                Assert.IsTrue(catalog.TryGetDefender(id, out var unit));
                Entry(id, T(unit.NameZh, unit.NameEn), unit.Stats);
                Assert.AreEqual(unit.Price + T(" 点", " funds"), Field("cost"));
                Assert.AreEqual(unit.Terrain == SiteKind.Ground ? T("地面", "Ground") : T("高台", "Platform"), Field("terrain"));
                Assert.AreEqual(unit.Stats.AttackIntervalTicks + T(" 帧", " ticks"), Field("interval"));
            }
            Tap("ul46-other");
            Assert.AreEqual("jetty:lamp", Card.Q<Label>(className: "ul46-id").text);
            Tap("ul46-ground");
            CollectionAssert.AreEqual(catalog.Defenders.Where(d => d.Terrain == SiteKind.Ground).Select(d => d.Id),
                List.Children().Select(row => row.userData));
            Tap("ul46-enemies");
            CollectionAssert.AreEqual(catalog.Enemies.Select(d => d.Id), List.Children().Select(row => row.userData));
            foreach (string id in new[] { "shoal:guard", "shoal:iron" })
            {
                Assert.IsTrue(catalog.TryGetEnemy(id, out var unit));
                Entry(id, T(unit.NameZh, unit.NameEn), unit.Stats);
                Plain(Card.Q<Label>(className: "ul46-group"), unit.GroupId);
                Assert.AreEqual($"{unit.Stats.MoveSpeed * 100m / UnitStats.NormalSpeed:0.##}%", Field("speed"));
                Assert.IsNull(Card.Q("ul46-cost"));
            }
            Tap("ul46-other");
            CollectionAssert.AreEqual(catalog.Enemies.Where(d => d.Stats.IsAir).Select(d => d.Id),
                List.Children().Select(row => row.userData));
            Tap("ul46-all");
            Assert.AreEqual(catalog.Enemies.Count, List.childCount);
            Tap("ul46-close");
            Assert.AreEqual(DisplayStyle.None, root.Q("studio").resolvedStyle.display);
        }

        [TestCase(true, 960)]
        [TestCase(false, 1440)]
        public void IntelFollowsEditedGroupsAndRefreshesTheSameEntrance(bool chinese, int width)
        {
            Open(chinese, width);
            var catalog = Samples();
            var editor = new DraftEditor(Map(ProjectBuild.BellportAsset, catalog));
            editor.SketchSettings(editor.Current.Title, editor.Current.TravelTicks, StageDraft.MaxHealth);
            Assert.AreEqual(PlanIssue.None, editor.SetGroupEnemy(0, 0, "shoal:guard"));
            Assert.AreEqual(PlanIssue.None, editor.SetGroupEnemy(0, 1, "shoal:iron"));
            Assert.AreEqual(PlanIssue.None, editor.SetGroupEnemy(1, 0, "shoal:iron"));
            var player = BattleHud(editor.Current);
            var battle = player.ActiveBattle;
            int views = 0;
            player.ActionProcessed += result => { if (result.Kind == PlayerActionKind.ViewIntel) views++; };
            Tap("start");
            Tap("intel-open");
            Check(0, "shoal:guard");
            Check(1, "shoal:iron");
            var all = root.Q("intel-all").worldBound.center;
            Tap("intel-entry-1");
            Assert.IsNull(root.Q("intel-group-0"));
            Check(1, "shoal:iron");
            Assert.LessOrEqual(Vector2.Distance(all, root.Q("intel-all").worldBound.center), 1);
            Tap("intel-entry-0");
            Assert.IsNull(root.Q("intel-group-1"));
            Check(0, "shoal:guard");
            int before = views;
            for (int tick = 0; tick < 2000 && battle.WaveIndex == 0; tick++) player.Advance(1);
            Layout();
            Assert.AreEqual(1, battle.WaveIndex);
            Assert.AreEqual(before, views);
            Assert.IsTrue(root.Q("intel-entry-0").ClassListContains("current"));
            Assert.IsNull(root.Q("intel-group-1"));
            Check(0, "shoal:iron");
            Tap("intel-close");
            Assert.AreEqual(DisplayStyle.None, root.Q("intel-panel").resolvedStyle.display);

            void Check(int index, string id)
            {
                Assert.IsTrue(catalog.TryGetEnemy(id, out var enemy));
                var group = battle.Map.Network.Waves[battle.WaveIndex].Groups[index];
                Assert.AreSame(enemy, group.Enemy);
                var row = root.Q<Label>("intel-group-" + index);
                Plain(row, T(enemy.NameZh, enemy.NameEn) + " × " + group.Count);
                StringAssert.Contains(id, row.text);
                StringAssert.Contains(T("生命 ", "HP ") + enemy.Stats.MaxHealth, row.text);
                StringAssert.Contains($"{enemy.Stats.MoveSpeed * 100m / UnitStats.NormalSpeed:0.##}%", row.text);
            }
        }

        [TestCase(true, 960)]
        [TestCase(false, 1440)]
        public void OldMapUsesItsOwnAllowedRosterAndQuotedPurchase(bool chinese, int width)
        {
            Open(chinese, width);
            var catalog = Samples();
            var player = BattleHud(Map(ProjectBuild.TidegateAsset, catalog));
            var battle = player.ActiveBattle;
            Assert.AreSame(catalog, battle.Map.Catalog);
            var units = battle.AllowedDefenders(SiteKind.Ground).Concat(battle.AllowedDefenders(SiteKind.Platform));
            CollectionAssert.AreEqual(StageRules.Default.DefenderIds, units.Select(u => u.Id));
            CollectionAssert.AreEqual(units.Select(u => u.Id),
                root.Query<Label>(className: "unit-id").ToList().Select(l => l.text));
            Assert.IsNull(root.Q("unit-jetty:guard"));
            Assert.IsNull(root.Q("unit-jetty:lamp"));
            Assert.IsTrue(catalog.TryGetDefender(Roster.Guard.Id, out var guard));
            var button = root.Q<Button>("unit-guard");
            var quote = battle.QuoteDeploy(0, Roster.Guard);
            Assert.IsTrue(quote.Allowed);
            Assert.AreEqual(guard.Price, quote.Trade.Value.NewPrice);
            Plain(button.Q<Label>(className: "unit-name"), $"{T(guard.NameZh, guard.NameEn)}  {guard.Price}");
            int initial = battle.Balance;
            Tap("unit-guard");
            Assert.AreSame(Roster.Guard, battle.UnitAt(0));
            Assert.AreEqual(initial + quote.Trade.Value.BalanceDelta, battle.Balance);
            Plain(root.Q<Label>("selected-slot"), T(guard.NameZh, guard.NameEn));
            Assert.IsFalse(button.enabledSelf);
            Tap("withdraw");
            Assert.AreEqual(initial, battle.Balance);
            Assert.IsNull(battle.UnitAt(0));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void NarrowFullDockKeepsDefaultCardsAndWithdrawalReachable(bool chinese)
        {
            Open(chinese, 960);
            var editor = new DraftEditor(Map(ProjectBuild.TidegateAsset, Samples()));
            foreach (int x in new[] { 150, 250, 350, 550, 650, 750 })
                Assert.AreEqual(RouteIssue.None, editor.PlaceGroundOnRoad(0, x, 250, false));
            var battle = BattleHud(editor.Current).ActiveBattle;
            Assert.AreEqual(RoadNetwork.MaxSites, battle.Map.Network.Sites.Count);
            Tap("slot-7");
            Tap("unit-guard");
            Assert.AreSame(Roster.Guard, battle.UnitAt(7));
            var dock = root.Q<ScrollView>("loadout");
            Assert.LessOrEqual(root.Q("withdraw").worldBound.yMax, dock.contentViewport.worldBound.yMax + 1);
            Tap("withdraw");
            Tap("slot-1");
            Tap("unit-watch");
            Assert.AreSame(Roster.Watch, battle.UnitAt(1));
            Assert.AreEqual(0, dock.scrollOffset.y);
            Tap("withdraw");
            Assert.IsEmpty(battle.DeploymentOrder);
        }

        private static UnitCatalog Mechanics()
        {
            const string source = @"{'formatVersion':2,'id':'dock','version':1,'dependencies':[],
                'defenders':[
                    {'id':'dock:wall','nameZh':'泊岸卫','nameEn':'Pier guard','role':'duelist','price':90,'holdTicks':0,
                    'blockCapacity':5,'blockRange':135,'areaRadius':0,
                    'stats':{'health':20,'power':1,'range':0,'radius':20,'speed':0,'interval':30,'windup':3,'air':false}},
                    {'id':'dock:bell','nameZh':'潮声塔','nameEn':'Bell tower','role':'tower','price':130,'holdTicks':0,
                    'blockCapacity':0,'blockRange':0,'areaRadius':125,
                    'stats':{'health':8,'power':1,'range':260,'radius':20,'speed':0,'interval':25,'windup':5,'air':false}}],
                'enemies':[
                    {'id':'dock:heavy','groupId':'dock:boats','nameZh':'重舟','nameEn':'Barge','blockCost':2,
                    'stats':{'health':15,'power':0,'range':0,'radius':20,'speed':100,'interval':0,'windup':0,'air':false}},
                    {'id':'dock:slip','groupId':'dock:boats','nameZh':'轻舟','nameEn':'Skiff','blockCost':0,
                    'stats':{'health':5,'power':0,'range':0,'radius':10,'speed':100,'interval':0,'windup':0,'air':false}}]}";
            string json = source.Replace('\'', '"');
            using var sha = SHA256.Create();
            string digest = string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(json)).Select(b => b.ToString("x2")));
            var catalog = UnitCatalog.Load(new[] { new PackText("dock", json, digest) }, out var issues);
            Assert.IsEmpty(issues);
            return catalog;
        }

        [TestCase(true)]
        [TestCase(false)]
        public void NarrowLibraryDistinguishesWeightRangeAndFixedArea(bool chinese)
        {
            Open(chinese, 960);
            var catalog = Mechanics();
            Library(catalog);
            void ShowUnit(string id)
            {
                string key = "ul46-entry-dock:" + id;
                Scroll(List, List.Q<Button>(key));
                Tap(key);
            }
            void Rule(string text)
            {
                var rule = Card.Q<Label>("ul48-rule");
                Plain(rule, text);
                Assert.LessOrEqual(rule.worldBound.xMax, Card.contentViewport.worldBound.xMax + 1);
            }
            ShowUnit("wall");
            StringAssert.Contains("5", Field("block"));
            Rule(T("阻挡范围 1.35 格", "Block range 1.35 tiles"));
            ShowUnit("bell");
            Rule(T("半径 1.25 格", "Radius 1.25 tiles"));
            StringAssert.Contains(T("重选", "at impact"), Card.Q<Label>(className: "ul46-targets").text);
            Tap("ul46-enemies");
            ShowUnit("heavy");
            Assert.AreEqual(T("是", "Yes"), Field("blockable"));
            Rule(T("阻挡占用 2", "Block cost 2"));
            ShowUnit("slip");
            Assert.AreEqual(T("地面", "Ground"), Field("movement"));
            Assert.AreEqual(T("否", "No"), Field("blockable"));
            Rule(T("不可拦截", "Cannot be stopped"));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void NarrowDockShowsActualHeldCountAndSpentCapacity(bool chinese)
        {
            Open(chinese, 960);
            var editor = new DraftEditor(Map(ProjectBuild.TidegateAsset, Mechanics()));
            Assert.AreEqual(StageRuleIssue.None, editor.SetRules(400, new[] { "dock:wall", "dock:bell" }));
            Assert.AreEqual(PlanIssue.None, editor.SetGroup(0, 0, 0, 2, 2, 0));
            Assert.AreEqual(PlanIssue.None, editor.SetGroupEnemy(0, 0, "dock:heavy"));
            var player = BattleHud(editor.Current);
            Label Description(string id) => root.Q("unit-dock:" + id).Q<Label>(className: "unit-stats");
            Tap("slot-1");
            Plain(Description("bell"), T("半径 1.25 格", "Radius 1.25 tiles"));
            Plain(Description("bell"), T("重选", "at impact"));
            Tap("slot-0");
            Plain(Description("wall"), T("阻挡容量 5", "Capacity 5"));
            Tap("unit-dock:wall");
            var wall = player.ActiveBattle.DeploymentAt(0);
            Tap("start");
            Tap("intel-open");
            Plain(root.Q<Label>("intel-group-0"), T("阻挡占用 2", "Block cost 2"));
            Tap("intel-close");
            for (int i = 0; i < 200 && wall.Occupants.Count < 2; i++) player.Advance(1);
            Layout();
            Assert.AreEqual(2, wall.Occupants.Count);
            Assert.AreEqual(4, wall.BlockUsed);
            Plain(Description("wall"), T("已挡 2 人", "Held 2"));
            Plain(Description("wall"), "4/5");
            Plain(Description("wall"), "1.35");
        }

        private static UnitCatalog LongCatalog()
        {
            // Full-length keys, equal 32-scalar names, markup and a literal backslash-n.
            const string template = @"{'formatVersion':1,'id':'PACK','version':1,'dependencies':[],
                'defenders':[{'id':'PACK:DEF','nameZh':'NAME','nameEn':'NAME','role':'trap','price':2145,'holdTicks':75,
                'stats':{'health':17,'power':0,'range':0,'radius':10,'speed':0,'interval':0,'windup':0,'air':false}}],
                'enemies':[{'id':'PACK:FOE','groupId':'PACK:boats','nameZh':'NAME','nameEn':'NAME',
                'stats':{'health':27,'power':0,'range':0,'radius':17,'speed':65,'interval':0,'windup':0,'air':false}}]}";
            var packs = new List<PackText>();
            using var sha = SHA256.Create();
            for (int i = 0; i < 16; i++)
            {
                string key = new string('w', 22) + i.ToString("00");
                string json = template.Replace('\'', '"').Replace("PACK", key)
                    .Replace("DEF", new string('m', 24)).Replace("FOE", new string('w', 24))
                    .Replace("NAME", @"<b><x>\\n" + new string('W', 20) + "</b>");
                string digest = string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(json)).Select(b => b.ToString("x2")));
                packs.Add(new PackText(key, json, digest));
            }
            var catalog = UnitCatalog.Load(packs, out var issues);
            Assert.IsEmpty(issues);
            return catalog;
        }

        [Test]
        public void LongLiteralNamesAndIdsReachLastLibraryEntryAndIntelGroup()
        {
            Open(false, 960);
            var catalog = LongCatalog();
            var defender = catalog.Defenders.Last();
            var enemy = catalog.Enemies.Last();
            var editor = new DraftEditor(Map(ProjectBuild.BellportAsset, catalog));
            for (int i = 0; i < editor.Current.Plan.Waves[0].Groups.Count; i++)
                Assert.AreEqual(PlanIssue.None, editor.SetGroupEnemy(0, i, enemy.Id));
            BattleHud(editor.Current);
            Tap("intel-open");
            var last = root.Q("intel-groups").Children().Cast<Label>().Last();
            Scroll(root.Q<ScrollView>("intel-scroll"), last);
            Plain(last, enemy.NameEn);
            StringAssert.Contains(enemy.Id, last.text);
            Tap("intel-close");
            Library(catalog);
            Entry(defender.Id, defender.NameEn, defender.Stats);
            Assert.Greater(List.scrollOffset.y, 0);
            StringAssert.Contains(defender.HoldTicks.ToString(), Field("block"));
            Assert.AreEqual(defender.Price + " funds", Field("cost"));
            Tap("ul46-enemies");
            Entry(enemy.Id, enemy.NameEn, enemy.Stats);
            Assert.Greater(List.scrollOffset.y, 0);
            foreach (var label in Card.Query<Label>().ToList())
                Assert.LessOrEqual(label.worldBound.xMax, Card.contentViewport.worldBound.xMax + 1, label.text);
            Scroll(Card, Card.Q<Label>(className: "ul46-note"));
            Tap("ul46-close");
        }

        [Test]
        public void UnboundCardLayoutUsesFullIdentityAndLeavesStateRoom()
        {
            Open(false, 960);
            // Exercise the standalone presentation with real definitions, without binding a trade.
            var dock = root.Q<ScrollView>("loadout");
            dock.style.display = DisplayStyle.Flex;
            var options = dock.Q("unit-options");
            Assert.IsTrue(Samples().TryGetDefender("jetty:guard", out var jetty));
            options.Add(LoadoutPanel.CreateCard(jetty));
            Assert.IsNotNull(options.Q("unit-jetty:guard"));
            Assert.IsNull(options.Q("unit-guard"));
            var catalog = LongCatalog();
            foreach (var unit in catalog.Defenders) options.Add(LoadoutPanel.CreateCard(unit));
            var final = catalog.Defenders.Last();
            var card = options.Q<Button>("unit-" + final.Id);
            var state = card.Q<Label>(className: "unit-state");
            state.text = "Short " + final.Price;
            Scroll(dock, card);
            Assert.Greater(dock.scrollOffset.y, 0);
            var name = card.Q<Label>(className: "unit-name");
            Plain(name, final.NameEn + "  " + final.Price);
            var key = card.Q<Label>(className: "unit-id");
            Plain(key, final.Id);
            Assert.Greater(name.worldBound.height, state.worldBound.height * 2);
            Assert.Greater(key.worldBound.height, state.worldBound.height);
            Assert.IsFalse(name.worldBound.Overlaps(state.worldBound));
            Assert.IsFalse(name.worldBound.Overlaps(key.worldBound));
            Assert.AreSame(card, root.panel.Pick(card.worldBound.center));
            foreach (var label in card.Query<Label>().ToList())
            {
                Assert.Greater(label.worldBound.height, 0, label.text);
                Assert.LessOrEqual(label.worldBound.xMax, card.worldBound.xMax + 1, label.text);
                Assert.LessOrEqual(label.worldBound.yMax, card.worldBound.yMax + 1, label.text);
            }
        }
    }
}
