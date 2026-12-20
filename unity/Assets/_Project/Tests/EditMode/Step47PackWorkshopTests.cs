using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Hxls.Content;
using Hxls.Editor;
using Hxls.Packs;
using Hxls.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using static Hxls.Player.PlayerText;

namespace Hxls.Tests
{
    public sealed class Step47PackWorkshopTests
    {
        private static readonly FieldInfo Chinese = typeof(PlayerText).GetField("chinese",
            BindingFlags.Static | BindingFlags.NonPublic);
        private bool original;
        private GameObject host;
        private PanelSettings panel;
        private RenderTexture texture;
        private VisualElement root;
        private StageStudio studio;
        private StageDraft Draft => studio.Editor.Current;
        private SpawnGroup Group => Draft.Plan.Waves[0].Groups[0];
        private string folder;

        [SetUp]
        public void Setup()
        {
            original = (bool)Chinese.GetValue(null);
            folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../Temp", "roster-" + System.Guid.NewGuid().ToString("N")));
        }

        [TearDown]
        public void TearDown()
        {
            Chinese.SetValue(null, original);
            Object.DestroyImmediate(host);
            Object.DestroyImmediate(panel);
            Object.DestroyImmediate(texture);
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }

        private static UnitCatalog Samples()
        {
            var packs = new InstalledPacks(Path.GetFullPath(Path.Combine(Application.dataPath, "../../content/step47/packs")));
            Assert.IsEmpty(packs.Issues);
            Assert.AreEqual(2, packs.Catalog.Packages.Count);
            return packs.Catalog;
        }

        private void Open(UnitCatalog catalog, int width, bool chinese)
        {
            Chinese.SetValue(null, chinese);
            host = new GameObject("Pack workshop") { hideFlags = HideFlags.HideAndDontSave };
            panel = Object.Instantiate(AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/_Project/UI/Panel.asset"));
            panel.targetTexture = texture = new RenderTexture(width, width * 5 / 8, 24);
            var document = host.AddComponent<UIDocument>();
            document.panelSettings = panel;
            document.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/_Project/UI/Hud.uxml");
            document.rootVisualElement.Q("battle").style.display = DisplayStyle.None;
            root = document.rootVisualElement.Q("studio");
            StageDraft Map(string path) => StageDraft.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(path).text);
            var mixed = Map("Packages/com.hxls.examples/crosswind.json").WithCatalog(catalog);
            var library = new DraftLibrary(folder, Path.Combine(folder, "game"));
            studio = new StageStudio(root, Map(ProjectBuild.StageAsset), Map(ProjectBuild.TwinwakeAsset), mixed,
                library, null, _ => Assert.Fail("Editing must not start a match"));
            studio.Show();
            Tap("home-edit");
            Assert.AreSame(catalog, Draft.Catalog);
            Assert.AreEqual(width, root.worldBound.width, 1);
            Assert.AreEqual(texture.height, root.worldBound.height, 1);
        }

        private void Layout()
        {
            root.panel.Pick(Vector2.zero);
            root.panel.Pick(Vector2.zero);
        }

        private static void Fits(VisualElement child, VisualElement parent)
        {
            var bounds = child.worldBound;
            var outer = parent.worldBound;
            string detail = $"{child.name} {bounds} in {parent.name} {outer}";
            Assert.IsTrue(outer.Contains(bounds.min + Vector2.one), detail);
            Assert.IsTrue(outer.Contains(bounds.max - Vector2.one), detail);
        }

        private VisualElement Reach(string name)
        {
            Layout();
            var target = root.Q(name);
            Assert.IsNotNull(target, name);
            Assert.IsTrue(target.enabledInHierarchy, name);
            for (var item = target; item.GetFirstAncestorOfType<ScrollView>() is ScrollView scroll; item = scroll)
            {
                scroll.ScrollTo(item);
                Layout();
                Fits(target, scroll.contentViewport);
            }
            Fits(target, root);
            var at = target.worldBound.center;
            var hit = root.panel.Pick(at);
            Assert.IsTrue(hit == target || target.Contains(hit), $"{name} at {at} picked {hit?.name}");
            return hit;
        }

