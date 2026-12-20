using System.IO;
using System.Linq;
using Hxls.Content;
using Hxls.Editor;
using Hxls.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hxls.Tests
{
    public sealed class Step41StudioTests
    {
        private GameObject host;
        private PanelSettings panel;
        private VisualElement root;
        private StageStudio studio;
        private Stage trial;
        private string folder;
        private DraftLibrary library;
        private DraftEditor Editor => studio.Editor;
        private TextField Balance => root.Q<TextField>("initial-balance");
        private Toggle Unit(string id) => root.Q<Toggle>("allow-" + id);
        private string Error => root.Q<Label>("rules-error").text;

        [SetUp]
        public void Setup()
        {
            folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../Temp", "rules-" + System.Guid.NewGuid().ToString("N")));
            library = new DraftLibrary(folder, Path.Combine(folder, "game"));
            trial = null;
            // A runtime panel dispatches submit and change events even under -nographics.
            host = new GameObject("Studio test") { hideFlags = HideFlags.HideAndDontSave };
            host.SetActive(false);
            panel = Object.Instantiate(AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/_Project/UI/Panel.asset"));
            var document = host.AddComponent<UIDocument>();
            document.panelSettings = panel;
            document.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/_Project/UI/Hud.uxml");
            host.SetActive(true);
            root = document.rootVisualElement.Q("studio");
            Assert.IsNotNull(root.panel);
            StageDraft Map(string path) => StageDraft.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(path).text);
            studio = new StageStudio(root, Map(ProjectBuild.StageAsset), Map(ProjectBuild.TwinwakeAsset),
                Map(ProjectBuild.PrismAsset), library, null, map => trial = map);
            studio.Show();
        }

        [TearDown]
        public void TearDown()
        {
            if (host != null) Object.DestroyImmediate(host);
            if (panel != null) Object.DestroyImmediate(panel);
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }

        private void Click(string name)
        {
            var button = root.Q<Button>(name);
            Assert.IsNotNull(button, name);
            Assert.IsTrue(button.enabledInHierarchy, name);
            button.Focus();
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }

        private void Blank()
        {
            Click("home-new");
            Click("road-mode");
            Click("create");
            Assert.IsFalse(Editor.Current.IsPlayable);
            Assert.IsTrue(Editor.Current.Sketch.AutomaticPlan);
        }

        private void SetPair()
        {
            Click("stage-rules");
            Balance.value = "210";
            Unit("snare").value = Unit("watch").value = false;
            Click("rules-apply");
            Assert.IsNull(Balance);
            Assert.AreEqual(210, Editor.Current.Rules.InitialBalance);
            CollectionAssert.AreEqual(new[] { "base:guard", "base:beacon" }, Editor.Current.Rules.DefenderIds);
        }

        [Test]
        public void BlankRulesAndDefaultsEachTakeOneUndoAndRefreshIsSilent()
        {
            Blank();
            var original = Editor.Current;
            SetPair();
            var pair = Editor.Current;
            Assert.AreSame(original.Sketch, pair.Sketch);
            Click("undo");
            Assert.AreSame(original, Editor.Current);
            Assert.IsFalse(Editor.CanUndo);
            Assert.IsFalse(Editor.Dirty);
            Click("redo");
            Assert.AreSame(pair, Editor.Current);

            int changes = 0;
            root.RegisterCallback<ChangeEvent<bool>>(_ => changes++);
            root.RegisterCallback<ChangeEvent<string>>(_ => changes++);
            studio.Show();
            StringAssert.Contains("210", root.Q<Button>("stage-rules").text);
            Click("stage-rules");
            Assert.AreEqual("210", Balance.value);
            Assert.IsFalse(Unit("snare").value);
            Assert.IsTrue(Unit("guard").value);
            Assert.IsTrue(Unit("beacon").value);
            Assert.IsFalse(Unit("watch").value);
            Assert.AreEqual(0, changes);
            Click("rules-apply");
            Assert.AreSame(pair, Editor.Current);
            Click("stage-rules");
            Click("rules-default");
            var restored = Editor.Current;
            Assert.IsTrue(restored.Rules.IsDefault);
            Assert.AreEqual(original.ToJson(), restored.ToJson());
            Click("undo");
            Assert.AreSame(pair, Editor.Current);
            Click("redo");
            Assert.AreSame(restored, Editor.Current);
        }

        [Test]
        public void LastChoiceAndBadBalancesProtectTheCheckpointAndRedo()
        {
            Blank();
            SetPair();
            Click("undo");
            var original = Editor.Current;
            Click("stage-rules");
            foreach (string id in new[] { "snare", "watch", "beacon", "guard" }) Unit(id).value = false;
            Assert.IsTrue(Unit("guard").value);
            StringAssert.Contains(PlayerText.T("至少", "at least"), Error);
            foreach (string invalid in new[] { "", "-1", "1.5", "2401", "99999999999", "abc" })
            {
                Balance.value = invalid;
                Click("rules-apply");
                Assert.AreEqual(ProblemText.BalanceAdvice, Error);
                Assert.AreEqual(invalid, Balance.value);
                Assert.AreSame(original, Editor.Current);
                Assert.IsTrue(Editor.CanRedo);
                Assert.IsFalse(Editor.Dirty);
            }
            Click("cancel");
            Click("redo");
            Assert.AreEqual(210, Editor.Current.Rules.InitialBalance);
        }

        [TestCase("guard", 0)]
        [TestCase("watch", StageRules.MaxInitialBalance)]
        public void OneTerrainSurvivesRenameSaveReopenAndCopy(string keep, int amount)
        {
            Blank();
            Click("stage-rules");
            foreach (string id in new[] { "snare", "guard", "beacon", "watch" }) Unit(id).value = id == keep;
            Balance.value = amount.ToString();
            Click("rules-apply");
            root.Q<TextField>("map-title").value = "Harbor";
            Click("health-plus");
            Click("save");
            string idBefore = Editor.Current.Id;
            Click("exit");
            Click("home-edit");
            Assert.AreEqual(idBefore, Editor.Current.Id);
            Assert.IsFalse(Editor.Dirty);
            Click("save-copy");
            Assert.AreNotEqual(idBefore, Editor.Current.Id);
            Assert.AreEqual("Harbor", Editor.Current.Title);
            Assert.IsTrue(Editor.Current.Sketch.AutomaticPlan);
            CollectionAssert.AreEqual(new[] { "base:" + keep }, Editor.Current.Rules.DefenderIds);
            Click("stage-rules");
            Assert.AreEqual(amount.ToString(), Balance.value);
            Assert.IsTrue(Unit(keep).value);
        }

        [Test]
        public void FixedNetworkReturnsFromTrialAndSwitchesToUnmodifiedGrid()
        {
            Blank();
            Click("twinwake");
            Assert.IsNotNull(Editor.Current.Network);
            SetPair();
            Click("test");
            Assert.AreSame(Editor.Current.Rules, trial.Rules);
            studio.Show();
            Click("stage-rules");
            Assert.AreEqual("210", Balance.value);
            Click("rules-default");
            Assert.AreEqual(210, trial.Rules.InitialBalance);
            Click("new");
            Click("create");
            Click("discard");
            Assert.IsTrue(Editor.Current.IsGrid);
            Assert.AreEqual(DisplayStyle.None, root.Q("stage-rules").style.display.value);
            Assert.IsFalse(root.Q("stage-rules").enabledSelf);
            Assert.IsFalse(Editor.CanUndo);
            Click("twinwake");
            Click("stage-rules");
            Assert.AreEqual(StageRules.Default.InitialBalance.ToString(), Balance.value);
            Assert.IsTrue(Unit("snare").value);
            Assert.IsTrue(Unit("watch").value);
        }

        [TestCase("210", "\"base:guard\",\"base:missing\"", "rules.defenders[1]", "base:missing")]
        [TestCase("210", "\"C:/private\"", "rules.defenders[0]", "hidden")]
        [TestCase("210,\"initialBalance\":210", "\"base:guard\"", "rules.initialBalance", "2400")]
        [TestCase("210,\"defenders\":[\"base:guard\"]", "\"base:beacon\"", "rules.defenders", "1–4")]
        [TestCase("xyz", "\"base:guard\"", "rules.initialBalance", "JSON")]
        [TestCase("2401", "\"base:guard\"", "rules.initialBalance", "2400")]
        [TestCase("0", "", "rules.defenders", "1–4")]
        [TestCase("0", "\"base:guard\",\"base:guard\"", "rules.defenders[1]", "1–4")]
        public void BrokenFilesKeepFieldAndSafeId(string amount, string ids, string field, string expected)
        {
            string source = "{\"formatVersion\":8,\"width\":9,\"height\":6,\"id\":\"local:bad\",\"title\":\"Bad\"," +
                "\"rules\":{\"initialBalance\":" + amount + ",\"defenders\":[" + ids + "]}}";
            string path = Path.Combine(library.Folder, "broken.json");
            File.WriteAllText(path, source);
            var dialog = new StudioDialogs(root, library);
            Assert.IsFalse(dialog.TryOpen("broken.json", out var file, out var error));
            Assert.IsNull(file);
            Assert.IsFalse(error.enableRichText);
            StringAssert.Contains(field, error.text);
            StringAssert.Contains(expected == "hidden" ? PlayerText.T("已隐藏", "hidden") : expected, error.text);
            string once = PlayerText.T("只能出现一次", "exactly once");
            if (expected == "2400" || expected == "1–4") StringAssert.Contains(once, error.text);
            else StringAssert.DoesNotContain(once, error.text);
            if (expected == "JSON") StringAssert.Contains(ProblemText.Advice(DraftProblemCode.InvalidJson), error.text);
            if (expected == "base:missing")
                StringAssert.Contains(ProblemText.Advice(DraftProblemCode.UnknownDefender), error.text);
            StringAssert.DoesNotContain("private", error.text);
            Assert.AreEqual(source, File.ReadAllText(path));
        }
    }
}
