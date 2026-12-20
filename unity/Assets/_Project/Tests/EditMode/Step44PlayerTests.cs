using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Hxls.Content;
using Hxls.Editor;
using Hxls.Player;
using Hxls.Simulation;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using static Hxls.Player.PlayerText;

namespace Hxls.Tests
{
    public sealed class Step44PlayerTests
    {
        private GameObject host;
        private PanelSettings settings;
        private RenderTexture texture;
        private VisualElement root;
        private TidewayPlayer player;
        private Camera view;
        private StageDraft quay;
        private DraftLibrary library;
        private const string Forkwatch = "Packages/com.hxls.examples/forkwatch.json";
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private string folder;
        private Battle Game => player.ActiveBattle;
        private TutorialStatus Guide => Game.Tutorial;
        private readonly List<PlayerActionResult> results = new List<PlayerActionResult>();
        private static readonly FieldInfo Chinese = typeof(PlayerText).GetField("chinese",
            BindingFlags.Static | BindingFlags.NonPublic);
        private bool original;

        private static string Source(string path) => AssetDatabase.LoadAssetAtPath<TextAsset>(path).text;
        private static StageDraft Read(string path) => StageDraft.Parse(Source(path));

        [SetUp]
        public void Setup()
        {
            original = (bool)Chinese.GetValue(null);
            results.Clear();
            folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../Temp", "lesson-" + System.Guid.NewGuid().ToString("N")));
            settings = Object.Instantiate(AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/_Project/UI/Panel.asset"));
            host = new GameObject("Tutorial HUD") { hideFlags = HideFlags.HideAndDontSave };
            view = host.AddComponent<Camera>();
            view.enabled = false;
            host.AddComponent<UIDocument>();
            quay = Read(ProjectBuild.QuayDrillAsset);
            player = host.AddComponent<TidewayPlayer>();
            player.ActionProcessed += result =>
            {
                Assert.AreSame(Game.Actions, result.Source);
                results.Add(result);
            };
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(host);
            Object.DestroyImmediate(settings);
            Object.DestroyImmediate(texture);
            Chinese.SetValue(null, original);
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }

        private void Resize(int width)
        {
            var old = texture;
            texture = new RenderTexture(width, width * 5 / 8, 24);
            view.targetTexture = settings.targetTexture = texture;
            if (old == null) return;
            // A synchronous EditMode test has no player loop to resize the panel
            // when the camera target changes. Supply its new viewport explicitly.
            root.panel.visualTree.style.width = texture.width;
            root.panel.visualTree.style.height = texture.height;
            Object.DestroyImmediate(old);
        }

        private void Open(bool chinese = false, int width = 960, bool board = false)
        {
            Chinese.SetValue(null, chinese);
            Resize(width);
            var document = host.GetComponent<UIDocument>();
            document.panelSettings = settings;
            document.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/_Project/UI/Hud.uxml");
            root = document.rootVisualElement;
            if (board)
            {
                typeof(TidewayPlayer).GetField("view", Private).SetValue(player, view);
                typeof(TidewayPlayer).GetField("surface", Private).SetValue(player,
                    AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Runtime/Surface.mat"));
            }
            player.InitializeHud(root.Q("battle"), quay);
            var sample = Read(ProjectBuild.StageAsset);
            library = new DraftLibrary(folder, Path.Combine(folder, "game"));
            var resume = (System.Action)typeof(TidewayPlayer).GetMethod("ResumeGame", Private)
                .CreateDelegate(typeof(System.Action), player);
            var studio = new StageStudio(root.Q("studio"), sample, Read(ProjectBuild.TwinwakeAsset),
                Read(ProjectBuild.PrismAsset), library, resume, player.StartTrial, quay);
            typeof(TidewayPlayer).GetProperty("Studio", Private)
                .SetValue(player, studio);
            player.Attach(new Battle(new Stage(sample)));
        }

        private Button Find(string name) => root.Q<Button>(name);
        private string Text(string name) => root.Q<Label>(name).text;
        private bool Visible(string name) => root.Q(name).style.display.value != DisplayStyle.None;
        private void Submit(string name)
        {
            var button = Find(name);
            button.Focus();
            using var submit = NavigationSubmitEvent.GetPooled();
            button.SendEvent(submit);
        }

        private void Layout()
        {
            // Resolve the compact class and the layout it triggers before picking.
            root.panel.Pick(Vector2.zero);
            root.panel.Pick(Vector2.zero);
            Assert.AreEqual(texture.width, root.Q("battle").worldBound.width, 1f);
            Assert.AreEqual(texture.height, root.Q("battle").worldBound.height, 1f);
        }

        private static void Pointer(Button button, Vector2 at, bool down, int count = 1)
        {
            var mouse = new Event { mousePosition = at, button = 0, clickCount = count,
                type = down ? EventType.MouseDown : EventType.MouseUp };
            if (down)
            {
                using var press = PointerDownEvent.GetPooled(mouse);
                button.SendEvent(press);
            }
            else
            {
                using var release = PointerUpEvent.GetPooled(mouse);
                button.SendEvent(release);
            }
        }

        private void Tap(string name, int count = 1)
        {
            Layout();
            var button = Find(name);
            Assert.IsTrue(button.enabledInHierarchy && Visible(name), name);
            var at = button.worldBound.center;
            Assert.AreSame(button, root.panel.Pick(at), $"{name} at {at}");
            Pointer(button, at, true, count);
            Pointer(button, at, false, count);
        }

        private void Import(bool owned = false)
        {
            if (owned) library.Save(Read(Forkwatch).CopyAs(DraftLibrary.NewId()), null);
            else
            {
                library.EnsureFolder();
                File.WriteAllText(Path.Combine(library.Folder, "forkwatch.json"), Source(Forkwatch));
            }
            Tap("workshop");
            Submit("dir-all");
            Submit("map-card-0");
        }

        [TestCase(true)]
        [TestCase(false)]
        public void CatalogAllowsFreePlayUntilTradeAndRestoresSuspendedClock(bool owned)
        {
            Open();
            player.ClickCell(21);
            Tap("start");
            player.Advance(2.5);
            var originalBattle = Game;
            Import(owned);
            Submit("home-play");
            Assert.AreEqual(owned, DraftLibrary.FileName(Game.Map.Id) != null);
            Assert.AreEqual("jetty", Game.Map.Tutorial.EntryId);
            Assert.IsTrue(Visible("lesson-begin"));
            Assert.IsEmpty(Text("lesson-task"));
            Tap("intel-open");
            Assert.IsFalse(Visible("lesson-begin"));
            Tap("intel-close");
            Assert.IsTrue(Visible("lesson-begin"));
            Tap("slot-1");
            Tap("unit-guard");
            Assert.AreEqual(110, Game.Balance);
            Assert.IsFalse(Visible("lesson-begin"));
            Tap("withdraw");
            Assert.AreEqual(210, Game.Balance);
            Assert.IsFalse(Visible("lesson-begin"));
            Tap("reset");
            Assert.IsTrue(Visible("lesson-begin"));
            Tap("start");
            Assert.AreEqual(Phase.Running, Game.State);
            Assert.IsEmpty(Game.DeploymentOrder);
            Assert.IsNull(Guide);
            Assert.IsFalse(Visible("lesson-begin") || Visible("lesson"));
            Tap("reset");
            Tap("lesson-begin");
            Assert.AreSame(Game.Map.Tutorial, Guide.Plan);
            Step(TutorialStep.Briefing, Guide.Plan.Briefing);
            Tap("workshop");
            Assert.IsTrue(player.Studio.Visible && player.Studio.InCatalog);
            Assert.AreSame(originalBattle, Game);
            Assert.IsNotNull(Game.DeploymentAt(21));
            Assert.IsEmpty(Text("lesson-task"));
            Submit("home-exit");
            player.Advance(.5);
            Assert.AreEqual(3, Game.Tick);
            Assert.IsFalse(Visible("lesson-begin"));
        }

        [Test]
        public void UnsavedImportCopyUsesCurrentPlanAndReturnsToSameEditor()
        {
            Open(true);
            Import();
            Submit("home-edit");
            var editor = player.Studio.Editor;
            Assert.IsNotNull(DraftLibrary.FileName(editor.Current.Id));
            Assert.AreEqual(TutorialEditIssue.None, editor.SetTutorial("bluff", "vault", "spare", "ramp",
                "从山崖来", "瞭望台", "", "", "", out _));
            var draft = editor.Current;
            Submit("test");
            Tap("lesson-begin");
            Assert.AreSame(draft.Tutorial, Guide.Plan);
            Step(TutorialStep.Briefing, "从山崖来");
            StartWave();
            Assert.AreEqual(0, TutorialPanel.Target(Game));
            Step(TutorialStep.PlaceBeacon, "瞭望台");
            Assert.IsTrue(player.HandleTrialKeys(true, false));
            Assert.IsTrue(player.Studio.Visible && !player.Studio.InCatalog);
            Assert.AreSame(editor, player.Studio.Editor);
            Assert.AreSame(draft, editor.Current);
            Assert.IsTrue(editor.Dirty);
            Assert.AreEqual(TutorialEditIssue.None, editor.ClearTutorial());
            Submit("test");
            Assert.IsNull(Game.Map.Tutorial);
            Assert.IsFalse(Visible("lesson-begin"));
            Assert.IsEmpty(Text("lesson-task"));
        }

        [Test]
        public void OnlyOriginalQuayFallsBackAndConfiguredCopyTakesPriority()
        {
            Open();
            Tap("workshop");
            Submit("map-card-3");
            Submit("home-play");
            Assert.AreSame(quay.Sketch.Preview, Game.Map.Network);
            Tap("lesson-begin");
            Assert.IsNull(Guide.Plan);
            Assert.AreEqual("post", Guide.PlatformSiteId);
            Assert.AreEqual("gate", Guide.GroundSiteId);
            StartWave(true);
            Tap("slot-1");
            Tap("unit-beacon");
            player.Advance(999);
            Assert.AreEqual(30, Game.Tick);
            Tap("slot-0");
            Tap("unit-guard");
            player.Advance(999);
            Assert.AreEqual(154, Game.Tick);
            Tap("lesson-confirm");
            player.Advance(999);
            Assert.AreEqual(322, Game.Tick);
            Tap("slot-0");
            Tap("lesson-confirm");
            Assert.IsTrue(Guide.ResultReleased);
            Tap("reset");
            Assert.IsNull(Guide.Plan);
            Assert.AreEqual(TutorialStep.Briefing, Guide.Step);
            Tap("workshop");
            Submit("home-edit");
            Submit("test");
            Assert.IsFalse(Visible("lesson-begin"));
            Tap("workshop");
            var editor = player.Studio.Editor;
            Assert.AreEqual(TutorialEditIssue.None, editor.SetTutorial("ferry", "depot", "post", "gate",
                "Copy", "", "", "", "", out _));
            Submit("test");
            Tap("lesson-begin");
            Step(TutorialStep.Briefing, "Copy");
            Assert.AreSame(editor.Current.Tutorial, Guide.Plan);
        }

        [Test]
        public void SameIdOutsideOriginalAndIntelOnlyRunsCannotOptIn()
        {
            Open();
            player.Attach(new Battle(new Stage(Read(Forkwatch))));
            Assert.IsFalse(Visible("lesson-begin"));
            player.StartTrial(new Stage(Read(ProjectBuild.QuayDrillAsset)));
            Assert.AreEqual(quay.Id, Game.Map.Id);
            Assert.IsFalse(Visible("lesson-begin"));
            player.Attach(new Battle(new Stage(Read(Forkwatch)), true));
            Tap("reset");
            Assert.IsFalse(Visible("lesson-begin"));
            Tap("start");
            Assert.AreEqual(PlayerActionIssue.IntelRequired, results.Last().Issue);
        }

        private void Step(TutorialStep expected, string note = "")
        {
            Assert.AreEqual(expected, Guide.Step);
            var text = Text("lesson-task");
            if (expected == TutorialStep.Completed) Assert.IsEmpty(text);
            else Assert.IsNotEmpty(text.Split('\n')[0]);
            if (note.Length == 0) StringAssert.DoesNotContain("\n", text);
            else StringAssert.EndsWith("\n" + note, text);
            Debug.Log($"D1 {Game.Map.Id} {expected} tick={Game.Tick} funds={Game.Balance} " +
                $"core={Game.Health} guard={Guide.GuardInstanceId} life={Guide.Guard?.Life} " +
                $"hold={Guide.PausesClock} manual={Game.PlayerPaused} released={Guide.ResultReleased} " +
                $"task={text.Replace('\n', '|')}");
        }

        private void StartWave(bool legacy = false, bool map = false)
        {
            Assert.IsFalse(Visible("lesson-begin") || Find("start").enabledSelf || Find("intel-open").enabledSelf);
            Tap("lesson-confirm", 2);
            Assert.AreEqual(TutorialStep.Briefing, Guide.Step);
            Tap("lesson-confirm");
            Step(TutorialStep.Intel);
            Assert.IsFalse(Find("start").enabledSelf);
            if (map)
            {
                // All inputs in this synchronous case share a frame. Avoid the close-frame guard.
                Assert.IsTrue(Game.Actions.ViewIntel(0, "bluff").Accepted);
                player.Advance(0);
            }
            else
            {
                Tap("intel-open");
                Assert.IsFalse(Find("start").enabledInHierarchy);
                StringAssert.Contains(legacy ? "ferry" : "jetty", Text("intel-group-0"));
                if (!legacy && Game.Map.Network.Waves[0].Groups.Count == 2)
                {
                    StringAssert.Contains("bluff", Text("intel-group-1"));
                    Tap("intel-entry-1");
                    StringAssert.Contains("jetty", Text("intel-group-0"));
                    Assert.IsNull(root.Q("intel-group-1"));
                }
                Tap("intel-close");
                Assert.AreEqual(-1, player.PointAtBoard(Vector2.zero, true));
            }
            Step(TutorialStep.Start);
            Assert.AreEqual(Phase.Planning, Game.State);
            Tap("start");
            Tap("start", 2);
            Step(TutorialStep.PlaceBeacon, Guide.Plan?.Beacon ?? "");
            Assert.IsTrue(Game.IsPaused && !Game.PlayerPaused);
        }

        private void UntilStop(int speed, bool single)
        {
            if (single)
            {
                for (int i = 0; i < 1000 && Game.State == Phase.Running && !Game.IsPaused; i++)
                    player.Advance(1.0 / speed);
            }
            else player.Advance(999.75);
        }

        [TestCase(1, true, 210, 30, 163, 3, 6, 100)]
        [TestCase(2, true, 210, 30, 163, 3, 6, 100)]
        [TestCase(4, true, 210, 30, 163, 3, 6, 100)]
        [TestCase(1, false, 210, 30, 163, 3, 6, 100)]
        [TestCase(2, false, 210, 30, 163, 3, 6, 100)]
        [TestCase(4, false, 210, 30, 163, 3, 6, 100)]
        [TestCase(4, false, 120, 300, 328, 1, 9, 10)]
        [TestCase(4, false, 220, 0, 163, 3, 6, 110)]
        public void PausesAreIndependentAndStopAtIncomeAndFirstBlock(int speed, bool single, int initial,
            int affordable, int block, int core, int life, int balance)
        {
            Open();
            player.StartTrial(Stage.Parse(Source(Forkwatch).Replace("210", initial.ToString())));
            Tap("lesson-begin");
            var plan = Game.Map.Tutorial;
            StartWave();
            for (int i = 1; i < speed; i *= 2) Tap("pace");
            Tap("start");
            Assert.IsTrue(Game.PlayerPaused && Guide.PausesClock);
            StringAssert.Contains("Player paused", Text("prompt"));
            StringAssert.Contains("Tutorial hold", Text("prompt"));
            Tap("start");
            player.Advance(500);
            Assert.AreEqual(0, Game.Tick);
            Tap("slot-0");
            Assert.IsFalse(Find("unit-beacon").enabledSelf);
            Tap("slot-2");
            Tap("cancel-selection");
            Assert.AreEqual(-1, player.Loadout.Selected);
            Step(TutorialStep.PlaceBeacon, plan.Beacon);
            Tap("slot-2");
            Tap("unit-beacon");
            Assert.AreEqual(initial - 120, Game.Balance);
            Assert.IsFalse(Find("withdraw").enabledSelf);
            if (affordable > 0)
            {
                Step(TutorialStep.WaitForFunds);
                player.Advance((affordable - 1.0) / speed);
                Assert.AreEqual(affordable - 1, Game.Tick);
                Assert.AreEqual(90, Game.Balance);
                UntilStop(speed, single);
            }
            Step(TutorialStep.PlaceGuard, plan.Guard);
            Assert.AreEqual(affordable, Game.Tick);
            Assert.AreEqual(100, Game.Balance);
            Tap("slot-1");
            Assert.IsFalse(Find("unit-guard").enabledSelf);
            Tap("slot-3");
            Tap("start");
            Tap("unit-guard");
            Step(TutorialStep.WaitForBlock);
            Assert.AreEqual(0, Game.Balance);
            Assert.IsTrue(Game.PlayerPaused && !Guide.PausesClock);
            player.Advance(500);
            Assert.AreEqual(affordable, Game.Tick);
            Tap("start");
            player.Advance(.5 / speed);
            Assert.AreEqual(affordable, Game.Tick);
            UntilStop(speed, single);
            Assert.AreEqual(block, Game.Tick);
            Step(TutorialStep.ExplainBlock, plan.Block);
            Assert.AreEqual(1, Guide.Guard.Occupied);
            StringAssert.Contains("1/1", Text("lesson-task"));
            Tap("start");
            Tap("lesson-confirm");
            Step(TutorialStep.Observe);
            Assert.IsTrue(Game.PlayerPaused && !Guide.PausesClock);
            player.Advance(500);
            Tap("start");
            player.Advance(.5 / speed);
            Assert.AreEqual(block, Game.Tick);
            UntilStop(speed, single);
            Step(TutorialStep.InspectGuard);
            Assert.AreEqual(352, Game.Tick);
            Assert.AreEqual(Phase.Victory, Game.State);
            Assert.AreEqual(balance, Game.Balance);
            Assert.AreEqual(core, Game.Health);
            Assert.AreEqual(life, Guide.Guard.Life);
            Tap("slot-3");
            Step(TutorialStep.Summary, plan.Summary);
            StringAssert.Contains("Core health  " + core, Text("choice-help"));
            StringAssert.Contains("Life  " + life, Text("choice-help"));
        }

        private Vector2 Project(int x, int y, float elevation = 0)
        {
            var screen = view.WorldToScreenPoint(new Vector3(x / (float)MapPosition.Scale - Game.Map.Width * .5f,
                elevation, Game.Map.Height * .5f - y / (float)MapPosition.Scale));
            return new Vector2(screen.x, texture.height - screen.y);
        }

        private void CheckMarker(string name, Vector2 target)
        {
            var label = root.Q<Label>(name);
            Assert.AreEqual(PickingMode.Ignore, label.pickingMode);
            Assert.IsTrue(Visible(name));
            var bounds = label.worldBound;
            Debug.Log($"D1 {texture.width}x{texture.height} {name} {label.text} at={target} label={bounds}");
            Assert.Less(Vector2.Distance(target, bounds.position + (Vector2)label.userData), 1.5f);
            Assert.IsFalse(bounds.Contains(target));
            Assert.GreaterOrEqual(bounds.xMin, 0);
            Assert.Greater(bounds.yMin, root.Q("lesson").worldBound.yMax);
            Assert.Less(bounds.xMax, root.Q("loadout").worldBound.xMin);
            Assert.Less(bounds.yMax, Find("reset").worldBound.yMin);
            Assert.Less(Vector2.Distance(bounds.center, target), 140);
            for (int i = 0; i < Game.Map.Network.Sites.Count; i++)
                if (Visible("pin-" + i)) Assert.IsFalse(bounds.Overlaps(Find("pin-" + i).worldBound));
        }

        private void Pick(string path, int slot)
        {
            player.Advance(0);
            Layout();
            int x = slot == 2 ? 650 : 620, y = slot == 2 ? 400 : 270;
            CheckMarker("lesson-site", Project(x, y, slot == 2 ? .25f : .09f));
            StringAssert.Contains((slot + 1).ToString(), Text("lesson-site"));
            if (path == "map") Assert.AreEqual(slot, player.PointAtBoard(player.ScreenPoint(slot), true));
            else Tap(path + "-" + slot);
        }

        [TestCase("map", true, 960)]
        [TestCase("pin", false, 960)]
        [TestCase("slot", true, 1440)]
        public void AuthoredTargetsAndReadOnlyInspection(string path, bool chinese, int width)
        {
            Open(chinese, width, true);
            Import();
            Submit("home-play");
            Tap("lesson-begin");
            var plan = Game.Map.Tutorial;
            Step(TutorialStep.Briefing, plan.Briefing);
            StringAssert.Contains(T("重点入口", "key entry"), Text("lesson-task"));
            foreach (int w in new[] { width, width == 960 ? 1440 : 960, width })
            {
                if (texture.width != w) Resize(w);
                player.Advance(0);
                Layout();
                CheckMarker("lesson-entry", Project(50, 550));
                CheckMarker("lesson-core", Project(1050, 250));
                Assert.IsFalse(root.Q("lesson-entry").worldBound.Overlaps(root.Q("lesson-core").worldBound));
            }
            StartWave(map: path == "map");
            Pick(path, 2);
            Tap("unit-beacon");
            player.Advance(999);
            Step(TutorialStep.PlaceGuard, plan.Guard);
            Pick(path, 3);
            Tap("unit-guard");
            player.Advance(999);
            Step(TutorialStep.ExplainBlock, plan.Block);
            Tap("lesson-confirm");
            var held = Find("slot-3");
            var at = held.worldBound.center;
            Pointer(held, at, true);
            player.Advance(999);
            Pointer(held, at, false);
            Step(TutorialStep.InspectGuard);
            Assert.IsFalse(Guide.ResultReleased || Find("start").enabledSelf);
            Tap("slot-1");
            Assert.AreEqual(PlayerActionIssue.WrongTarget, results.Last().Issue);
            Step(TutorialStep.InspectGuard);
            Pick(path, 3);
            Assert.AreEqual(PlayerActionKind.InspectGuard, results.Last().Kind);
            Assert.AreEqual(Guide.GuardInstanceId, results.Last().InstanceId);
            Step(TutorialStep.Summary, plan.Summary);
            Assert.IsFalse(Visible("unit-options") || Visible("withdraw"));
            StringAssert.Contains("#" + Guide.GuardInstanceId, Text("selected-slot"));
            foreach (var value in new[] { "6", "0/1", "50", T("核心耐久  3", "Core health  3"),
                T("若在战中撤回", "In-battle refund"), T("无法撤回", "Cannot withdraw") })
                StringAssert.Contains(value, Text("choice-help"));
            Assert.AreEqual(100, Game.Balance);
            var done = Find("lesson-confirm");
            Tap("lesson-confirm");
            Step(TutorialStep.Completed);
            Assert.IsTrue(Guide.ResultReleased);
            Assert.IsNull(done.panel);
            Assert.AreEqual(3, results.Count(r => r.Kind == PlayerActionKind.AdvanceTutorial));
            Tap("start");
            Assert.AreSame(plan, Guide.Plan);
            Step(TutorialStep.Briefing, plan.Briefing);
            Assert.IsNull(Guide.GuardInstanceId);
            Assert.IsFalse(Visible("lesson-site"));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void AdjacentMarkersAndLiteralNotesStayClearOfControls(bool chinese)
        {
            Open(chinese, 960, true);
            var editor = new DraftEditor(StageDraft.Parse(Source(Forkwatch).Replace("width\": 11", "width\": 32")
                .Replace("height\": 7", "height\": 32")));
            editor.BeginMove(4);
            Assert.AreEqual(RouteIssue.None, editor.MoveTo(150, 550, false));
            editor.EndStroke();
            string literal = @"<b>\n{0}</b>".PadRight(32, '宽');
            Assert.AreEqual(TutorialEditIssue.None, editor.SetTutorial("jetty", "vault", "platform1",
                "ground1", literal, "", "", "", "", out _));
            player.StartTrial(new Stage(editor.Current));
            Tap("lesson-begin");
            player.Advance(0);
            Layout();
            CheckMarker("lesson-entry", Project(50, 550));
            CheckMarker("lesson-core", Project(150, 550));
            var entry = root.Q("lesson-entry").worldBound;
            var core = root.Q("lesson-core").worldBound;
            Assert.IsFalse(entry.Overlaps(core));
            var target = Project(150, 550);
            var edge = new Vector2(Mathf.Clamp(target.x, core.xMin + 6, core.xMax - 6),
                Mathf.Clamp(target.y, core.yMin, core.yMax));
            for (int i = 0; i <= 20; i++)
            {
                var point = Vector2.Lerp(edge, target, i / 20f);
                Assert.IsFalse(entry.Contains(point), "Core line crosses entry label");
                Assert.Greater(Vector2.Distance(Project(50, 550), point), 5, "Core line crosses entry point");
            }
            var task = root.Q<Label>("lesson-task");
            Assert.IsFalse(task.enableRichText || task.parseEscapeSequences);
            Step(TutorialStep.Briefing, literal);
            Assert.LessOrEqual(task.worldBound.xMax, Find("lesson-confirm").worldBound.xMin);
            Assert.Less(Find("lesson-confirm").worldBound.xMax, root.Q("loadout").worldBound.xMin);
            Chinese.SetValue(null, !chinese);
            Tap("reset");
            Step(TutorialStep.Briefing, literal);
            StringAssert.Contains(T("重点入口", "key entry"), task.text);
            StartWave();
            Step(TutorialStep.PlaceBeacon);
        }

        [TestCase(TutorialFailure.EarlyVictory, Phase.Victory, 184, 50)]
        [TestCase(TutorialFailure.Defeat, Phase.Defeat, 237, 60)]
        public void RecoveryRejectsStaleActionsAndCanRetryOrExit(TutorialFailure failure, Phase phase,
            int tick, int balance)
        {
            Open();
            var editor = new DraftEditor(Read(Forkwatch));
            Assert.AreEqual(PlanIssue.None, editor.DeleteGroup(0, 1));
            if (failure == TutorialFailure.EarlyVictory)
            {
                Assert.AreEqual(PlanIssue.None, editor.SetGroup(0, 0, 1, 1, 48, 60));
                editor.BeginSiteMove(3);
                Assert.AreEqual(RouteIssue.None, editor.MoveTo(950, 250, false));
                editor.EndStroke();
                Assert.AreEqual(7500, editor.Current.Sites[3].Along);
            }
            else
            {
                Assert.AreEqual(PlanIssue.None, editor.SetGroup(0, 0, 1, 8, 4, 60));
                editor.SketchSettings(editor.Current.Title, 16, 1);
            }
            var originalBattle = Game;
            player.StartTrial(new Stage(editor.Current));
            Tap("lesson-begin");
            var plan = Guide.Plan;
            StartWave();
            Tap("slot-2");
            Tap("unit-beacon");
            player.Advance(999);
            Tap("slot-3");
            Tap("unit-guard");
            var late = results.Last();
            player.Advance(999);
            if (failure == TutorialFailure.Defeat)
            {
                Step(TutorialStep.ExplainBlock, plan.Block);
                Tap("lesson-confirm");
                player.Advance(999);
            }
            Step(TutorialStep.Recovery);
            Assert.AreEqual(failure, Guide.Failure);
            Assert.AreEqual(phase, Game.State);
            Assert.AreEqual(tick, Game.Tick);
            Assert.AreEqual(balance, Game.Balance);
            Assert.IsFalse(Guide.ResultReleased || Find("start").enabledSelf || Visible("lesson-site"));
            StringAssert.Contains("Retry", Text("lesson-task"));
            Tap("reset");
            Assert.AreSame(plan, Guide.Plan);
            Assert.AreNotSame(late.Source, Game.Actions);
            int before = results.Count;
            typeof(TidewayPlayer).GetMethod("Process", Private).Invoke(player, new object[] { late });
            Assert.AreEqual(before, results.Count);
            var old = Find("lesson-confirm");
            Layout();
            var point = old.worldBound.center;
            Pointer(old, point, true);
            player.HandleTrialKeys(false, true);
            Pointer(old, point, false);
            Assert.IsNull(old.panel);
            Step(TutorialStep.Briefing, plan.Briefing);
            Assert.IsEmpty(Game.DeploymentOrder);
            Assert.AreEqual(210, Game.Balance);
            Assert.AreEqual(0, Game.Tick);
            Assert.IsFalse(Game.Actions.OpeningIntelViewed);
            Tap("workshop");
            Assert.IsTrue(player.Studio.Visible);
            Assert.AreSame(originalBattle, Game);
            Assert.IsEmpty(Text("lesson-task"));
        }
    }
}