        private void Tap(string name)
        {
            var hit = Reach(name);
            var at = root.Q(name).worldBound.center;
            Event Mouse(EventType type) => new Event { type = type, mousePosition = at, button = 0, clickCount = 1 };
            using (var move = PointerMoveEvent.GetPooled(Mouse(EventType.MouseMove))) hit.SendEvent(move);
            using (var down = PointerDownEvent.GetPooled(Mouse(EventType.MouseDown))) hit.SendEvent(down);
            using (var up = PointerUpEvent.GetPooled(Mouse(EventType.MouseUp))) hit.SendEvent(up);
            Layout();
        }

        [TestCase(960, true)]
        [TestCase(1440, false)]
        public void SelectBothTerrainTypesAlongsideTheBuiltInGuardAndRestoreDefaults(int width, bool chinese)
        {
            var catalog = Samples();
            Open(catalog, width, chinese);
            var initial = Draft;
            Tap("stage-rules");
            Assert.IsTrue(initial.Rules.IsDefault);
            foreach (var unit in catalog.Defenders.Where(d => d.Id.StartsWith("jetty:")))
            {
                var toggle = root.Q<Toggle>("allow-" + unit.Id);
                Assert.IsFalse(toggle.value);
                StringAssert.Contains(T(unit.NameZh, unit.NameEn), toggle.text);
                StringAssert.Contains(unit.Id, toggle.text);
                StringAssert.Contains(unit.Price.ToString(), toggle.text);
                var column = toggle.GetFirstAncestorOfType<ScrollView>().parent;
                Assert.AreEqual(unit.Terrain == SiteKind.Ground ? T("地面", "Ground") : T("高台", "Platform"),
                    column.Q<Label>().text);
                Tap(toggle.name);
                Assert.IsTrue(toggle.value);
            }
            Assert.IsTrue(root.Q<Toggle>("allow-guard").value);
            Tap("allow-snare");
            Tap("allow-watch");
            Tap("rules-apply");
            var chosen = Draft;
            CollectionAssert.AreEqual(new[] { "base:guard", "base:beacon", "jetty:guard", "jetty:lamp" }, chosen.Rules.DefenderIds);
            Assert.IsFalse(chosen.Rules.IsDefault);
            Assert.AreSame(catalog, chosen.Catalog);
            Tap("undo");
            Assert.AreSame(initial, Draft);
            Tap("redo");
            Assert.AreSame(chosen, Draft);
            Tap("stage-rules");
            Tap("allow-guard");
            Assert.IsTrue(root.Q<Toggle>("allow-jetty:guard").value);
            Tap("cancel");
            Assert.AreSame(chosen, Draft);
            Tap("stage-rules");
            Tap("rules-default");
            Assert.AreSame(StageRules.Default, Draft.Rules);
            Tap("undo");
            Assert.AreSame(chosen, Draft);
            Tap("redo");
            Tap("stage-rules");
            Assert.IsFalse(root.Q<Toggle>("allow-jetty:guard").value);
            Assert.IsFalse(root.Q<Toggle>("allow-jetty:lamp").value);
        }

        private void VerifyEnemy(EnemyDefinition enemy)
        {
            Assert.AreSame(enemy, Group.Enemy);
            var name = T(enemy.NameZh, enemy.NameEn);
            var selected = root.Q("enemy-picker").Query<Button>(className: "selected").ToList().Single();
            Assert.AreEqual("enemy-" + enemy.Id, selected.name);
            Assert.AreEqual(name, selected.Q<Label>().text);
            var current = root.Q<Label>("enemy-current");
            StringAssert.Contains(name, current.text);
            StringAssert.Contains(enemy.Id, current.text);
            var stats = enemy.Stats;
            var vitals = root.Q<Label>("enemy-vitals").text;
            StringAssert.Contains(T($"耐久 {stats.MaxHealth}", $"HP {stats.MaxHealth}"), vitals);
            StringAssert.Contains($"{stats.MoveSpeed * 100 / UnitStats.NormalSpeed}%", vitals);
            StringAssert.Contains(name, root.Q("spawn-lanes").Q<Label>(className: "time-name").text);
            Fits(current, root.Q("enemy-picker"));
            Assert.LessOrEqual(current.worldBound.yMax, root.Q("enemy-rule").worldBound.yMin + 1);
        }

