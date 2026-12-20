using System.IO;
using Hxls.Content;
using Hxls.Editor;
using Hxls.Player;
using Hxls.Simulation;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hxls.Tests
{
    public sealed class Step46TriggerHostTests
    {
        private GameObject host;
        private PanelSettings settings;
        private VisualElement hud;
        private TidewayPlayer player;
        private Battle Game => player.ActiveBattle;

        [SetUp]
        public void SetUp()
        {
            host = new GameObject("Stage triggers") { hideFlags = HideFlags.HideAndDontSave };
            host.SetActive(false);
            settings = Object.Instantiate(AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/_Project/UI/Panel.asset"));
            var document = host.AddComponent<UIDocument>();
            document.panelSettings = settings;
            document.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/_Project/UI/Hud.uxml");
            player = host.AddComponent<TidewayPlayer>();
            host.SetActive(true);
            hud = document.rootVisualElement.Q("battle");
            player.InitializeHud(hud);
            var map = StageDraft.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(ProjectBuild.QuayDrillAsset).text);
            var editor = new DraftEditor(map);
            var rules = new[]
            {
                new TriggerRule("placed", TriggerEvent.Deployed, "post", "<b>post</b>", true, true),
                new TriggerRule("income", TriggerEvent.Income, null, "Income arrived", true, false),
                new TriggerRule("more", TriggerEvent.Income, null, "Next hint", false, false)
            };
            Assert.IsTrue(editor.SetTriggers(rules, out var field), field);
            player.Attach(new Battle(new Stage(map)));
            player.StartTrial(Stage.Parse(editor.Current.ToJson()));
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(host);
            Object.DestroyImmediate(settings);
        }

        private void Submit(string name) => Submit(hud, name);

        private static void Submit(VisualElement parent, string name)
        {
            var button = parent.Q<Button>(name);
            Assert.IsNotNull(button, name);
            Assert.IsTrue(button.enabledInHierarchy && button.style.display.value != DisplayStyle.None, name);
            button.Focus();
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }

        [Test]
        public void StudioAppliesOneUndoableBatchAndRunsTheSavedOrderAfterReopening()
        {
            var path = Path.GetFullPath(Path.Combine(Application.dataPath, "../Temp", "triggers-" + System.Guid.NewGuid().ToString("N")));
            var root = host.GetComponent<UIDocument>().rootVisualElement.Q("studio");
            StageDraft Read(string asset) => StageDraft.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(asset).text);
            void Click(string name) => Submit(root, name);
            try
            {
                var library = new DraftLibrary(path, Path.Combine(path, "game"));
                var studio = new StageStudio(root, Read(ProjectBuild.StageAsset), Read(ProjectBuild.TwinwakeAsset),
                    Read(ProjectBuild.PrismAsset), library, null, player.StartTrial);
                studio.Show();
                Click("home-units");
                Assert.IsFalse(root.Q("home-edit").enabledInHierarchy);
                Click("ul46-enemies");
                Click("ul46-close");
                Assert.IsNull(root.Q("unit-library"));
                Assert.IsTrue(root.Q("home-edit").enabledInHierarchy);

                library.Save(Read(ProjectBuild.QuayDrillAsset).CopyAs(DraftLibrary.NewId()), null);
                Click("home-refresh");
                Click("dir-all");
                Click("home-edit");
                var before = studio.Editor.Current;
                Click("stage-triggers");
                Click("tw46-add");
                Click("tw46-cancel");
                Assert.AreSame(before, studio.Editor.Current);
                Click("stage-triggers");
                Click("tw46-add");
                root.Q<TextField>("tw46-text").value = "Second";
                Click("tw46-add");
                root.Q<TextField>("tw46-text").value = "First";
                root.Q<Toggle>("tw46-pause").value = true;
                Click("tw46-up");
                Click("tw46-apply");
                Assert.IsNull(root.Q("trigger-editor"));
                Assert.AreEqual(2, studio.Editor.Current.Triggers.Count);
                Click("undo");
                Assert.AreSame(before, studio.Editor.Current);
                Click("redo");
                var authored = studio.Editor.Current.ToJson();
                Click("save");
                Assert.IsFalse(studio.Editor.Dirty);
                Click("exit");
                Click("home-refresh");
                Click("home-edit");
                Assert.AreEqual(authored, studio.Editor.Current.ToJson());
                Click("test");
                Submit("start");
                Assert.IsTrue(Game.TriggerPaused);
                Assert.AreEqual("First", Game.PendingTrigger.Rule.Text);
                Submit("lesson-confirm");
                Assert.IsFalse(Game.TriggerPaused);
                Assert.AreEqual("Second", Game.PendingTrigger.Rule.Text);
                Submit("lesson-confirm");
                Assert.IsNull(Game.PendingTrigger);
            }
            finally
            {
                if (Directory.Exists(path)) Directory.Delete(path, true);
            }
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void BatchPausesOnIncomeAndConfirmationDoesNotSpendTheRemainder(int changes)
        {
            for (int i = 0; i < changes; i++) Submit("pace");
            Submit("start");
            var due = Game.NextIncomeTick;
            player.Advance(1000);
            Assert.AreEqual(due, Game.Tick);
            Assert.IsTrue(Game.TriggerPaused);
            Assert.AreEqual(2, Game.PendingTriggerCount);
            StringAssert.Contains("Income arrived", hud.Q<Label>("lesson-task").text);
            Submit("start");
            Assert.IsTrue(Game.PlayerPaused);
            Submit("lesson-confirm");
            Assert.IsFalse(Game.TriggerPaused);
            Assert.IsTrue(Game.IsPaused);
            StringAssert.Contains("Next hint", hud.Q<Label>("lesson-task").text);
            Submit("lesson-confirm");
            Assert.IsNull(Game.PendingTrigger);
            Assert.IsTrue(Game.PlayerPaused);
            Submit("start");
            player.Advance(0);
            Assert.AreEqual(due, Game.Tick);
            player.Advance(1);
            Assert.Greater((long)Game.Tick, due);
        }

        [Test]
        public void FailedObserverDoesNotSpendTheSameStepAgain()
        {
            Submit("start");
            var failure = new System.InvalidOperationException("spawn observer");
            Game.FactCommitted += fact =>
            {
                if (fact.Kind == BattleFactKind.Spawned) throw failure;
            };
            // Advance one tick at a time until the first spawn, independent of the map delay.
            int before = 0;
            Assert.AreSame(failure, Assert.Throws<System.InvalidOperationException>(() =>
            {
                for (int i = 0; i < 500 && Game.State == Phase.Running; i++)
                {
                    if (Game.PendingTrigger != null) Submit("lesson-confirm");
                    before = Game.Tick;
                    player.Advance(1);
                }
            }));
            Assert.AreEqual(before + 1, Game.Tick);
            player.Advance(0);
            Assert.AreEqual(before + 1, Game.Tick);
        }

        [Test]
        public void FaultOnAPausingBatchStillShowsTheHintAndClearsTheRemainder()
        {
            Submit("start");
            var failure = new System.InvalidOperationException("income observer");
            Game.FactCommitted += fact =>
            {
                if (fact.Kind == BattleFactKind.Income) throw failure;
            };
            var due = Game.NextIncomeTick;
            Assert.AreSame(failure, Assert.Throws<System.InvalidOperationException>(() => player.Advance(1000)));
            Assert.AreEqual(due, Game.Tick);
            Assert.IsTrue(Game.TriggerPaused);
            StringAssert.Contains("Income arrived", hud.Q<Label>("lesson-task").text);
            Submit("lesson-confirm");
            Submit("lesson-confirm");
            player.Advance(0);
            Assert.AreEqual(due, Game.Tick);
            player.Advance(1);
            Assert.AreEqual(due + 1, Game.Tick);
        }

        [Test]
        public void DeploymentHintUsesPlainTextAndSiteAndRetryDiscardsTheOldPress()
        {
            Submit("start");
            player.ClickCell(1);
            Submit("unit-beacon");
            var old = Game.PendingTrigger;
            Assert.AreEqual("placed", old.Rule.Id);
            Assert.AreEqual(Game.DeploymentAt(1).InstanceId, old.Fact.SourceId);
            var text = hud.Q<Label>("lesson-task");
            Assert.IsFalse(text.enableRichText || text.parseEscapeSequences);
            StringAssert.Contains("<b>post</b>", text.text);
            Assert.IsTrue(hud.Q("pin-1").ClassListContains("lesson-target"));
            Assert.IsFalse(hud.Q("pin-0").ClassListContains("lesson-target"));
            var prior = hud.Q<Button>("lesson-confirm");
            Submit("reset");
            Assert.IsNull(Game.PendingTrigger);
            Assert.IsFalse(hud.Q("pin-1").ClassListContains("lesson-target"));
            Assert.IsNull(prior.panel);
            Submit("start");
            player.ClickCell(1);
            Submit("unit-beacon");
            Assert.IsFalse(Game.Actions.ConfirmTrigger(old).Accepted);
            Assert.IsTrue(Game.IsPaused);
            Submit("lesson-confirm");
            Assert.IsFalse(Game.IsPaused);
            Assert.IsFalse(hud.Q("pin-1").ClassListContains("lesson-target"));
        }
    }
}
