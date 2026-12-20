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
    public sealed class Step43PlayerTests
    {
        private GameObject host;
        private PanelSettings settings;
        private RenderTexture texture;
        private VisualElement root;
        private TidewayPlayer player;
        private Camera view;
        private StageDraft quay;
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
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                typeof(TidewayPlayer).GetField("view", flags).SetValue(player, view);
                typeof(TidewayPlayer).GetField("surface", flags).SetValue(player,
                    AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Runtime/Surface.mat"));
            }
            player.InitializeHud(root.Q("battle"), quay);
            var sample = Read(ProjectBuild.StageAsset);
            var studio = new StageStudio(root.Q("studio"), sample, Read(ProjectBuild.TwinwakeAsset),
                Read(ProjectBuild.PrismAsset), new DraftLibrary(folder, Path.Combine(folder, "game")),
                null, player.StartTrial, quay);
            typeof(TidewayPlayer).GetProperty("Studio", BindingFlags.Instance | BindingFlags.NonPublic)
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

        private void Catalog()
        {
            Tap("workshop");
            Submit("map-card-3");
            Submit("home-play");
            Assert.AreSame(quay.Sketch.Preview, Game.Map.Network);
            Assert.IsNull(Guide);
            Assert.IsTrue(Visible("lesson-begin"));
        }

        private void StartLesson(bool mapInput = false)
        {
            Tap("lesson-begin");
            Assert.AreEqual(TutorialStep.Briefing, Guide.Step);
            Assert.IsFalse(Find("intel-open").enabledSelf || Find("start").enabledSelf);
            player.ClickCell(0);
            Game.Actions.QueryIntel();
            Assert.IsFalse(Game.Actions.OpeningIntelViewed);
            Tap("lesson-confirm", 2);
            Assert.AreEqual(TutorialStep.Briefing, Guide.Step);
            Tap("lesson-confirm");
            Assert.AreEqual(TutorialStep.Intel, Guide.Step);
            Assert.IsFalse(Find("start").enabledSelf);
            if (mapInput)
            {
                // In EditMode the entire case runs in one frame. Avoid the deliberate
                // close-frame input guard in the test that uses PointAtBoard.
                Assert.IsTrue(Game.Actions.ViewIntel(0).Accepted);
                player.Advance(0);
            }
            else
            {
                Tap("intel-open");
                StringAssert.Contains("ferry", Text("intel-group-0"));
                Assert.IsFalse(Find("start").enabledInHierarchy);
                Assert.AreEqual(TutorialStep.Start, Guide.Step);
                Tap("intel-close");
                Assert.AreEqual(-1, player.PointAtBoard(Vector2.zero, true));
                Tap("intel-open");
                Tap("intel-close");
            }
            Assert.AreEqual(Phase.Planning, Game.State);
            Tap("start");
            Tap("start", 2);
            Assert.IsFalse(Game.PlayerPaused);
            Assert.AreEqual(TutorialStep.PlaceBeacon, Guide.Step);
        }

        [Test]
        public void OnlyTheCatalogOriginalBeforeAnyTradeOffersAFreshLesson()
        {
            Open();
            player.ClickCell(21);
            Tap("start");
            player.Advance(2.5);
            var originalBattle = Game;
            Catalog();
            Tap("intel-open");
            Assert.IsFalse(Visible("lesson-begin"));
            Tap("intel-close");
            Assert.IsTrue(Visible("lesson-begin"));
            Tap("unit-guard");
            Tap("withdraw");
            Assert.IsFalse(Visible("lesson-begin"));
            Tap("reset");
            Assert.IsTrue(Visible("lesson-begin"));
            Tap("start");
            Tap("start", 2);
            Assert.IsTrue(Game.State == Phase.Running && !Game.IsPaused && !Visible("lesson-begin"));
            Tap("start");
            Tap("unit-guard");
            Assert.IsTrue(Game.IsPaused);
            Assert.AreEqual(110, Game.Balance);
            Tap("reset");
            var old = Find("start");
            Tap("lesson-begin");
            Assert.IsNull(old.panel);
            Tap("workshop");
            Assert.AreSame(originalBattle, Game);
            Assert.IsNotNull(Game.DeploymentAt(21));
            Assert.AreEqual(2, Game.Tick);
            Assert.IsFalse(Visible("lesson"));
            Submit("home-play");
            Assert.IsNull(Guide);
            Assert.IsTrue(Visible("lesson-begin"));
            Tap("workshop");
            Submit("home-edit");
            Submit("test");
            Assert.IsFalse(Visible("lesson-begin"));
            Assert.IsNull(Guide);
            Tap("start");
            Assert.AreEqual(Phase.Running, Game.State);
        }

        [Test]
        public void SameIdAndIntelOnlyRunsCannotOptIn()
        {
            Open();
            player.StartTrial(new Stage(Read(ProjectBuild.QuayDrillAsset)));
            Assert.AreEqual(quay.Id, Game.Map.Id);
            Assert.IsFalse(Visible("lesson-begin"));
            player.Attach(new Battle(new Stage(quay), true));
            Tap("reset");
            Tap("start");
            Assert.AreEqual(PlayerActionIssue.IntelRequired, results.Last().Issue);
            Assert.IsFalse(Visible("lesson-begin"));
            Tap("intel-open");
            player.HandleTrialKeys(true, false);
            Tap("start");
            Assert.AreEqual(Phase.Running, Game.State);
            Assert.IsNull(Guide);
        }

        [Test]
        public void NormalTrialRetainsWaveFilterAndNeverOffersTutorial()
        {
            Open();
            player.StartTrial(new Stage(Read(ProjectBuild.BellportAsset)));
            Tap("unit-snare");
            Tap("slot-1");
            Tap("unit-beacon");
            Tap("slot-2");
            Tap("unit-beacon");
            Tap("start");
            Tap("intel-open");
            Tap("intel-entry-0");
            int before = results.Count;
            player.Advance(380);
            Assert.IsNull(Guide);
            Assert.IsTrue(Find("intel-entry-0").ClassListContains("current"));
            StringAssert.Contains("2 / 2", Text("intel-heading"));
            StringAssert.Contains("4", Text("intel-summary"));
            Assert.AreEqual(before, results.Count);
            Tap("intel-close");
            Tap("reset");
            Assert.IsFalse(Visible("lesson-begin"));
        }

        [Test]
        public void BusyAndLateResultsDoNotAdvanceOrReplaceTheCurrentRun()
        {
            Open();
            Catalog();
            StartLesson();
            var old = Game;
            PlayerActionResult busy = null;
            old.DeploymentChanged += (_, _, _) => busy = old.Actions.Deploy(0, Roster.Guard);
            Tap("slot-1");
            Tap("unit-beacon");
            Assert.AreEqual(PlayerActionIssue.Busy, busy.Issue);
            Assert.AreEqual(TutorialStep.WaitForFunds, Guide.Step);
            var late = results.Last();
            Tap("reset");
            int before = results.Count;
            typeof(TidewayPlayer).GetMethod("Process", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(player, new object[] { late });
            Assert.AreEqual(before, results.Count);
            Assert.AreEqual(TutorialStep.Briefing, Guide.Step);
            Assert.AreEqual(210, Game.Balance);
            Assert.AreEqual(90, old.Balance);
            Assert.AreSame(old.Map, Game.Map);
        }

        private void UntilStop(int speed, bool single)
        {
            if (single)
            {
                for (int i = 0; i < 1500 && !Game.IsPaused && Game.State == Phase.Running; i++)
                    player.Advance(1.0 / speed);
            }
            else player.Advance(2000.75 / speed);
        }

        [TestCase(1, true)]
        [TestCase(1, false)]
        [TestCase(2, true)]
        [TestCase(2, false)]
        [TestCase(4, true)]
        [TestCase(4, false)]
        public void BothPauseOrdersAndNoCarryAcrossStops(int speed, bool single)
        {
            Open();
            Catalog();
            StartLesson();
            if (speed >= 2) Tap("pace");
            if (speed == 4) Tap("pace");
            Tap("start");
            Assert.IsTrue(Game.PlayerPaused && Guide.PausesClock);
            StringAssert.Contains("Player paused", Text("prompt"));
            StringAssert.Contains("Tutorial hold", Text("prompt"));
            Tap("start");
            player.Advance(1000);
            Assert.AreEqual(0, Game.Tick);
            Assert.IsFalse(Find("unit-guard").enabledSelf);
            StringAssert.Contains("Tutorial", Find("unit-guard").Q<Label>(className: "unit-state").text);
            Tap("cancel-selection");
            Tap("slot-1");
            Tap("unit-beacon");
            Assert.AreEqual(TutorialStep.WaitForFunds, Guide.Step);
            Assert.IsFalse(Find("withdraw").enabledSelf);
            Tap("slot-0");
            StringAssert.Contains("10", Find("unit-guard").Q<Label>(className: "unit-state").text);
            Tap("start");
            player.Advance(1000);
            Assert.AreEqual(0, Game.Tick);
            Tap("start");
            player.Advance(29.0 / speed);
            Assert.AreEqual(29, Game.Tick);
            Assert.AreEqual(90, Game.Balance);
            UntilStop(speed, single);
            Assert.AreEqual(30, Game.Tick);
            Assert.AreEqual(100, Game.Balance);
            Assert.AreEqual(TutorialStep.PlaceGuard, Guide.Step);
            Tap("start");
            Tap("unit-guard");
            Assert.IsTrue(Game.PlayerPaused && !Guide.PausesClock);
            player.Advance(999);
            Assert.AreEqual(30, Game.Tick);
            Tap("start");
            player.Advance(.5 / speed);
            Assert.AreEqual(30, Game.Tick);
            UntilStop(speed, single);
            Assert.AreEqual(154, Game.Tick);
            Assert.AreEqual(40, Game.Balance);
            Assert.AreEqual(10, Guide.Guard.Life);
            StringAssert.Contains("1/1", Text("lesson-task"));
            player.Advance(400);
            Assert.AreEqual(154, Game.Tick);
            Tap("lesson-confirm");
            player.Advance(.5 / speed);
            Assert.AreEqual(154, Game.Tick);
            UntilStop(speed, single);
            Assert.AreEqual(322, Game.Tick);
            Assert.AreEqual(90, Game.Balance);
            Assert.AreEqual(Phase.Victory, Game.State);
            Assert.AreEqual(TutorialStep.InspectGuard, Guide.Step);
        }

        [TestCase("map", true, 1440)]
        [TestCase("pin", false, 960)]
        [TestCase("list", true, 960)]
        [TestCase("pin", true, 1440)]
        [TestCase("list", false, 1440)]
        public void FreshInspectionAfterVictory(string path, bool chinese, int width)
        {
            Open(chinese, width, true);
            Catalog();
            StartLesson(path == "map");
            player.Advance(0);
            Tap("pin-1");
            Tap("unit-beacon");
            player.Advance(999);
            Tap("slot-0");
            Tap("unit-guard");
            player.Advance(999);
            Assert.AreEqual(TutorialStep.ExplainBlock, Guide.Step);
            Tap("lesson-confirm");
            Layout();
            var held = Find("slot-0");
            var point = held.worldBound.center;
            Pointer(held, point, true);
            player.Advance(999);
            Pointer(held, point, false);
            player.Advance(0);
            Assert.AreEqual(Phase.Victory, Game.State);
            Assert.AreEqual(TutorialStep.InspectGuard, Guide.Step);
            Assert.AreEqual(-1, player.Loadout.Selected);
            Assert.IsFalse(Find("start").enabledSelf || Find("withdraw").enabledSelf);
            StringAssert.DoesNotContain(T("防守成功", "Victory"), Text("prompt"));
            Assert.IsFalse(results.Any(r => r.Kind == PlayerActionKind.InspectGuard));
            Tap("slot-1");
            Assert.AreEqual(PlayerActionIssue.WrongTarget, results.Last().Issue);
            Assert.IsFalse(Guide.ResultReleased);
            if (path == "map")
                Assert.AreEqual(0, player.PointAtBoard(player.ScreenPoint(0), true));
            else Tap(path == "list" ? "slot-0" : "pin-0");
            Assert.AreEqual(PlayerActionKind.InspectGuard, results.Last().Kind);
            Assert.AreEqual(Guide.GuardInstanceId, results.Last().InstanceId);
            Assert.AreEqual(TutorialStep.Summary, Guide.Step);
            Assert.IsFalse(Visible("unit-options") || Visible("withdraw") || Find("start").enabledSelf);
            StringAssert.Contains("#2", Text("selected-slot"));
            foreach (var value in new[] { "6", "0/1", "50", T("若在战中撤回", "In-battle refund"),
                T("战斗已结束，无法撤回", "Cannot withdraw") })
                StringAssert.Contains(value, Text("choice-help"));
            Assert.AreEqual(90, Game.Balance);
            var done = Find("lesson-confirm");
            Tap("lesson-confirm");
            Assert.IsTrue(Guide.ResultReleased);
            Assert.IsNull(done.panel);
            Assert.AreEqual(3, results.Count(r => r.Kind == PlayerActionKind.AdvanceTutorial));
            StringAssert.Contains(T("防守成功", "Victory"), Text("prompt"));
            Assert.AreEqual(T("再来一次", "Play again"), Find("start").text);
            Tap("start");
            Assert.AreEqual(TutorialStep.Briefing, Guide.Step);
            Assert.IsNull(Guide.Guard);
            Assert.IsFalse(Visible("lesson-site"));
            Tap("workshop");
            Assert.IsTrue(player.Studio.InCatalog && player.Studio.Visible);
            Assert.IsNull(Guide);
        }

        [Test]
        public void BriefingTracksCameraAcrossResizeAndResetDiscardsTheOldPress()
        {
            Open(false, 1440, true);
            Catalog();
            Tap("lesson-begin");
            foreach (int width in new[] { 1440, 960 })
            {
                if (width != texture.width) Resize(width);
                player.Advance(0);
                Layout();
                var net = Game.Map.Network;
                void Check(string name, int node)
                {
                    var p = net.Points[node].Position;
                    var screen = view.WorldToScreenPoint(new Vector3(p.X / (float)MapPosition.Scale - Game.Map.Width * .5f,
                        0, Game.Map.Height * .5f - p.Y / (float)MapPosition.Scale));
                    var marker = root.Q(name).worldBound;
                    Assert.AreEqual(screen.x, marker.center.x, 1.5f);
                    Assert.Greater(marker.yMin, texture.height - screen.y);
                    Assert.Less(marker.xMax, root.Q("loadout").worldBound.xMin);
                    Assert.Less(marker.yMax, Find("reset").worldBound.yMin);
                }
                Check("lesson-entry", net.Entrances.Single());
                Check("lesson-core", net.Core);
                Assert.Less(root.Q("lesson").worldBound.xMax, root.Q("loadout").worldBound.xMin);
                Assert.Less(Find("lesson-confirm").worldBound.xMax, root.Q("loadout").worldBound.xMin);
            }
            var confirm = Find("lesson-confirm");
            var at = confirm.worldBound.center;
            Pointer(confirm, at, true);
            var old = Game.Actions;
            player.HandleTrialKeys(false, true);
            Pointer(confirm, at, false);
            Assert.IsNull(confirm.panel);
            Assert.AreNotSame(old, Game.Actions);
            Assert.AreEqual(TutorialStep.Briefing, Guide.Step);
            Tap("lesson-confirm");
            Tap("intel-open");
            Assert.IsTrue(player.HandleTrialKeys(true, true));
            Assert.AreEqual(TutorialStep.Start, Guide.Step);
            Tap("reset");
            Assert.AreEqual(TutorialStep.Briefing, Guide.Step);
            Assert.IsFalse(Game.Actions.OpeningIntelViewed || Visible("intel-panel"));
        }

        [TestCase(TutorialFailure.EarlyVictory, Phase.Victory)]
        [TestCase(TutorialFailure.Defeat, Phase.Defeat)]
        [TestCase(TutorialFailure.TargetLost, Phase.Running)]
        [TestCase(TutorialFailure.CannotDeploy, Phase.Running)]
        [TestCase(TutorialFailure.None, Phase.Victory)]
        public void InMemoryVariantsCanRetryAndReturn(TutorialFailure failure, Phase phase)
        {
            Open();
            Catalog();
            string json = Source(ProjectBuild.QuayDrillAsset);
            json = failure switch
            {
                TutorialFailure.EarlyVictory => json.Replace("Ticks\": 16", "Ticks\": 120").Replace("count\": 4", "count\": 1"),
                TutorialFailure.Defeat => json.Replace("health\": 3", "health\": 1")
                    .Replace("count\": 4", "count\": 12").Replace("interval\": 48", "interval\": 2"),
                TutorialFailure.TargetLost => json.Replace("base:raider", "base:brute")
                    .Replace("count\": 4", "count\": 8").Replace("interval\": 48", "interval\": 140"),
                TutorialFailure.CannotDeploy => json.Replace("210", "110"),
                _ => json.Replace("210", "220")
            };
            player.Attach(Battle.CreateTutorial(Stage.Parse(json), "post", "gate"));
            Tap("lesson-confirm");
            Tap("intel-open");
            Tap("intel-close");
            Tap("start");
            if (Guide.Step == TutorialStep.PlaceBeacon)
            {
                Tap("slot-1");
                Tap("unit-beacon");
                if (failure == TutorialFailure.None) Assert.AreEqual(TutorialStep.PlaceGuard, Guide.Step);
                player.Advance(1500);
                Tap("slot-0");
                Tap("unit-guard");
                player.Advance(1500);
                if (Guide.Step == TutorialStep.ExplainBlock)
                {
                    Tap("lesson-confirm");
                    player.Advance(1500);
                }
            }
            Assert.AreEqual(phase, Game.State);
            Assert.AreEqual(failure, Guide.Failure);
            Assert.AreEqual(failure == TutorialFailure.None ? TutorialStep.InspectGuard : TutorialStep.Recovery, Guide.Step);
            Assert.IsFalse(Guide.ResultReleased);
            Assert.IsNotEmpty(Text("lesson-task"));
            if (phase == Phase.Running) Assert.IsTrue(Game.IsPaused);
            else Assert.IsFalse(Find("start").enabledSelf);
            Tap("reset");
            Assert.AreEqual(TutorialStep.Briefing, Guide.Step);
            Assert.IsNull(Guide.GuardInstanceId);
            Assert.IsEmpty(Game.DeploymentOrder);
            Tap("workshop");
            Assert.IsTrue(player.Studio.Visible);
            Assert.IsNull(Guide);
        }
    }
}
