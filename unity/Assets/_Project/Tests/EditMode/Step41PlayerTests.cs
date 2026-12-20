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
    public sealed class Step41PlayerTests
    {
        private const string Quay = ProjectBuild.QuayDrillAsset;
        private GameObject host;
        private PanelSettings settings;
        private VisualElement hud;
        private LoadoutPanel panel;
        private Battle battle;

        [SetUp]
        public void SetUp()
        {
            // Use an isolated runtime panel so submit and hover work without an editor window.
            settings = Object.Instantiate(AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/_Project/UI/Panel.asset"));
            host = new GameObject("Test HUD") { hideFlags = HideFlags.HideAndDontSave };
            var document = host.AddComponent<UIDocument>();
            document.panelSettings = settings;
            document.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/_Project/UI/Hud.uxml");
            hud = document.rootVisualElement.Q("battle");
            hud.style.width = 960;
            hud.style.height = 600;
            panel = new LoadoutPanel(hud, Refresh);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(host);
            Object.DestroyImmediate(settings);
        }

        private static StageDraft Read(string asset) =>
            StageDraft.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(asset).text);

        private void Open(StageDraft draft)
        {
            battle = new Battle(new Stage(draft));
            Refresh();
        }

        private void Refresh() => panel.Refresh(battle);
        private Button ButtonOf(string name) => hud.Q<Button>(name);
        private string Help => hud.Q<Label>("choice-help").text;
        private static string State(Button card) => card.Q<Label>(className: "unit-state").text;

        private void Funds(int expected)
        {
            Assert.AreEqual(expected, battle.Balance);
            StringAssert.EndsWith($"  {expected} / 2400", hud.Q<Label>("balance").text);
        }

        private void Click(string name)
        {
            var button = ButtonOf(name);
            Assert.IsTrue(button.enabledInHierarchy, name);
            Assert.AreEqual(DisplayStyle.Flex, button.style.display.value, name);
            button.Focus();
            using var submit = NavigationSubmitEvent.GetPooled();
            button.SendEvent(submit);
        }

        private Vector2 Hover(string name, Defender expected)
        {
            hud.panel.Pick(Vector2.zero); // Resolve pending display and layout changes.
            var bounds = ButtonOf(name).worldBound;
            Assert.Greater(bounds.width, 0);
            Assert.IsTrue(panel.HoverPanel(bounds.center));
            Assert.AreSame(expected, panel.Preview);
            return bounds.center;
        }

        [Test]
        public void QuayStartsEmptyAndUnlocksDuelistOnlyAfterThirtyRunningTicks()
        {
            Open(Read(Quay));
            Funds(210);
            Assert.IsNull(ButtonOf("unit-snare"));
            Assert.IsNull(ButtonOf("unit-watch"));
            Assert.AreEqual(2, hud.Query<Button>(className: "unit-card").ToList().Count);
            battle.Start();
            Refresh();
            Assert.AreEqual(Phase.Running, battle.State);
            Assert.IsEmpty(battle.DeploymentOrder);
            Funds(210);

            Click("slot-1");
            var denied = battle.QuoteDeploy(1, Roster.Watch);
            Assert.AreEqual(PlacementIssue.NotInRoster, denied.Placement);
            Assert.IsNull(denied.Trade);
            Assert.AreEqual(T("本关不可用", "Not in this roster"), LoadoutPanel.Reason(denied));
            Assert.IsFalse(battle.Deploy(1, Roster.Watch));
            Funds(210);
            Click("unit-beacon");
            var beacon = battle.DeploymentAt(1);
            Assert.IsNotNull(beacon);
            Assert.IsFalse(ButtonOf("unit-beacon").enabledSelf);
            Assert.IsFalse(battle.Deploy(1, Roster.Watch));
            Funds(90);

            Click("slot-0");
            for (int i = 0; i < 29; i++) battle.Step();
            Refresh();
            var guard = ButtonOf("unit-guard");
            Assert.IsFalse(guard.enabledSelf);
            Assert.IsTrue(guard.ClassListContains("short"));
            Assert.AreEqual(T("差 10", "Short 10"), State(guard));
            Assert.IsFalse(battle.Deploy(0, Roster.Guard));
            Hover("unit-guard", Roster.Guard);
            battle.SetPaused(true);
            battle.Step();
            Refresh();
            Assert.IsNull(panel.Preview);
            Assert.IsNull(battle.UnitAt(0));
            Assert.IsFalse(guard.enabledSelf);
            Assert.AreEqual(29, battle.Tick);
            Funds(90);

            battle.SetPaused(false);
            battle.Step();
            Refresh();
            Assert.AreEqual(30, battle.Tick);
            Funds(100);
            Assert.IsTrue(guard.enabledSelf);
            Assert.IsFalse(guard.ClassListContains("short"));
            Assert.AreEqual(T("部署", "Deploy"), State(guard));
            Click("unit-guard");
            var duelist = battle.DeploymentAt(0);
            Assert.IsNotNull(duelist);
            Assert.IsFalse(guard.enabledSelf);
            Assert.IsTrue(guard.ClassListContains("equipped"));
            Assert.IsFalse(battle.Deploy(0, Roster.Guard));
            Assert.AreSame(duelist, battle.DeploymentAt(0));
            Assert.AreSame(beacon, battle.DeploymentAt(1));
            Funds(0);
        }

        [Test]
        public void PlanningPurchaseSurvivesStartAndBothRetryPathsRestoreQuay()
        {
            Open(Read(Quay));
            Click("slot-1");
            Click("unit-beacon");
            Funds(90);
            StringAssert.Contains("210", Help);
            StringAssert.Contains("+120", ButtonOf("withdraw").text);
            var beacon = battle.DeploymentAt(1);
            battle.Start();
            Refresh();
            Assert.AreSame(beacon, battle.DeploymentAt(1));
            Funds(90);
            StringAssert.Contains("+60", ButtonOf("withdraw").text);
            battle.SetPaused(true);
            Refresh();
            Click("withdraw");
            Funds(150);
            Assert.IsNull(battle.UnitAt(1));
            Click("unit-beacon");
            Funds(30);
            Hover("unit-beacon", Roster.Beacon);
            battle.Reset();
            Refresh();
            Assert.IsNull(panel.Preview);
            Assert.AreEqual(0, panel.Selected);
            Assert.IsEmpty(battle.DeploymentOrder);
            Funds(210);
            Click("unit-guard");
            var previous = battle;
            Open(Read(Quay));
            Funds(210);
            Assert.IsEmpty(battle.DeploymentOrder);
            Assert.IsTrue(ButtonOf("unit-guard").enabledSelf);
            Assert.AreEqual(110, previous.Balance);
        }

        [Test]
        public void EmptyTerrainClearsOldCardTargetsAndCanSwitchBackToFullRoster()
        {
            Open(Read(ProjectBuild.TidegateAsset));
            Click("slot-1");
            var watch = ButtonOf("unit-watch");
            var at = Hover("unit-watch", Roster.Watch);
            var editor = new DraftEditor(Read(Quay));
            Assert.AreEqual(StageRuleIssue.None, editor.SetRules(140, new[] { Roster.Guard.Id }));
            Open(editor.Current);
            Assert.IsNull(panel.Preview);
            Assert.IsNull(watch.parent);
            Assert.IsFalse(watch.enabledSelf);
            Click("slot-1");
            panel.HoverPanel(at);
            Assert.IsNull(panel.Preview);
            Assert.AreEqual(DisplayStyle.None, hud.Q("unit-options").style.display.value);
            Assert.IsFalse(ButtonOf("withdraw").enabledSelf);
            Assert.IsFalse(ButtonOf("unit-guard").enabledSelf);
            StringAssert.Contains(T("没有适合此地形", "No units in this roster"), Help);
            Funds(140);
            Click("slot-0");
            Click("unit-guard");
            Funds(40);
            Open(Read(ProjectBuild.TidegateAsset));
            Funds(400);
            Assert.AreEqual(4, hud.Query<Button>(className: "unit-card").ToList().Count);
            Assert.IsTrue(ButtonOf("unit-snare").enabledSelf && ButtonOf("unit-guard").enabledSelf);
            Click("slot-1");
            Assert.IsTrue(ButtonOf("unit-beacon").enabledSelf && ButtonOf("unit-watch").enabledSelf);
            Assert.AreNotSame(watch, ButtonOf("unit-watch"));
            Assert.AreEqual(T("点地图或编号选位，点卡片部署。", "Pick a site, then a unit."), Help);
            Click("unit-beacon");
            StringAssert.Contains("-20", State(ButtonOf("unit-watch")));
            Click("unit-watch");
            Funds(260);
            Open(Read(ProjectBuild.StageAsset));
            Funds(400);
            Assert.IsFalse(panel.Visible);
            Assert.AreEqual(-1, panel.Selected);
            Assert.IsNull(ButtonOf("unit-watch"));
            Assert.IsEmpty(Help);
        }

        [TestCase(ProjectBuild.TidegateAsset, -1, "base:guard", true)]
        [TestCase(ProjectBuild.TidegateAsset, 0, "base:guard", false)]
        [TestCase("Packages/com.hxls.examples/crosswind.json", 1, "base:beacon", false)]
        [TestCase("Packages/com.hxls.examples/crosswind.json", 1, "base:guard", true)]
        public void AdviceRequiresAnActualSiteEvenWhenFundsAreLow(string asset, int remove, string unit, bool matches)
        {
            var editor = new DraftEditor(Read(asset));
            if (remove >= 0) Assert.AreEqual(RouteIssue.None, editor.RemoveSite(remove));
            Assert.AreEqual(StageRuleIssue.None, editor.SetRules(0, new[] { unit }));
            Open(StageDraft.Parse(editor.Current.ToJson()));
            if (remove < 0)
            {
                Click("slot-1");
                StringAssert.Contains(T("换个站位", "another site"), Help);
                Click("slot-0");
            }
            if (matches)
            {
                Hover("unit-guard", Roster.Guard);
                StringAssert.DoesNotContain(LoadoutPanel.NoMatchingSite, TidewayPlayer.RoadPrompt(battle));
            }
            else
            {
                StringAssert.Contains(T("回工坊", "Studio"), Help);
                Assert.AreEqual(LoadoutPanel.NoMatchingSite, TidewayPlayer.RoadPrompt(battle));
            }
            battle.Start();
            for (int i = 0; i < 5000 && battle.State == Phase.Running; i++) battle.Step();
            Assert.AreEqual(Phase.Defeat, battle.State);
            string result = TidewayPlayer.RoadPrompt(battle);
            StringAssert.DoesNotContain(T("航线附近", "flight path"), result);
            if (!matches) StringAssert.Contains(LoadoutPanel.NoMatchingSite, result);
        }

        [Test]
        public void UnaffordableTowerPreviewsOnlyOnItsOwnSiteAndTradingClosesAtTheEnd()
        {
            var editor = new DraftEditor(Read(Quay));
            Assert.AreEqual(StageRuleIssue.None, editor.SetRules(0, new[] { Roster.Beacon.Id }));
            Open(editor.Current);
            Click("slot-1");
            Assert.IsFalse(ButtonOf("unit-beacon").enabledSelf);
            Assert.AreEqual(T("差 120", "Short 120"), State(ButtonOf("unit-beacon")));
            var at = Hover("unit-beacon", Roster.Beacon);
            Click("slot-0");
            Assert.IsNull(panel.Preview);
            panel.HoverPanel(at);
            Assert.IsNull(panel.Preview);
            Click("slot-1");
            battle.Start();
            Refresh();
            Hover("unit-beacon", Roster.Beacon);
            for (int i = 0; i < 2000 && battle.State == Phase.Running; i++) battle.Step();
            Refresh();
            Assert.AreNotEqual(Phase.Running, battle.State);
            Assert.IsNull(panel.Preview);
            Assert.AreEqual(-1, panel.Selected);
            Assert.IsFalse(ButtonOf("slot-1").ClassListContains("current"));
            Assert.IsFalse(ButtonOf("unit-beacon").enabledSelf);
            Assert.IsFalse(ButtonOf("withdraw").enabledSelf);
            Assert.AreEqual(T("战斗结束，无法调整部署。", "Battle over. Trading closed."), Help);
        }
    }
}
