using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Hxls.Content;
using Hxls.Editor;
using Hxls.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;
using static Hxls.Player.PlayerText;

namespace Hxls.Tests
{
    public sealed class Step44StudioTests
    {
        private static readonly FieldInfo Chinese = typeof(PlayerText).GetField("chinese", BindingFlags.Static | BindingFlags.NonPublic);
        private bool original;
        private GameObject host;
        private PanelSettings panel;
        private VisualElement root;
        private StageStudio studio;
        private Stage trial;
        private string folder;
        private DraftLibrary library;
        private StageDraft quay;
        private DraftEditor Editor => studio.Editor;
        private StageDraft Map => Editor.Current;
        private Toggle Enable => root.Q<Toggle>("tutorial-enable");
        private TextField Note(string name) => root.Q<TextField>("tutorial-note-" + name);
        private string Label(string name) => root.Q<Label>(name).text;
        private static string Source(string path) => AssetDatabase.LoadAssetAtPath<TextAsset>(path).text;
        private static string Fork => Source("Packages/com.hxls.examples/forkwatch.json");
        private static StageDraft Read(string path) => StageDraft.Parse(Source(path));

        [SetUp]
        public void Setup()
        {
            original = (bool)Chinese.GetValue(null);
            folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../Temp", "tutorial-" + Guid.NewGuid().ToString("N")));
            library = new DraftLibrary(folder, Path.Combine(folder, "game"));
            trial = null;
            host = new GameObject("Studio tutorial") { hideFlags = HideFlags.HideAndDontSave };
            host.SetActive(false);
            panel = Object.Instantiate(AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/_Project/UI/Panel.asset"));
            var document = host.AddComponent<UIDocument>();
            document.panelSettings = panel;
            document.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/_Project/UI/Hud.uxml");
            host.SetActive(true);
            root = document.rootVisualElement.Q("studio");
            Assert.IsNotNull(root.panel);
        }

        private void Open(bool chinese = false, string import = null)
        {
            Chinese.SetValue(null, chinese);
            quay = Read(ProjectBuild.QuayDrillAsset);
            studio = new StageStudio(root, Read(ProjectBuild.StageAsset), Read(ProjectBuild.TwinwakeAsset),
                Read(ProjectBuild.PrismAsset), library, null, map => trial = map, quay);
            studio.Show();
            if (import == null) return;
            File.WriteAllText(Path.Combine(library.Folder, "external.json"), import);
            Click("home-refresh");
            Click("dir-all");
            Click("home-edit");
            Assert.IsFalse(studio.InCatalog);
        }

        [TearDown]
        public void TearDown()
        {
            Chinese.SetValue(null, original);
            Object.DestroyImmediate(host);
            Object.DestroyImmediate(panel);
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }

        private void Click(string name, int count = 1)
        {
            for (int i = 0; i < count; i++)
            {
                var button = root.Q<Button>(name);
                Assert.IsNotNull(button, name);
                Assert.IsTrue(button.enabledInHierarchy, name);
                button.Focus();
                using var submit = NavigationSubmitEvent.GetPooled();
                submit.target = button;
                button.SendEvent(submit);
            }
        }

        private void Issue(DraftProblemCode code, string target)
        {
            var problem = DraftDiagnostics.Inspect(Map).First();
            Assert.AreEqual(code, problem.Code);
            Click("check-map");
            string message = string.Join(" ", root.Q("issue-0").Query<Label>().ToList().Select(l => l.text));
            StringAssert.Contains(ProblemText.Advice(code), message);
            if (problem.FieldPath != null) StringAssert.Contains(problem.FieldPath, message);
            Click("issue-0");
            Assert.IsTrue(root.Q(target).ClassListContains("repair-target"), target);
        }

        private void Card(int index, string state)
        {
            Click("map-card-" + index);
            Assert.AreEqual(state, root.Q("map-card-" + index).Q<Label>(className: "tutorial-state").text);
            StringAssert.Contains(state, Label("home-stats"));
        }

        private static int Version(StageDraft draft)
        {
            Assert.IsTrue(StageDraft.TryParse(draft.ToJson(), out _, out int version));
            return version;
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ConfigureSecondEntryAndMidRoadAsOneEdit(bool chinese)
        {
            var baseMap = new DraftEditor(StageDraft.Parse(Fork));
            baseMap.ClearTutorial();
            Open(chinese, baseMap.Current.ToJson());
            var before = Map;
            Assert.AreEqual(8, Version(before));
            Click("stage-tutorial");
            Assert.IsFalse(Enable.value);
            Enable.value = true;
            Click("tutorial-entry", 2);
            StringAssert.Contains("B", Label("tutorial-location"));
            Click("tutorial-core");
            Click("tutorial-platform", 2);
            Click("tutorial-ground", 2);
            StringAssert.Contains("90%", Label("tutorial-location"));
            StringAssert.Contains("#4", Label("tutorial-location"));
            const string literal = " <b>岔口</b> {0} \\ \" ";
            string max = new string('界', 31) + "🌊";
            Note("briefing").value = literal;
            Note("beacon").value = "Beacon";
            Note("guard").value = "护卫";
            Note("block").value = max + "x";
            Note("summary").value = "2026-12-19";
            Click("tutorial-apply");
            StringAssert.Contains("tutorial.block", Label("tutorial-help"));
            Assert.AreEqual(max + "x", Note("block").value);
            Assert.IsTrue(Note("block").ClassListContains("repair-target"));
            Assert.AreSame(before, Map);
            Assert.IsFalse(Editor.Dirty);
            Note("block").value = max;
            Click("tutorial-apply");
            var authored = Map;
            Assert.IsTrue(Map.IsPlayable);
            Assert.AreEqual(9, Version(Map));
            var plan = Map.Tutorial;
            Assert.AreEqual("jetty", plan.EntryId);
            Assert.AreEqual("vault", plan.CoreId);
            Assert.AreEqual("platform1", plan.PlatformSiteId);
            Assert.AreEqual("ground1", plan.GroundSiteId);
            Assert.AreEqual(new MapPosition(620, 270), Map.SitePosition(3));
            Assert.AreEqual(literal, plan.Briefing);
            Assert.AreEqual("Beacon", plan.Beacon);
            Assert.AreEqual("护卫", plan.Guard);
            Assert.AreEqual(max, plan.Block);
            Assert.AreEqual("2026-12-19", plan.Summary);
            Click("undo");
            Assert.AreSame(before, Map);
            Assert.IsFalse(Editor.CanUndo);
            Click("stage-tutorial");
            Enable.value = true;
            Click("cancel");
            Assert.IsFalse(Editor.Dirty);
            Click("redo");
            Assert.AreSame(authored, Map);
            Click("stage-tutorial");
            Click("tutorial-apply");
            Assert.AreSame(authored, Map);
            Click("test");
            Assert.AreSame(plan, trial.Tutorial);
            studio.Show();
            Assert.AreSame(authored, Map);
            Click("save");
            Click("exit");
            Click("home-refresh");
            Click("home-edit");
            Assert.AreEqual(authored.ToJson(), Map.ToJson());
            Click("stage-tutorial");
            Assert.AreEqual(literal, Note("briefing").value);
            Enable.value = false;
            Click("tutorial-apply");
            Assert.IsNull(Map.Tutorial);
            Assert.AreEqual(8, Version(Map));
            Click("undo");
            Assert.AreEqual(max, Map.Tutorial.Block);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void DrillCopyPartialSaveRepairAndBothTrials(bool chinese)
        {
            Open(chinese);
            string optional = T("可选教学", "Tutorial optional");
            Card(3, optional);
            Click("home-edit");
            Click("save");
            Click("exit");
            Card(0, T("普通图", "Free play"));
            Click("home-edit");
            Click("stage-tutorial");
            Enable.value = true;
            Click("tutorial-entry");
            Click("tutorial-core");
            Click("tutorial-platform");
            Note("summary").value = "结束";
            Click("tutorial-apply");
            Assert.IsFalse(root.Q("test").enabledSelf);
            Key("F5");
            Assert.IsNull(trial);
            Click("save");
            string saved = Map.Id;
            Click("exit");
            Click("home-refresh");
            Card(0, T("教学待修", "Fix tutorial"));
            StringAssert.Contains("tutorial.ground", Label("home-stats"));
            Assert.IsFalse(root.Q("home-play").enabledSelf);
            Key("F5");
            Assert.IsNull(trial);
            Click("home-edit");
            Assert.AreEqual(saved, Map.Id);
            Click("save-copy");
            Assert.AreNotEqual(saved, Map.Id);
            Assert.IsNull(Map.Tutorial.GroundSiteId);
            Assert.AreEqual("结束", Map.Tutorial.Summary);
            Issue(DraftProblemCode.TutorialGround, "tutorial-ground");
            Assert.AreEqual("", Note("guard").value);
            Click("tutorial-ground");
            Click("tutorial-apply");
            Assert.IsTrue(Map.IsPlayable);
            Key("F5");
            Assert.AreEqual("gate", trial.Tutorial.GroundSiteId);
            Assert.AreEqual("post", trial.Tutorial.PlatformSiteId);
            studio.Show();
            Click("save");
            Click("exit");
            StringAssert.Contains(optional, Label("home-stats"));
            trial = null;
            Click("home-play");
            Assert.AreEqual("结束", trial.Tutorial.Summary);
            Assert.IsTrue(studio.InCatalog);
            Assert.IsNull(quay.Tutorial);
            Assert.IsNull(library.Read(DraftLibrary.FileName(saved)).Draft.Tutorial.GroundSiteId);
        }

        [Test]
        public void SuggestionsRemainVisibleButRequireAdoptionAndSelection()
        {
            Open(import: Fork);
            Click("edit-sites");
            Click("site-auto");
            Assert.IsFalse(Map.IsPlayable);
            Assert.AreEqual(0, Map.Sites.Count);
            Assert.AreEqual(3, Map.Sketch.Preview.Sites.Count);
            Assert.IsTrue(root.Q("site-keep").enabledSelf);
            Click("save");
            Click("exit");
            Click("home-edit");
            Click("edit-plan");
            StringAssert.Contains("tutorial.platform", Label("hint"));
            Assert.IsNotNull(studio.PreviewPosition);
            Issue(DraftProblemCode.TutorialPlatform, "tutorial-platform");
            Click("tutorial-platform");
            Click("tutorial-ground");
            Click("tutorial-sites");
            Assert.IsNull(Map.Tutorial.PlatformSiteId);
            Assert.IsNull(Map.Tutorial.GroundSiteId);
            Click("site-keep");
            Assert.AreEqual(3, Map.Sites.Count);
            Assert.IsNull(Map.Tutorial.PlatformSiteId);
            Click("stage-tutorial");
            Click("tutorial-platform");
            Click("tutorial-ground");
            Click("tutorial-apply");
            Assert.AreEqual("gate", Map.Tutorial.GroundSiteId);
            Assert.AreEqual("tower1", Map.Tutorial.PlatformSiteId);
            Assert.IsTrue(Map.IsPlayable);
        }

        [Test]
        public void WrongRoleAndMissingIdsStayUntilExplicitlyReplaced()
        {
            Open(import: Fork.Replace("\"entry\": \"jetty\"", "\"entry\": \"fork\"")
                .Replace("\"platform\": \"platform1\"", "\"platform\": \"ground1\"")
                .Replace("\"ground\": \"ground1\"", "\"ground\": \"missing\""));
            Issue(DraftProblemCode.TutorialEntry, "tutorial-entry");
            StringAssert.Contains("fork", Label("tutorial-location"));
            Click("tutorial-apply");
            Click("save-copy");
            Assert.AreEqual("fork", Map.Tutorial.EntryId);
            Assert.AreEqual("ground1", Map.Tutorial.PlatformSiteId);
            Assert.AreEqual("missing", Map.Tutorial.GroundSiteId);
            Click("stage-tutorial");
            Click("tutorial-entry", 3);
            Click("tutorial-apply");
            Issue(DraftProblemCode.TutorialPlatform, "tutorial-platform");
            StringAssert.Contains("#4", Label("tutorial-location"));
            StringAssert.Contains("90%", Label("tutorial-location"));
            Click("tutorial-platform", 3);
            Click("tutorial-apply");
            Issue(DraftProblemCode.TutorialGround, "tutorial-ground");
            StringAssert.Contains("missing", Label("tutorial-location"));
            StringAssert.DoesNotContain("#", Label("tutorial-location"));
            Click("tutorial-ground", 3);
            Click("tutorial-apply");
            Assert.IsTrue(Map.IsPlayable);
        }

        [Test]
        public void UnusedEntryAndGroundLeadToFirstWave()
        {
            Open(import: Fork.Replace("\"route\": \"south\"", "\"route\": \"north\"")
                .Replace("\"road\": \"rise\"", "\"road\": \"pier\"").Replace("\"along\": 9000", "\"along\": 5000"));
            Issue(DraftProblemCode.TutorialEntryUnused, "tutorial-entry");
            StringAssert.Contains("B", Label("tutorial-location"));
            Click("cancel");
            Click("check-map");
            Click("issue-1");
            StringAssert.Contains("tutorial.ground", Label("tutorial-help"));
            StringAssert.Contains("50%", Label("tutorial-location"));
            Click("tutorial-waves");
            Click("path-next");
            Assert.IsTrue(Map.IsPlayable);
            Assert.AreEqual("jetty", Map.Tutorial.EntryId);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void RuleProblemsFocusRealControls(bool chinese)
        {
            Open(chinese, Fork);
            Click("stage-rules");
            root.Q<Toggle>("allow-snare").value = true;
            root.Q<Toggle>("allow-beacon").value = root.Q<Toggle>("allow-guard").value = false;
            root.Q<TextField>("initial-balance").value = "119";
            Click("rules-apply");
            foreach (var id in new[] { "beacon", "guard" })
            {
                Issue(id == "beacon" ? DraftProblemCode.TutorialBeaconUnavailable :
                    DraftProblemCode.TutorialGuardUnavailable, "allow-" + id);
                root.Q<Toggle>("allow-" + id).value = true;
                Click("rules-apply");
            }
            Issue(DraftProblemCode.TutorialBalance, "initial-balance");
            root.Q<TextField>("initial-balance").value = "210";
            Click("rules-apply");
            Assert.IsTrue(Map.IsPlayable);
        }

        [Test]
        public void GridFixedNetworkAndTopologyKeepTheirOwnGuidance()
        {
            Open();
            Click("home-new");
            Click("create");
            Assert.IsTrue(Map.IsGrid);
            Assert.AreEqual(DisplayStyle.None, root.Q("stage-tutorial").style.display.value);
            Click("twinwake");
            Click("stage-tutorial");
            Enable.value = true;
            Click("tutorial-apply");
            StringAssert.Contains("tutorial.entry", Label("hint"));
            Click("edit-sites");
            StringAssert.Contains("tutorial.entry", Label("site-status"));
            Click("edit-plan");
            StringAssert.Contains("tutorial.entry", Label("hint"));
            Click("new");
            Click("road-mode");
            Click("create");
            Click("discard");
            Click("stage-tutorial");
            Enable.value = true;
            Click("tutorial-apply");
            Click("check-map");
            Click("issue-0");
            StringAssert.Contains(ProblemText.Advice(DraftProblemCode.MissingEntrance), Label("sketch-check"));
            Assert.IsFalse(Map.IsPlayable);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void BrokenFileIsNotAnEditableCard(bool chinese)
        {
            Open(chinese);
            string path = Path.Combine(library.Folder, "bad.json");
            string text = Fork.Replace("\"summary\":", "\"summary\": null, \"extra\":");
            File.WriteAllText(path, text);
            Click("home-refresh");
            Click("dir-all");
            var error = root.Q<Label>(className: "file-error");
            Assert.IsNotNull(error);
            Assert.IsFalse(error.enableRichText);
            StringAssert.Contains("tutorial.", error.text);
            StringAssert.Contains("U+FFFD", error.text);
            Assert.IsNull(root.Q("map-card-0"));
            Key("F5");
            Assert.IsNull(trial);
            Assert.AreEqual(text, File.ReadAllText(path));
        }

        [Test]
        public void ModalTextConsumesKeysAndEscapeDiscards()
        {
            Open(import: Fork);
            Click("health-plus");
            Click("edit-sites");
            Click("site-row-0");
            var before = Map;
            Click("stage-tutorial");
            Note("block").Focus();
            Note("block").value = "pending";
            Key("F5");
            Key("Delete");
            Key("LeftCtrl", "Z");
            Key("LeftCtrl", "S");
            Assert.AreSame(before, Map);
            Assert.IsTrue(Editor.Dirty);
            Assert.IsNull(trial);
            Assert.AreEqual("pending", Note("block").value);
            Key("Escape");
            Assert.IsNull(Enable);
            Assert.AreSame(before, Map);
            Key("F5");
            Assert.AreSame(before.Tutorial, trial.Tutorial);
        }

        // Exercise the runtime keyboard without adding an Input System reference to the test asmdef.
        private void Key(params string[] names)
        {
            var shortcuts = typeof(StageStudio).GetMethod("Shortcuts");
            var assembly = shortcuts.GetParameters()[0].ParameterType.Assembly;
            Type Input(string type) => assembly.GetType("UnityEngine.InputSystem." + type, true);
            var system = Input("InputSystem");
            var key = Input("Key");
            var keys = Array.CreateInstance(key, names.Length);
            for (int i = 0; i < names.Length; i++) keys.SetValue(Enum.Parse(key, names[i]), i);
            var state = Input("LowLevel.KeyboardState");
            var keyboard = system.GetMethod("AddDevice", new[] { typeof(string), typeof(string), typeof(string) })
                .Invoke(null, new object[] { "Keyboard", null, null });
            try
            {
                var change = Input("LowLevel.InputState").GetMethods().Single(m =>
                    m.Name == "Change" && m.IsGenericMethod && !m.GetParameters()[1].ParameterType.IsByRef);
                // Only a player update advances the device frame. EditMode reads its own state buffer.
                foreach (string phase in new[] { "Dynamic", "Editor" })
                    change.MakeGenericMethod(state).Invoke(null, new[] { keyboard, Activator.CreateInstance(state, keys),
                        Enum.Parse(Input("LowLevel.InputUpdateType"), phase), null });
                foreach (var code in keys)
                {
                    var control = keyboard.GetType().GetProperty("Item", new[] { key }).GetValue(keyboard, new[] { code });
                    Assert.IsTrue((bool)control.GetType().GetProperty("wasPressedThisFrame").GetValue(control), code.ToString());
                }
                shortcuts.Invoke(studio, new[] { keyboard });
            }
            finally
            {
                system.GetMethod("RemoveDevice", new[] { Input("InputDevice") }).Invoke(null, new[] { keyboard });
            }
        }
    }
}
