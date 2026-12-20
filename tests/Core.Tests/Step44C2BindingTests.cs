using System.Linq;
using Hxls.Content;
using Hxls.Simulation;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using static Hxls.Tests.Step44C2Maps;

namespace Hxls.Tests
{
    public sealed class Step44C2BindingTests
    {
        private static void Select(DraftEditor editor, string platform, string ground)
        {
            var p = editor.Current.Tutorial;
            Assert.That(editor.SetTutorial(p.EntryId, p.CoreId, platform, ground, p.Briefing, p.Beacon,
                p.Guard, p.Block, p.Summary, out var field), Is.EqualTo(TutorialEditIssue.None));
            Assert.That(field, Is.Null);
        }

        private static void CheckSnapshot(StageDraft draft, params string[] cleared)
        {
            var expected = Sample()["tutorial"];
            foreach (var key in cleared) expected[key] = null;
            SameJson(expected, JObject.Parse(draft.ToJson())["tutorial"]);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ReusedPlatformIdAfterReopenNeedsExplicitReselection(bool sketch)
        {
            var doc = Sample();
            if (!sketch) doc.Remove("draftType");
            var original = Read(doc);
            var editor = new DraftEditor(original);
            Assert.That(editor.RemoveSite(2), Is.EqualTo(RouteIssue.None));
            CheckSnapshot(editor.Current, "platform");
            editor.Undo();
            Assert.That(editor.Current, Is.SameAs(original));
            Assert.That(editor.Dirty || editor.CanUndo, Is.False);
            editor.Redo();
            editor.MarkSaved();
            editor = new DraftEditor(StageDraft.Parse(editor.Current.ToJson()));
            Assert.That(editor.PlacePlatform(850, 550, true), Is.EqualTo(RouteIssue.None));
            Assert.That(editor.Current.Sites.Select(s => s.Id),
                Is.EqualTo(new[] { "spare", "ramp", "ground1", "platform1" }));
            Assert.That(editor.Current.SitePosition(3), Is.EqualTo(new MapPosition(850, 550)));
            CheckSnapshot(editor.Current, "platform");
            Assert.That(editor.Current.IsPlayable, Is.False);
            Select(editor, "platform1", "ground1");
            var lesson = Battle.CreateTutorial(new Stage(editor.Current));
            Assert.That(lesson.Actions.AdvanceTutorial(TutorialStep.Briefing).Accepted);
            Assert.That(lesson.Actions.ViewIntel(0).Accepted);
            Assert.That(lesson.Actions.ConfirmStart().Accepted);
            Assert.That(lesson.Actions.Deploy(0, Roster.Beacon).Accepted, Is.False);
            Assert.That(lesson.Actions.Deploy(3, Roster.Beacon).Accepted);
            Assert.That(lesson.DeploymentAt(3).Position, Is.EqualTo(new MapPosition(850, 550)));
            editor.Undo();
            CheckSnapshot(editor.Current, "platform");
            editor.Undo();
            Assert.That(editor.Dirty, Is.False);
            Assert.That(editor.Current.Sites.Count, Is.EqualTo(3));
        }

        [TestCase("entry")]
        [TestCase("core")]
        [TestCase("road")]
        [TestCase("junction")]
        [TestCase("platform")]
        [TestCase("ground")]
        public void RoleLossAndCascadeAreAtomicAcrossHistory(string edit)
        {
            var editor = new DraftEditor(Read(Sample()));
            Assert.That(editor.UseAutomaticPlan(), Is.EqualTo(PlanIssue.None));
            editor.MarkSaved();
            var before = editor.Current;
            var result = edit switch
            {
                "entry" => editor.SetPointKind(1, PointKind.Waypoint),
                "core" => editor.SetPointKind(4, PointKind.Waypoint),
                "road" => editor.DeleteRoad(2),
                "junction" => editor.DeletePoint(2),
                "platform" => editor.DeletePoint(6),
                _ => editor.RemoveSite(3)
            };
            Assert.That(result, Is.EqualTo(RouteIssue.None));
            string key = edit == "road" || edit == "junction" ? "ground" : edit;
            CheckSnapshot(editor.Current, key);
            Assert.That(editor.Current.IsPlayable, Is.False);
            editor.Undo();
            Assert.That(editor.Current, Is.SameAs(before));
            Assert.That(editor.Dirty, Is.False);
            Assert.That(editor.Current.IsPlayable);
            editor.Redo();
            CheckSnapshot(StageDraft.Parse(editor.Current.ToJson()), key);
            if (edit == "entry" || edit == "core")
            {
                var external = JObject.Parse(editor.Current.ToJson());
                external["tutorial"] = Sample()["tutorial"];
                editor = new DraftEditor(Read(external).CopyAs("user:wrong"));
                CheckSnapshot(editor.Current);
                var issue = DraftDiagnostics.Inspect(editor.Current).Single(p => p.FieldPath == "tutorial." + key);
                Assert.That(issue.PointId, Is.EqualTo(edit == "entry" ? "jetty" : "vault"));
                Assert.That(editor.SetPointKind(edit == "entry" ? 1 : 4,
                    edit == "entry" ? PointKind.Entrance : PointKind.Core), Is.EqualTo(RouteIssue.None));
                CheckSnapshot(editor.Current, key);
                editor.Undo();
                CheckSnapshot(editor.Current);
            }
        }

        [Test]
        public void ImportedDanglingPointAndSiteCannotCaptureNewObjects()
        {
            var doc = Sample();
            doc["tutorial"]["entry"] = "p1";
            doc["tutorial"]["platform"] = "platform2";
            var editor = new DraftEditor(Read(doc).CopyAs("user:dangling"));
            editor.SketchSettings("Renamed", 17, 5);
            SameJson(doc["tutorial"], JObject.Parse(editor.Current.ToJson())["tutorial"]);
            editor = new DraftEditor(StageDraft.Parse(editor.Current.ToJson()));
            Assert.That(editor.PlacePoint(PointKind.Entrance, 50, 350, true, out int index), Is.EqualTo(RouteIssue.None));
            Assert.That(editor.Current.Sketch.Points[index].Id, Is.EqualTo("p1"));
            Assert.That(editor.Current.Tutorial.EntryId, Is.Null);
            Assert.That(editor.Current.Tutorial.PlatformSiteId, Is.EqualTo("platform2"));
            Assert.That(editor.PlacePlatform(850, 550, true), Is.EqualTo(RouteIssue.None));
            Assert.That(editor.Current.Sites.Last().Id, Is.EqualTo("platform2"));
            CheckSnapshot(editor.Current, "entry", "platform");
            editor.Undo();
            editor.Undo();
            SameJson(doc["tutorial"], JObject.Parse(editor.Current.ToJson())["tutorial"]);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void SuggestedIdsOnlyBecomeBindableAfterAdoption(bool automaticPlan)
        {
            var editor = new DraftEditor(Read(Sample()));
            if (automaticPlan) Assert.That(editor.UseAutomaticPlan(), Is.EqualTo(PlanIssue.None));
            var manual = editor.Current;
            editor.UseAutomaticSites();
            CheckSnapshot(editor.Current, "platform", "ground");
            editor.Undo();
            Assert.That(editor.Current, Is.SameAs(manual));
            editor.Redo();
            Select(editor, "tower1", "gate");
            var doc = JObject.Parse(editor.Current.ToJson());
            Assert.That(doc.ContainsKey("sites"), Is.False);
            Assert.That(doc.ContainsKey("routes"), Is.EqualTo(!automaticPlan));
            Assert.That(doc.ContainsKey("waves"), Is.EqualTo(!automaticPlan));
            var automatic = Read(doc);
            Assert.That(automatic.Sites, Is.Empty);
            Assert.That(automatic.Sketch.Preview.Sites.Select(s => s.Id),
                Is.EqualTo(new[] { "gate", "tower1", "tower2" }));
            Assert.That(DraftDiagnostics.Inspect(automatic).Select(p => p.ReferenceId),
                Is.EqualTo(new[] { "tower1", "gate" }));
            Assert.That(automatic.IsPlayable, Is.False);
            editor = new DraftEditor(automatic);
            Assert.That(editor.StartManualSites(false), Is.EqualTo(RouteIssue.None));
            var empty = JObject.Parse(editor.Current.ToJson());
            Assert.That(empty["sites"].Type, Is.EqualTo(JTokenType.Array));
            Assert.That(Read(empty).Sketch.Issue, Is.EqualTo(SketchIssue.NoSite));
            editor.Undo();
            Assert.That(editor.StartManualSites(true), Is.EqualTo(RouteIssue.None));
            CheckSnapshot(editor.Current, "platform", "ground");
            Assert.That(editor.Current.IsPlayable, Is.False);
            editor.Undo();
            Assert.That(editor.Current, Is.SameAs(automatic));
            editor.Redo();
            Select(editor, "tower1", "gate");
            Assert.That(Stage.Parse(editor.Current.ToJson()).Tutorial.PlatformSiteId, Is.EqualTo("tower1"));
            editor.UseAutomaticSites();
            CheckSnapshot(editor.Current, "platform", "ground");
            editor.Undo();
            Assert.That(editor.Current.IsPlayable);
        }

        [Test]
        public void IndexShiftsDragSplitAndPlanEditsKeepSurvivingIds()
        {
            var editor = new DraftEditor(Read(Sample()));
            Assert.That(editor.RemoveSite(0), Is.EqualTo(RouteIssue.None));
            editor.BeginSiteMove(1);
            Assert.That(editor.MoveTo(750, 450, true), Is.EqualTo(RouteIssue.None));
            editor.EndStroke();
            Assert.That(editor.Current.SitePosition(1), Is.EqualTo(new MapPosition(750, 450)));
            Assert.That(editor.PlacePoint(PointKind.Waypoint, 500, 350, false, out _, split: new[] { 2 }),
                Is.EqualTo(RouteIssue.None));
            Assert.That(editor.Current.Sites[2].Road, Is.Not.EqualTo(2));
            Assert.That(editor.Current.Plan.Routes.All(r => r.Roads.Contains(editor.Current.Sites[2].Road)));
            editor.BeginSiteMove(2);
            Assert.That(editor.MoveTo(560, 310, false), Is.EqualTo(RouteIssue.None));
            editor.EndStroke();
            Assert.That(editor.Current.SitePosition(2), Is.EqualTo(new MapPosition(560, 310)));
            editor.SketchSettings("New title", 18, 5);
            Assert.That(editor.RenameRoute(1, "New name"), Is.EqualTo(PlanIssue.None));
            Assert.That(editor.SetGroup(0, 0, 0, 3, 48, 60), Is.EqualTo(PlanIssue.None));
            Assert.That(editor.SetRules(119, new[] { "base:watch" }), Is.EqualTo(StageRuleIssue.None));
            CheckSnapshot(editor.Current);
            Assert.That(DraftDiagnostics.Inspect(editor.Current).Select(p => p.Code), Is.EqualTo(new[] {
                DraftProblemCode.TutorialEntryUnused, DraftProblemCode.TutorialBeaconUnavailable,
                DraftProblemCode.TutorialGuardUnavailable, DraftProblemCode.TutorialBalance }));
            Assert.That(editor.SetRules(210, new[] { "base:guard", "base:beacon" }), Is.EqualTo(StageRuleIssue.None));
            Assert.That(editor.SetGroup(0, 0, 1, 3, 48, 60), Is.EqualTo(PlanIssue.None));
            var copy = StageDraft.Parse(editor.Current.CopyAs("user:new", "Copy").ToJson());
            CheckSnapshot(copy);
            Assert.That(new Stage(copy).Network.Sites.Select(s => s.Id), Is.EqualTo(new[] { "ramp", "platform1", "ground1" }));
        }

        [Test]
        public void ReorderingAllTablesResolvesBothDeploymentsFromIds()
        {
            var doc = Sample();
            doc["rules"]["initialBalance"] = 220;
            foreach (string key in new[] { "entrances", "points", "roads", "sites", "routes" })
                doc[key] = new JArray(doc[key].Children().Reverse().ToArray());
            var draft = StageDraft.Parse(Read(doc).ToJson());
            CheckSnapshot(draft);
            var map = new Stage(draft);
            var net = map.Network;
            Assert.That(net.Points[net.Core].Id, Is.EqualTo("vault"));
            Assert.That(net.Points[net.Entrances[0]].Id, Is.EqualTo("jetty"));
            Assert.That(net.Routes[net.Waves[0].Groups[0].Route].Id, Is.EqualTo("south"));
            var run = Battle.CreateTutorial(map);
            var actions = run.Actions;
            Assert.That(actions.AdvanceTutorial(TutorialStep.Briefing).Accepted);
            Assert.That(actions.ViewIntel(0, "bluff").Accepted);
            Assert.That(actions.ConfirmStart().Accepted);
            Assert.That(actions.Deploy(3, Roster.Beacon).Accepted, Is.False);
            Assert.That(actions.Deploy(1, Roster.Beacon).Accepted);
            Assert.That(actions.Deploy(2, Roster.Guard).Accepted, Is.False);
            Assert.That(actions.Deploy(0, Roster.Guard).Accepted);
            Assert.That(run.DeploymentAt(1).Position, Is.EqualTo(new MapPosition(650, 400)));
            Assert.That(run.DeploymentAt(0).Position, Is.EqualTo(new MapPosition(620, 270)));
        }

        [Test]
        public void ReroutingAndRestoringTheFirstGroupPreservesItsOriginalEntryBinding()
        {
            var editor = new DraftEditor(Read(Sample()));
            Assert.That(editor.ReplaceRoute(1, "Detour", new[] { 0, 2, 3 }), Is.EqualTo(PlanIssue.None));
            var detour = StageDraft.Parse(editor.Current.ToJson());
            CheckSnapshot(detour);
            Assert.That(detour.Plan.Routes[1].Id, Is.EqualTo("south"));
            Assert.That(DraftDiagnostics.Inspect(detour).Single().Code, Is.EqualTo(DraftProblemCode.TutorialEntryUnused));
            editor = new DraftEditor(detour);
            Assert.That(editor.ReplaceRoute(1, "Dock road", new[] { 1, 2, 3 }), Is.EqualTo(PlanIssue.None));
            CheckSnapshot(editor.Current);
            Assert.That(editor.Current.IsPlayable);
            editor.Undo();
            Assert.That(editor.Current.IsPlayable, Is.False);
            editor.Redo();
            Assert.That(editor.Current.IsPlayable);
        }

        [Test]
        public void NoOpsRejectedInputsAndCancelledDragPreserveRedo()
        {
            var editor = new DraftEditor(Read(Sample()));
            var original = editor.Current;
            Assert.That(editor.ClearTutorial(), Is.EqualTo(TutorialEditIssue.None));
            var cleared = editor.Current;
            editor.Undo();
            editor.BeginMove(6);
            Assert.That(editor.MoveTo(750, 450, false), Is.EqualTo(RouteIssue.None));
            Assert.That(editor.MoveTo(650, 400, false), Is.EqualTo(RouteIssue.None));
            editor.EndStroke();
            Select(editor, "platform1", "ground1");
            Assert.That(editor.SetTutorial("jetty", "vault", "!", "", "\n", "", "", "", "", out var field),
                Is.EqualTo(TutorialEditIssue.InvalidId));
            Assert.That(field, Is.EqualTo("tutorial.platform"));
            Assert.That(editor.SetTutorial(null, null, null, null, "", "\t", "\n", "", "", out field),
                Is.EqualTo(TutorialEditIssue.InvalidNote));
            Assert.That(field, Is.EqualTo("tutorial.beacon"));
            Assert.That(editor.DeleteRoad(2), Is.EqualTo(RouteIssue.RoadInUse));
            Assert.That(editor.Current, Is.SameAs(original));
            Assert.That(editor.Dirty || editor.CanUndo, Is.False);
            Assert.That(editor.CanRedo);
            editor.Redo();
            editor.MarkSaved();
            Assert.That(editor.ClearTutorial(), Is.EqualTo(TutorialEditIssue.None));
            Assert.That(editor.Current, Is.SameAs(cleared));
            Assert.That(editor.Dirty, Is.False);
            editor.Undo();
            Assert.That(editor.Current, Is.SameAs(original));
            Select(editor, "spare", "ramp");
            Assert.That(editor.CanRedo, Is.False);
            editor.Undo();
            Assert.That(editor.Current, Is.SameAs(original));
        }
    }
}