        [TestCase(960, false)]
        [TestCase(1440, true)]
        public void SwitchVariantsRoutesAndDraftsWithoutReusingOldChoices(int width, bool chinese)
        {
            var catalog = Samples();
            Open(catalog, width, chinese);
            var light = catalog.Enemies.Single(e => e.Id == "shoal:guard");
            var heavy = catalog.Enemies.Single(e => e.Id == "shoal:iron");
            Assert.AreEqual(light.GroupId, heavy.GroupId);
            Tap("edit-plan");
            Tap("plan-waves");
            Assert.IsFalse(root.Q("enemy-glider").enabledSelf);
            foreach (var variant in new[] { light, heavy })
            {
                var option = root.Q<Button>("enemy-" + variant.Id);
                StringAssert.Contains(variant.Id, option.Q<Label>(className: "pack-detail").text);
                Tap(option.name);
                VerifyEnemy(variant);
            }
            var before = Draft;
            Tap("undo");
            VerifyEnemy(light);
            Tap("redo");
            Assert.AreSame(before, Draft);
            VerifyEnemy(heavy);
            Tap("path-next");
            Assert.AreSame(EnemyCatalog.Glider, Group.Enemy);
            Assert.IsFalse(root.Q("enemy-" + light.Id).enabledSelf);
            Assert.IsFalse(root.Q("enemy-" + heavy.Id).enabledSelf);
            Assert.IsTrue(root.Q("enemy-striker").enabledSelf);
            Tap("undo");
            Assert.AreSame(before, Draft);
            VerifyEnemy(heavy);

            var old = root.Q("enemy-" + light.Id);
            Tap("twinwake");
            Tap("discard");
            Assert.AreSame(UnitCatalog.BuiltIn, Draft.Catalog);
            Tap("stage-rules");
            Assert.IsNull(root.Q("allow-jetty:guard"));
            Tap("cancel");
            Tap("edit-plan");
            Tap("plan-waves");
            Assert.IsNull(old.panel);
            Assert.IsNull(root.Q("pack-enemies"));
            Tap("enemy-brute");
            Assert.AreSame(EnemyCatalog.Brute, Group.Enemy);
        }

