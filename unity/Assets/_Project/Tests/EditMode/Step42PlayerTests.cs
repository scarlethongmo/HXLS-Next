using System.Collections.Generic;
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
    public sealed class Step42PlayerTests
    {
        private GameObject host;
        private PanelSettings settings;
        private RenderTexture targetTexture;
        private VisualElement hud;
        private TidewayPlayer player;
        private Battle Game => player.ActiveBattle;
        private readonly List<PlayerActionResult> results = new List<PlayerActionResult>();
        private PlayerActionResult Last => results.Last();
        private bool originalLanguage;
        // Test both strings without depending on an OS font in -nographics.
        private static readonly FieldInfo Chinese = typeof(PlayerText).GetField("chinese",
            BindingFlags.Static | BindingFlags.NonPublic);

        [SetUp]
        public void SetUp()
        {
            originalLanguage = (bool)Chinese.GetValue(null);
            results.Clear();
            settings = Object.Instantiate(AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/_Project/UI/Panel.asset"));
            // Match the pickable panel to the HUD even on a small batch-mode back buffer.
            targetTexture = new RenderTexture(960, 600, 0);
            settings.targetTexture = targetTexture;
            host = new GameObject("Battle HUD") { hideFlags = HideFlags.HideAndDontSave };
            var document = host.AddComponent<UIDocument>();
            document.panelSettings = settings;
            document.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/_Project/UI/Hud.uxml");
            hud = document.rootVisualElement.Q("battle");
            player = host.AddComponent<TidewayPlayer>();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(host);
            Object.DestroyImmediate(settings);
            Object.DestroyImmediate(targetTexture);
            Chinese.SetValue(null, originalLanguage);
        }

        private static StageDraft Read(string asset) =>
            StageDraft.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(asset).text);

        private void Open(string asset, bool chinese = false, bool required = false)
        {
            Chinese.SetValue(null, chinese);
            player.InitializeHud(hud);
            player.ActionProcessed += result =>
            {
                Assert.AreSame(Game.Actions, result.Source);
                if (result.Intel != null) Assert.IsTrue(Visible("intel-panel"));
                if (result.Change != null) StringAssert.Contains($"  {Game.Balance} /", Text("balance"));
                results.Add(result);
            };
            player.Attach(new Battle(new Stage(Read(asset)), required));
            Assert.IsEmpty(results);
        }

        private Button Find(string name) => hud.Q<Button>(name);
        private string Text(string name) => hud.Q<Label>(name).text;
        private bool Visible(string name) => hud.Q(name).style.display.value != DisplayStyle.None;
        private static void Submit(Button target)
        {
            using var submit = NavigationSubmitEvent.GetPooled();
            target.SendEvent(submit);
        }

        private void Click(string name)
        {
            var target = Find(name);
            Assert.IsTrue(target.enabledInHierarchy && Visible(name), name);
            target.Focus();
            Submit(target);
        }

        private Vector2 Point(Button target)
        {
            hud.panel.Pick(Vector2.zero);
            // The first geometry event changes the compact class and triggers another layout.
            hud.panel.Pick(Vector2.zero);
            Assert.Greater(target.worldBound.width, 0, target.name);
            return target.worldBound.center;
        }

        private static void Pointer(Button target, Vector2 at, bool down, int count = 1)
        {
            var mouse = new Event { mousePosition = at, button = 0, clickCount = count,
                type = down ? EventType.MouseDown : EventType.MouseUp };
            if (down)
            {
                using var press = PointerDownEvent.GetPooled(mouse);
                target.SendEvent(press);
            }
            else
            {
                using var release = PointerUpEvent.GetPooled(mouse);
                target.SendEvent(release);
            }
        }

        private void Tap(string name, int count = 1)
        {
            var target = Find(name);
            var point = Point(target);
            Assert.AreSame(target, hud.panel.Pick(point), name);
            Pointer(target, point, true, count);
            Pointer(target, point, false, count);
        }

        [Test]
        public void DirectStartIgnoresDoublePressThenAllowsPauseAndResume()
        {
            Open(ProjectBuild.QuayDrillAsset);
            Assert.IsFalse(Game.Actions.OpeningIntelViewed);
            Tap("start");
            Tap("start", 2);
            Assert.AreEqual(Phase.Running, Game.State);
            Assert.IsFalse(Game.IsPaused || Game.Actions.OpeningIntelViewed);
            Assert.AreEqual(1, results.Count);
            Assert.AreEqual(PlayerActionKind.ConfirmStart, Last.Kind);
            Assert.IsEmpty(Game.DeploymentOrder);
            Assert.AreEqual(0, Game.Tick);
            Tap("start");
            Assert.IsTrue(Game.IsPaused);
            Click("start");
            Assert.IsFalse(Game.IsPaused);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void OpeningConditionOnlyUnlocksAfterViewAndResets(bool chinese)
        {
            Open(ProjectBuild.QuayDrillAsset, chinese, true);
            Game.Actions.QueryIntel();
            player.Advance(100);
            Click("slot-1");
            Click("unit-beacon");
            var tower = Game.DeploymentAt(1);
            Game.Start();
            Click("start");
            Assert.AreEqual(PlayerActionIssue.IntelRequired, Last.Issue);
            Assert.AreEqual(chinese ? "请先查看敌情" : "View enemy intel first", Text("prompt"));
            Assert.AreEqual(Phase.Planning, Game.State);
            Click("intel-open");
            Assert.IsTrue(Game.Actions.OpeningIntelViewed);
            Assert.AreEqual(Phase.Planning, Game.State);
            StringAssert.Contains("ferry", Text("intel-group-0"));
            Assert.IsTrue(player.HandleTrialKeys(true, true));
            Assert.IsFalse(Visible("intel-panel"));
            Assert.AreSame(tower, Game.DeploymentAt(1));
            Click("start");
            Assert.IsTrue(Last.Accepted);
            Assert.AreEqual(Phase.Running, Game.State);
            Assert.AreEqual(90, Game.Balance);
            Assert.AreEqual(0, Game.Tick);
            Click("intel-open");
            Assert.IsTrue(player.HandleTrialKeys(false, true));
            Assert.IsFalse(Visible("intel-panel") || Game.Actions.OpeningIntelViewed);
            Assert.AreEqual(210, Game.Balance);
            Assert.AreEqual(0, player.Loadout.Selected);
            Click("start");
            Assert.AreEqual(PlayerActionIssue.IntelRequired, Last.Issue);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void MoonhookShowsAllFourGroupsInOrderAndBlocksUnderlyingControls(bool chinese)
        {
            Open(ProjectBuild.MoonhookAsset, chinese);
            Click("slot-2");
            Assert.AreEqual(chinese ? "查看敌情" : "Enemy intel", Find("intel-open").text);
            Tap("intel-open");
            Assert.AreEqual(2, results.Count);
            Assert.AreEqual(PlayerActionKind.ViewIntel, Last.Kind);
            StringAssert.Contains("1 / 1", Text("intel-heading"));
            StringAssert.Contains("9", Text("intel-summary"));
            StringAssert.Contains("p1", Find("intel-entry-0").text);
            var rows = hud.Q("intel-groups").Children().Cast<Label>().ToArray();
            Assert.AreEqual(4, rows.Length);
            var names = chinese ? new[] { "重装兵", "突袭兵", "滑翔机", "攻击机" }
                : new[] { "Brute", "Raider", "Glider", "Striker" };
            for (int i = 0; i < rows.Length; i++)
            {
                Assert.AreEqual("intel-group-" + i, rows[i].name);
                Assert.IsFalse(rows[i].enableRichText);
                StringAssert.Contains(names[i] + " × " + (i == 2 ? 3 : 2), rows[i].text);
                StringAssert.Contains(i < 2 ? T("地面", "Ground") : T("空中", "Air"), rows[i].text);
                StringAssert.Contains(i < 2 ? "Dike  [path1]" : "Arc  [path2]", rows[i].text);
                StringAssert.Contains("p1", rows[i].text);
            }
            foreach (var name in new[] { "start", "reset", "workshop", "slot-0", "unit-beacon", "cancel-selection" })
            {
                Assert.IsFalse(Find(name).enabledInHierarchy, name);
                Assert.IsFalse(Find(name).canGrabFocus, name);
            }
            Assert.AreEqual(-1, player.PointAtBoard(Vector2.zero, true));
            player.ClickCell(0);
            Assert.AreEqual(2, results.Count);
            Assert.AreEqual(2, player.Loadout.Selected);
            Assert.IsEmpty(Game.DeploymentOrder);
            // NavigationSubmit is dispatched to the focused element by the runtime panel.
            Assert.AreSame(Find("intel-close"), hud.focusController.focusedElement);
            Submit(Find("start"));
            Assert.IsFalse(Visible("intel-panel"));
            Assert.AreSame(Find("intel-open"), hud.focusController.focusedElement);
            Assert.AreEqual(-1, player.PointAtBoard(Vector2.zero, true));
            Assert.AreEqual(2, player.Loadout.Selected);
            Assert.AreEqual(2, results.Count);
            Assert.AreEqual(Phase.Planning, Game.State);
            Click("intel-open");
            Tap("intel-close");
            Assert.IsFalse(Visible("intel-panel"));
        }

        private void Lineup()
        {
            Click("unit-snare");
            Click("slot-1");
            Click("unit-beacon");
            Click("slot-2");
            Click("unit-beacon");
        }

        [Test]
        public void BellportPreservesNorthDuringDelayAndDoesNotBookAutomaticViews()
        {
            Open(ProjectBuild.BellportAsset);
            Lineup();
            Click("intel-open");
            Click("intel-entry-0");
            Assert.AreEqual("north", Last.Intel.EntranceId);
            Assert.AreEqual(3, Last.Intel.Count);
            CollectionAssert.AreEqual(new[] { "intel-group-0", "intel-group-2" },
                hud.Q("intel-groups").Children().Select(row => row.name));
            Click("intel-entry-1");
            Assert.AreEqual(2, Last.Intel.Count);
            Click("intel-all");
            Assert.AreEqual(5, Last.Intel.Count);
            Click("intel-close");
            Click("start");
            Click("intel-open");
            Click("intel-entry-0");
            int before = results.Count;
            player.Advance(380);
            Assert.AreEqual(425, Game.WaveStartTick);
            Assert.AreEqual(5, Game.Spawned);
            StringAssert.Contains("2 / 2", Text("intel-heading"));
            StringAssert.Contains("6", Text("intel-summary"));
            StringAssert.Contains("4", Text("intel-summary"));
            StringAssert.Contains("bridge", Text("intel-group-0"));
            StringAssert.Contains("ridge", Text("intel-group-2"));
            Assert.IsTrue(Find("intel-entry-0").ClassListContains("current"));
            Assert.AreEqual(before, results.Count);
            Click("intel-close");
            Click("start");
            Click("intel-open");
            Click("intel-entry-1");
            Assert.AreEqual(1, Last.WaveIndex);
            player.Advance(100);
            Assert.AreEqual(380, Game.Tick);
            Assert.IsTrue(Game.IsPaused);
            Click("intel-close");
            Assert.IsTrue(Game.IsPaused);
        }

        [Test]
        public void TwinwakeEmptySouthBecomesFourWithoutCountingAView()
        {
            Open(ProjectBuild.TwinwakeAsset);
            Lineup();
            Click("start");
            Click("intel-open");
            Click("intel-entry-1");
            Assert.AreEqual(PlayerActionIssue.NoGroups, Last.Issue);
            Assert.IsFalse(Game.Actions.OpeningIntelViewed);
            Assert.AreEqual(0, Last.Intel.Count);
            StringAssert.Contains("0", Text("intel-summary"));
            Assert.IsNotNull(hud.Q("intel-empty"));
            int before = results.Count;
            for (int i = 0; i < 700 && Game.WaveIndex == 0; i++) player.Advance(1);
            Assert.IsNull(hud.Q("intel-empty"));
            StringAssert.Contains("4", Text("intel-summary"));
            StringAssert.Contains("south", Text("intel-group-1"));
            Assert.AreEqual(before, results.Count);
            player.Advance(1000);
            Assert.AreEqual(Phase.Victory, Game.State);
            Assert.IsFalse(Visible("intel-panel") || Find("intel-open").enabledSelf || Find("slot-0").enabledSelf);
            Click("start");
            Assert.AreEqual(Phase.Planning, Game.State);
            Assert.IsEmpty(Game.DeploymentOrder);
            Click("intel-open");
            Assert.IsNull(Last.Intel.EntranceId);
        }

        [Test]
        public void QuayBoardPinAndListSelectOnceAndDeselectDoesNotSell()
        {
            Open(ProjectBuild.QuayDrillAsset);
            Assert.AreEqual(0, player.Loadout.Selected);
            player.ClickCell(-1);
            Assert.IsEmpty(results);
            player.ClickCell(0);
            Assert.AreEqual("gate", Last.SiteId);
            // Supply a projection in lieu of a 3D camera on this runtime panel.
            var pin = Find("pin-1");
            pin.style.display = DisplayStyle.Flex;
            pin.style.left = 300;
            pin.style.top = 200;
            Tap("pin-1");
            Assert.AreEqual("post", Last.SiteId);
            Click("slot-1");
            Assert.AreEqual(3, results.Count);
            Assert.IsTrue(results.All(r => r.Kind == PlayerActionKind.SelectSite));
            Assert.AreEqual(210, Game.Balance);
            Click("unit-beacon");
            var post = Game.DeploymentAt(1);
            Assert.AreEqual(post.InstanceId, Last.InstanceId);
            Click("slot-0");
            var card = Find("unit-guard");
            Assert.IsFalse(card.enabledSelf);
            StringAssert.Contains("10", card.Q<Label>(className: "unit-state").text);
            Assert.IsTrue(player.Loadout.HoverPanel(Point(card)));
            Assert.AreSame(Roster.Guard, player.Loadout.Preview);
            Tap("unit-guard");
            Assert.AreEqual(5, results.Count);
            Click("slot-1");
            Assert.AreEqual(post.InstanceId, Last.InstanceId);
            player.Loadout.HoverPanel(Point(Find("unit-beacon")));
            Click("cancel-selection");
            Assert.AreEqual(PlayerActionKind.CancelSelection, Last.Kind);
            Assert.AreEqual("post", Last.SiteId);
            Assert.IsNull(player.Loadout.Preview);
            Assert.IsFalse(Visible("unit-options") || Find("cancel-selection").enabledSelf);
            Assert.AreSame(post, Game.DeploymentAt(1));
            Assert.AreEqual(90, Game.Balance);
            Click("start");
            player.Advance(30);
            Assert.AreEqual(-1, player.Loadout.Selected);
            Assert.AreSame(post, Game.DeploymentAt(1));
            Click("slot-0");
            Click("unit-guard");
            Assert.AreEqual(0, Game.Balance);
        }

        [Test]
        public void PausedReplacementAndWithdrawalReportTheCommittedInstance()
        {
            Open(ProjectBuild.BellportAsset);
            Click("slot-1");
            Click("unit-beacon");
            Assert.AreEqual(DeploymentChange.Placed, Last.Change);
            long? old = Last.InstanceId;
            Click("slot-2");
            Click("unit-beacon");
            Assert.AreEqual("south", Last.SiteId);
            Click("start");
            Click("start");
            Click("slot-1");
            Assert.AreEqual(old, Last.InstanceId);
            Click("unit-watch");
            Assert.AreEqual(DeploymentChange.Replaced, Last.Change);
            Assert.AreEqual("north", Last.SiteId);
            Assert.AreEqual(Roster.Watch.Id, Last.DefenderId);
            long? current = Last.InstanceId;
            Assert.AreNotEqual(old, current);
            Assert.AreEqual(Game.DeploymentAt(1).InstanceId, current);
            CollectionAssert.AreEqual(new[] { 1, 2 }, Game.DeploymentOrder);
            int balance = Game.Balance;
            Click("withdraw");
            Assert.AreEqual(DeploymentChange.Withdrawn, Last.Change);
            Assert.AreEqual(current, Last.InstanceId);
            Assert.AreEqual(balance + 70, Game.Balance);
            Assert.IsNull(Game.DeploymentAt(1));
            Assert.IsTrue(Game.IsPaused);
        }

        [Test]
        public void RetiredButtonsAndHeldPointersCannotActOnTheNextRun()
        {
            Open(ProjectBuild.QuayDrillAsset);
            var old = Game;
            var buttons = new[] { "start", "slot-1", "unit-guard", "reset", "intel-open" }.Select(Find).ToArray();
            var point = Point(buttons[2]);
            Pointer(buttons[2], point, true);
            player.Attach(new Battle(old.Map));
            Pointer(buttons[2], point, false);
            foreach (var button in buttons)
            {
                Assert.IsNull(button.panel);
                Submit(button);
            }
            Assert.IsEmpty(results);
            Assert.AreEqual(210, old.Balance);
            Assert.AreEqual(210, Game.Balance);
            Assert.IsFalse(Game.Actions.OpeningIntelViewed);
            Click("intel-open");
            var filter = Find("intel-entry-0");
            var actions = Game.Actions;
            Game.Reset();
            player.Advance(0);
            Assert.AreNotSame(actions, Game.Actions);
            Assert.IsFalse(Visible("intel-panel"));
            Assert.IsNull(filter.panel);
            Submit(filter);
            Assert.AreEqual(1, results.Count);
            Assert.IsFalse(Game.Actions.OpeningIntelViewed);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ReselectingAfterCancelOrCasualtyCannotReviveHeldCard(bool casualty)
        {
            Open(ProjectBuild.TidegateAsset);
            if (casualty)
            {
                var editor = new DraftEditor(Read(ProjectBuild.TidegateAsset));
                editor.SketchSettings("Combat", 16, 10);
                editor.SetGroup(0, 0, 0, 1, 1, 0);
                editor.SetGroupEnemy(0, 0, "base:brute");
                player.Attach(new Battle(new Stage(editor.Current)));
                Click("unit-guard");
                Click("start");
            }
            var card = Find("unit-snare");
            var at = Point(card);
            Pointer(card, at, true);
            // Inject the selection change independently of the captured mouse pointer.
            if (casualty) player.Advance(255);
            else player.Loadout.CancelSelection();
            Assert.AreEqual(-1, player.Loadout.Selected);
            player.ClickCell(0);
            Assert.AreEqual(PlayerActionKind.SelectSite, Last.Kind);
            int before = results.Count;
            Pointer(card, at, false);
            Assert.AreEqual(before, results.Count);
            Assert.IsEmpty(Game.DeploymentOrder);
            Assert.IsTrue(card.enabledInHierarchy, $"selected={player.Loadout.Selected}, balance={Game.Balance}, state={Game.State}");
            Tap("unit-snare");
            Assert.AreEqual(DeploymentChange.Placed, Last.Change);
        }

        [Test]
        public void GridKeepsToggleStartPaceAndResetWithoutRoadControls()
        {
            Open(ProjectBuild.StageAsset);
            player.StartTrial(Game.Map);
            Assert.IsFalse(Visible("intel-open") || Visible("loadout"));
            player.ClickCell(21);
            Assert.IsNotNull(Game.DeploymentAt(21));
            player.ClickCell(21);
            Assert.IsEmpty(Game.DeploymentOrder);
            Click("start");
            Click("pace");
            player.Advance(5);
            Click("pace");
            player.Advance(5);
            Assert.AreEqual(30, Game.Tick);
            Click("start");
            player.Advance(5);
            Assert.AreEqual(30, Game.Tick);
            Click("reset");
            Assert.AreEqual(Phase.Planning, Game.State);
            Assert.AreEqual(0, Game.Tick);
            Assert.AreEqual(1, results.Count);
        }
    }
}
