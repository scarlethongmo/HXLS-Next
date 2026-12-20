using System;
using System.IO;
using System.Linq;
using Hxls.Content;
using Hxls.Simulation;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed class Step44C1TutorialTests
    {
        private static string Sample() =>
            File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, "forkwatch.json"));

        [Test]
        public void ForkwatchRoundTripsAndClearsToTheMinimumVersion()
        {
            string json = Sample();
            Assert.That(StageDraft.TryParse(json, out var draft, out int version, out var problem));
            Assert.That(version, Is.EqualTo(9));
            Assert.That(problem, Is.Null);
            Assert.That(JToken.DeepEquals(JObject.Parse(json), JObject.Parse(draft.ToJson())));
            var copy = StageDraft.Parse(draft.CopyAs("user:copy").ToJson());
            var plan = new Stage(copy).Tutorial;
            Assert.That(plan, Is.SameAs(copy.Tutorial));
            Assert.That((plan.EntryId, plan.CoreId, plan.PlatformSiteId, plan.GroundSiteId),
                Is.EqualTo(("jetty", "vault", "platform1", "ground1")));
            Assert.That((copy.SitePosition(3).X, copy.SitePosition(3).Y), Is.EqualTo((620, 270)));

            var editor = new DraftEditor(copy);
            Assert.That(editor.ClearTutorial(), Is.EqualTo(TutorialEditIssue.None));
            var ordinary = JObject.Parse(editor.Current.ToJson());
            Assert.That((int)ordinary["formatVersion"], Is.EqualTo(8));
            Assert.That(ordinary.ContainsKey("tutorial"), Is.False);
            editor.Undo();
            var defaults = StageRules.Default;
            Assert.That(editor.SetRules(defaults.InitialBalance, defaults.DefenderIds), Is.EqualTo(StageRuleIssue.None));
            var encoded = JObject.Parse(editor.Current.ToJson());
            Assert.That((int)encoded["formatVersion"], Is.EqualTo(9));
            Assert.That((int)encoded["rules"]["initialBalance"], Is.EqualTo(defaults.InitialBalance));
            Assert.That(Stage.Parse(encoded.ToString()).Tutorial.Summary, Is.EqualTo(plan.Summary));
            Assert.That(editor.ClearTutorial(), Is.EqualTo(TutorialEditIssue.None));
            Assert.That(StageDraft.TryParse(editor.Current.ToJson(), out var old, out version));
            Assert.That(version, Is.EqualTo(4));
            Assert.That(old.Tutorial, Is.Null);
        }

        [Test]
        public void ConfiguredBattleUsesTheLiveIncomeBlockAndInspectionGates()
        {
            var map = Stage.Parse(Sample());
            var battle = Battle.CreateTutorial(map);
            var actions = battle.Actions;
            var lesson = battle.Tutorial;
            void RunTo(TutorialStep expected, int tick)
            {
                Assert.That(battle.IsPaused, Is.False);
                for (int i = 0; i < 1000 && battle.State == Phase.Running && !battle.IsPaused; i++)
                    battle.Step();
                Assert.That((lesson.Step, battle.Tick), Is.EqualTo((expected, tick)));
            }

            Assert.That(lesson.Plan, Is.SameAs(map.Tutorial));
            Assert.That(actions.AdvanceTutorial(TutorialStep.Briefing).Accepted);
            Assert.That(actions.ViewIntel(0, "bluff").Accepted);
            Assert.That(lesson.Step, Is.EqualTo(TutorialStep.Start));
            Assert.That(actions.ConfirmStart().Accepted);
            Assert.That(lesson.Step, Is.EqualTo(TutorialStep.PlaceBeacon));
            Assert.That(actions.Deploy(0, Roster.Beacon).Accepted, Is.False);
            Assert.That(actions.Deploy(2, Roster.Beacon).Accepted);
            Assert.That(lesson.Step, Is.EqualTo(TutorialStep.WaitForFunds));
            RunTo(TutorialStep.PlaceGuard, 30);
            Assert.That(actions.Deploy(1, Roster.Guard).Accepted, Is.False);
            var guard = actions.Deploy(3, Roster.Guard);
            Assert.That(guard.Accepted);
            Assert.That(lesson.Step, Is.EqualTo(TutorialStep.WaitForBlock));
            RunTo(TutorialStep.ExplainBlock, 163);
            Assert.That((lesson.Guard.Occupied, lesson.Guard.Capacity), Is.EqualTo((1, 1)));
            Assert.That(actions.AdvanceTutorial(TutorialStep.ExplainBlock).Accepted);
            Assert.That(lesson.Step, Is.EqualTo(TutorialStep.Observe));
            RunTo(TutorialStep.InspectGuard, 352);
            Assert.That((battle.State, battle.Health, lesson.Guard.Life, battle.Balance),
                Is.EqualTo((Phase.Victory, 3, 6, 100)));
            Assert.That(lesson.ResultReleased, Is.False);
            Assert.That(actions.InspectGuard(3, guard.InstanceId.Value).Accepted);
            Assert.That(lesson.Step, Is.EqualTo(TutorialStep.Summary));
            Assert.That(actions.AdvanceTutorial(TutorialStep.Summary).Accepted);
            Assert.That(lesson.ResultReleased);
            Assert.That(actions.AdvanceTutorial(TutorialStep.Summary).Accepted, Is.False);
            battle.Reset();
            Assert.That(battle.Tutorial.Plan, Is.SameAs(map.Tutorial));
            Assert.That(battle.Tutorial.Step, Is.EqualTo(TutorialStep.Briefing));
            Assert.That(battle.Tutorial.GuardInstanceId, Is.Null);
        }

        [Test]
        public void OnlyTheConfiguredFactoryConsumesThePlan()
        {
            var map = Stage.Parse(Sample());
            var free = new Battle(map);
            Assert.That(free.Tutorial, Is.Null);
            Assert.That(free.Deploy(3, Roster.Guard));
            Assert.That(new Battle(map, true).Tutorial, Is.Null);
            var explicitRun = Battle.CreateTutorial(map, "spare", "ramp");
            Assert.That(explicitRun.Tutorial.Plan, Is.Null);
            Assert.That((explicitRun.Tutorial.PlatformSiteId, explicitRun.Tutorial.GroundSiteId),
                Is.EqualTo(("spare", "ramp")));
            var editor = new DraftEditor(StageDraft.Parse(Sample()));
            editor.ClearTutorial();
            var plain = new Stage(editor.Current);
            Assert.That(Battle.CreateTutorial(plain, "platform1", "ground1").Tutorial.Plan, Is.Null);
            Assert.Throws<ArgumentNullException>(() => Battle.CreateTutorial(null));
            Assert.Throws<ArgumentException>(() => Battle.CreateTutorial(plain));
        }

        [TestCase("rules")]
        [TestCase("tutorial")]
        [TestCase("tutorial.platform")]
        [TestCase("tutorial.summary")]
        [TestCase("formatVersion")]
        public void BrokenFilesHaveNoDraftOrSourceVersion(string path)
        {
            var doc = JObject.Parse(Sample());
            bool future = path == "formatVersion";
            if (future) doc[path] = 10;
            else doc.SelectToken(path).Parent.Remove();
            Assert.That(StageDraft.TryParse(doc.ToString(), out var draft, out int version, out var problem), Is.False);
            Assert.That(draft, Is.Null);
            Assert.That(version, Is.Zero);
            Assert.That(problem.FieldPath, Is.EqualTo(path));
            Assert.That(problem.Code, Is.EqualTo(future ? DraftProblemCode.UnsupportedVersion : DraftProblemCode.InvalidData));
        }

        [Test]
        public void LiteralNotesAndUnassignedSitesAreEditableButReplacementCharactersAreRejected()
        {
            var editor = new DraftEditor(StageDraft.Parse(Sample()));
            TutorialEditIssue Apply(string note, out string field) => editor.SetTutorial("jetty", "vault",
                "platform1", null, "  <b>🌊</b>  ", "", "", note, "", out field);
            Assert.That(Apply("\ufffd", out var path), Is.EqualTo(TutorialEditIssue.InvalidNote));
            Assert.That(path, Is.EqualTo("tutorial.block"));
            Assert.That(editor.Dirty, Is.False);
            Assert.That(Apply("2026-01-01T10:00:00Z", out path), Is.EqualTo(TutorialEditIssue.None));
            Assert.That(path, Is.Null);
            string json = editor.Current.ToJson();
            Assert.That(StageDraft.TryParse(json, out var saved, out int version));
            Assert.That(version, Is.EqualTo(9));
            Assert.That(saved.Tutorial.Briefing, Is.EqualTo("  <b>🌊</b>  "));
            Assert.That(saved.Tutorial.Block, Is.EqualTo("2026-01-01T10:00:00Z"));
            Assert.That(saved.Sketch.Preview, Is.Not.Null);
            Assert.That(saved.IsPlayable, Is.False);
            var problem = DraftDiagnostics.Inspect(saved).Single();
            Assert.That(problem.Code, Is.EqualTo(DraftProblemCode.TutorialGround));
            Assert.That(problem.SiteId, Is.Null);
            var error = Assert.Throws<InvalidDataException>(() => Stage.Parse(json));
            Assert.That(error.Message, Does.Contain("TutorialGround").And.Contain("tutorial.ground"));
            editor.Undo();
            Assert.That(editor.Dirty, Is.False);
        }

        [Test]
        public void RemovingASiteClearsItsBindingInTheSameUndoItem()
        {
            var original = StageDraft.Parse(Sample());
            var editor = new DraftEditor(original);
            Assert.That(editor.RemoveSite(2), Is.EqualTo(RouteIssue.None));
            Assert.That(editor.Current.Tutorial.PlatformSiteId, Is.Null);
            Assert.That(editor.Current.Tutorial.GroundSiteId, Is.EqualTo("ground1"));
            Assert.That(editor.Current.IsPlayable, Is.False);
            editor.Undo();
            Assert.That(editor.Current, Is.SameAs(original));
            Assert.That(editor.Current.Tutorial.PlatformSiteId, Is.EqualTo("platform1"));
            editor.Redo();
            Assert.That(StageDraft.Parse(editor.Current.ToJson()).Tutorial.PlatformSiteId, Is.Null);
        }

        [Test]
        public void OpeningMinimumMatchesTheLivePriceAndAllowsWaitingForTheGuard()
        {
            Assert.That(BattleEconomy.TryGetPrice("base:beacon", out int price));
            Assert.That(TutorialPlan.MinimumOpeningBalance, Is.EqualTo(price));
            var editor = new DraftEditor(StageDraft.Parse(Sample()));
            var roster = editor.Current.Rules.DefenderIds;
            Assert.That(editor.SetRules(price - 1, roster), Is.EqualTo(StageRuleIssue.None));
            var draft = StageDraft.Parse(editor.Current.ToJson());
            var problem = DraftDiagnostics.Inspect(draft).Single();
            Assert.That((problem.Code, problem.FieldPath), Is.EqualTo((DraftProblemCode.TutorialBalance, "rules.initialBalance")));
            Assert.Throws<InvalidDataException>(() => new Stage(draft));
            Assert.That(editor.SetRules(price, roster), Is.EqualTo(StageRuleIssue.None));
            Assert.That(new Stage(editor.Current).Rules.InitialBalance, Is.EqualTo(120));
        }
    }
}