        private static PackText LargePack(int index)
        {
            var id = new string('w', 22) + index.ToString("00");
            string Unit(int n, bool defender)
            {
                string key = new string('m', 23) + n;
                string name = "<b>" + new string('W', 23) + "</b>\\\\n";
                string extra = defender ? "\"role\":\"duelist\",\"price\":123,\"holdTicks\":0"
                    : $"\"groupId\":\"{id}:shared\"";
                return $"{{\"id\":\"{id}:{key}\",\"nameEn\":\"{name}\",\"nameZh\":\"{name}\",{extra}," +
                    $"\"stats\":{{\"health\":10,\"power\":1,\"range\":0,\"radius\":10,\"speed\":{(defender ? 0 : 80)}," +
                    $"\"interval\":15,\"windup\":1,\"air\":{(n == 6 ? "true" : "false")}}}}}";
            }
            string defenders = string.Join(",", Enumerable.Range(0, 4).Select(n => Unit(n, true)));
            string enemies = string.Join(",", Enumerable.Range(4, 4).Select(n => Unit(n, false)));
            string json = $"{{\"id\":\"{id}\",\"formatVersion\":1,\"version\":1,\"dependencies\":[]," +
                $"\"defenders\":[{defenders}],\"enemies\":[{enemies}]}}";
            using var sha = SHA256.Create();
            var hash = System.BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(json))).Replace("-", "").ToLowerInvariant();
            return new PackText(id, json, hash);
        }

        private static void PlainAndWrapped(Label label, VisualElement control)
        {
            Fits(label, control);
            Assert.IsFalse(label.enableRichText || label.parseEscapeSequences || label.isElided, label.text);
            var measured = label.MeasureTextSize(label.text, label.contentRect.width, VisualElement.MeasureMode.AtMost,
                0, VisualElement.MeasureMode.Undefined);
            Assert.LessOrEqual(measured.y, label.contentRect.height + 1, label.text);
            Assert.LessOrEqual(measured.x, label.contentRect.width + 1, label.text);
        }

        [TestCase(960, true)]
        [TestCase(960, false)]
        public void ScrollToLastOfSixteenPacksAndShowPlainTextWithFullIds(int width, bool chinese)
        {
            var catalog = UnitCatalog.Load(Enumerable.Range(0, 16).Select(LargePack), out var issues);
            Assert.IsEmpty(issues);
            var defender = catalog.Defenders.Last();
            var enemy = catalog.Enemies.Last();
            Assert.AreEqual(49, defender.Id.Length);
            Assert.AreEqual(49, enemy.Id.Length);
            Open(catalog, width, chinese);
            Tap("stage-rules");
            var toggle = root.Q<Toggle>("allow-" + defender.Id);
            Tap(toggle.name);
            Assert.Greater(toggle.GetFirstAncestorOfType<ScrollView>().scrollOffset.y, 0);
            StringAssert.Contains(defender.Id, toggle.text);
            StringAssert.Contains(defender.NameEn, toggle.text);
            PlainAndWrapped(toggle.Q<Label>(), toggle);
            Tap("rules-apply");
            Assert.IsTrue(Draft.Rules.Allows(defender.Id));
            Tap("stage-rules");
            Reach(toggle.name);
            Assert.IsTrue(root.Q<Toggle>(toggle.name).value);
            Tap("cancel");
            Tap("edit-plan");
            Tap("plan-waves");
            var option = root.Q<Button>("enemy-" + enemy.Id);
            Tap(option.name);
            VerifyEnemy(enemy);
            Assert.Greater(option.GetFirstAncestorOfType<ScrollView>().scrollOffset.y, 0);
            foreach (var label in option.Query<Label>().ToList()) PlainAndWrapped(label, option);
            PlainAndWrapped(root.Q<Label>("enemy-current"), root.Q("enemy-picker"));
            var flight = catalog.Enemies.Last(e => e.Stats.IsAir);
            Assert.IsFalse(root.Q("enemy-" + flight.Id).enabledSelf);
            Tap("path-next");
            Tap("enemy-" + flight.Id);
            VerifyEnemy(flight);
            Reach("pattern-scatter");
        }

        [Test]
        public void UnknownExternalDefinitionCannotMasqueradeAsABuiltInEnemy()
        {
            var catalog = Samples();
            var draft = StageDraft.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>("Packages/com.hxls.examples/crosswind.json").text);
            var editor = new DraftEditor(draft.WithCatalog(catalog));
            Assert.AreEqual(PlanIssue.None, editor.SetGroupEnemy(0, 0, "shoal:guard"));
            var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/_Project/UI/Hud.uxml").CloneTree();
            var picker = new EnemyPicker(tree.Q("enemy-picker"), _ => Assert.Fail("Binding must not edit"));
            var route = draft.Plan.Routes[0];
            var group = editor.Current.Plan.Waves[0].Groups[0];
            picker.Bind(group, route, catalog);
            picker.Bind(group, route, UnitCatalog.BuiltIn);
            var text = tree.Q<Label>("enemy-current").text;
            StringAssert.Contains(group.EnemyId, text);
            StringAssert.Contains(T("未知敌种", "Unknown enemy"), text);
            Assert.IsEmpty(tree.Q<Label>("enemy-vitals").text);
            Assert.IsNull(tree.Q("enemy-picker").Q<Button>(className: "selected"));
        }
    }
}
