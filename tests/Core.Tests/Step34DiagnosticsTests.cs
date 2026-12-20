using System.IO;
using System.Linq;
using Hxls.Content;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed class Step34DiagnosticsTests
    {
        private static string Example(string name) =>
            File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, name + ".json"));

        [Test]
        public void PrismBayReportsBothBrokenBranchesAcrossUndoAndRedo()
        {
            var editor = new DraftEditor(StageDraft.Parse(Example("prism-bay")));
            foreach (string id in new[] { "r3", "r7" })
            {
                int road = editor.Current.Sketch.Roads.ToList().FindIndex(r => r.Id == id);
                Assert.That(editor.DeleteRoad(road), Is.EqualTo(RouteIssue.None));
            }
            void Check(params string[] ids)
            {
                var draft = editor.Current;
                var problems = DraftDiagnostics.Inspect(draft);
                Assert.That(problems.Select(p => p.Code), Is.All.EqualTo(DraftProblemCode.DeadEnd));
                Assert.That(problems.Select(p => p.PointId), Is.EqualTo(ids));
                Assert.That(draft.Sketch.Issue, Is.EqualTo(SketchIssue.DeadEnd));
                Assert.That(draft.Sketch.Points[draft.Sketch.ProblemPoint].Id, Is.EqualTo(ids[0]));
                Assert.That(draft.IsPlayable, Is.False);
            }
            Check("ebb", "flow");
            editor.Undo();
            Check("ebb");
            editor.Redo();
            Check("ebb", "flow");
        }

        [Test]
        public void BellportBridgeHasTwoUsesAcrossWavesAndDoesNotBlockPlay()
        {
            var draft = StageDraft.Parse(Example("bellport"));
            Assert.That(DraftDiagnostics.RouteUses(draft, "bridge").Select(u => (u.WaveIndex, u.GroupIndex)),
                Is.EqualTo(new[] { (0, 2), (1, 0) }));
            Assert.That(DraftDiagnostics.RouteUses(draft, "Bridge"), Is.Empty);
            Assert.That(DraftDiagnostics.Inspect(draft), Is.Empty);
            Assert.That(draft.IsPlayable);
        }

        [Test]
        public void MissingBridgeIsRejectedAtTheExactGroupWithoutChangingBellport()
        {
            string original = Example("bellport");
            var obj = JObject.Parse(original);
            obj["waves"][1]["groups"][0]["route"] = "missing-route";
            string json = obj.ToString();
            Assert.That(StageDraft.TryParse(json, out var draft, out int version, out var problem), Is.False);
            Assert.That(draft, Is.Null);
            Assert.That(version, Is.Zero);
            Assert.That(problem.Code, Is.EqualTo(DraftProblemCode.UnknownReference));
            Assert.That(problem.FieldPath, Is.EqualTo("waves[1].groups[0].route"));
            Assert.That(problem.ReferenceId, Is.EqualTo("missing-route"));
            Assert.That(problem.RouteId, Is.Null);
            Assert.That((problem.WaveIndex, problem.GroupIndex), Is.EqualTo((1, 0)));
            Assert.That(StageDraft.TryParse(json, out _), Is.False);
            Assert.That(StageDraft.TryParse(json, out _, out _), Is.False);
            Assert.Throws<InvalidDataException>(() => StageDraft.Parse(json));
            Assert.That(Example("bellport"), Is.EqualTo(original));
            Assert.That(StageDraft.TryParse(original, out draft, out version, out problem));
            Assert.That(version, Is.EqualTo(4));
            Assert.That(problem, Is.Null);
            Assert.That(draft.IsPlayable);
        }

        private static StageDraft Reopen(StageDraft draft)
        {
            string json = draft.ToJson();
            Assert.That(StageDraft.TryParse(json, out var copy, out _, out var problem));
            Assert.That(problem, Is.Null);
            Assert.That(copy.ToJson(), Is.EqualTo(json));
            Assert.That(copy.IsPlayable, Is.EqualTo(draft.IsPlayable));
            Assert.That(DraftDiagnostics.Inspect(copy).Count == 0, Is.EqualTo(copy.IsPlayable));
            Assert.That(DraftDiagnostics.Inspect(copy).Select(p => (p.Code, p.PointId, p.FieldPath)),
                Is.EqualTo(DraftDiagnostics.Inspect(draft).Select(p => (p.Code, p.PointId, p.FieldPath))));
            return copy;
        }

        private static void Codes(StageDraft draft, params DraftProblemCode[] expected)
        {
            Assert.That(DraftDiagnostics.Inspect(draft).Select(p => p.Code), Is.EqualTo(expected));
            Assert.That(draft.IsPlayable, Is.EqualTo(expected.Length == 0));
            Reopen(draft);
        }

        private static int Place(DraftEditor e, int x, int y, PointKind kind = PointKind.Waypoint)
        {
            Assert.That(e.PlacePoint(kind, x, y, false, out int index), Is.EqualTo(RouteIssue.None));
            return index;
        }

        [Test]
        public void ShortGridAndMissingMarkersStaySavableWithoutCascadingProblems()
        {
            var grid = new StageDraft("local:grid", "Grid", 5, 5);
            Codes(grid, DraftProblemCode.GridTooShort);
            Codes(grid.WithRoute(new[] { 0 }), DraftProblemCode.GridTooShort);
            Codes(grid.WithRoute(new[] { 0, 1 }));
            Assert.That(DraftDiagnostics.RouteUses(grid, "path1"), Is.Empty);
            var e = new DraftEditor(StageDraft.BlankRoads("local:blank", "Blank", 8, 6));
            Codes(e.Current, DraftProblemCode.MissingEntrance, DraftProblemCode.MissingCore);
            Assert.That(e.Current.Sketch.Issue, Is.EqualTo(SketchIssue.MissingEntrance));
            Assert.That(e.Current.Sketch.ProblemPoint, Is.EqualTo(-1));
            Assert.That(DraftDiagnostics.RouteUses(e.Current, "path1"), Is.Empty);
            Place(e, 250, 150);
            Place(e, 750, 250, PointKind.Core);
            Codes(e.Current, DraftProblemCode.MissingEntrance);
            e.Undo();
            Place(e, 50, 250, PointKind.Entrance);
            Codes(e.Current, DraftProblemCode.MissingCore);
        }

        [Test]
        public void IndependentProblemsKeepFirstMarkerAndExcludeCycleTailsAndDuplicates()
        {
            var e = new DraftEditor(StageDraft.Parse(Example("prism-bay")));
            // One cycle has the core downstream. The other is disconnected.
            Assert.That(e.Connect(4, 3), Is.EqualTo(RouteIssue.None));
            int a = Place(e, 250, 650), b = Place(e, 450, 650);
            Assert.That(e.Connect(a, b), Is.EqualTo(RouteIssue.None));
            Assert.That(e.Connect(b, a), Is.EqualTo(RouteIssue.None));
            Codes(e.Current, DraftProblemCode.Cycle, DraftProblemCode.Cycle);
            var graph = e.Current.Sketch;
            var cycles = DraftDiagnostics.Inspect(e.Current);
            Assert.That(cycles[0].PointId, Is.EqualTo(graph.Points[graph.ProblemPoint].Id));
            Assert.That(cycles[0].PointId, Is.AnyOf("ebb", "join"));
            Assert.That(cycles[1].PointId, Is.AnyOf(graph.Points[a].Id, graph.Points[b].Id));

            int source = Place(e, 150, 350), middle = Place(e, 350, 350);
            Assert.That(e.Connect(source, middle), Is.EqualTo(RouteIssue.None));
            Assert.That(e.Connect(middle, 4), Is.EqualTo(RouteIssue.None));
            Codes(e.Current, DraftProblemCode.Unreachable, DraftProblemCode.Cycle, DraftProblemCode.Cycle);
            Assert.That(e.Current.Sketch.ProblemPoint, Is.EqualTo(source));
            int isolated = Place(e, 550, 350);
            Assert.That(e.StartManualSites(false), Is.EqualTo(RouteIssue.None));
            Codes(e.Current, DraftProblemCode.DeadEnd, DraftProblemCode.Unreachable,
                DraftProblemCode.Cycle, DraftProblemCode.Cycle, DraftProblemCode.NoSite);
            var problems = DraftDiagnostics.Inspect(e.Current);
            Assert.That(problems[0].PointId, Is.EqualTo(e.Current.Sketch.Points[isolated].Id));
            Assert.That(problems[1].PointId, Is.EqualTo(e.Current.Sketch.Points[source].Id));
            Assert.That(e.Current.Sketch.ProblemPoint, Is.EqualTo(isolated));
            Assert.That(problems.Select(p => p.PointId).Distinct().Count(), Is.EqualTo(5));
        }

        [Test]
        public void SuggestedRoutesSurvivePendingEntriesAndManualSiteChanges()
        {
            var e = new DraftEditor(StageDraft.Parse(Example("prism-bay")));
            Codes(e.Current);
            Assert.That(e.Current.Sites, Is.Empty);
            Assert.That(e.Current.Sketch.Preview.Sites, Is.Not.Empty);
            Assert.That(e.Current.Plan.Routes.Count, Is.EqualTo(3));
            Assert.That(e.Current.Plan.Routes.All(r => r.Roads.Last() == 3));
            Uses(e.Current, "path3", (0, 2));
            int a = Place(e, 50, 350, PointKind.Entrance);
            int b = Place(e, 250, 350, PointKind.Entrance);
            Codes(e.Current, DraftProblemCode.DeadEnd, DraftProblemCode.DeadEnd);
            Assert.That(e.Current.Sketch.ProblemPoint, Is.EqualTo(a));
            Assert.That(DraftDiagnostics.Inspect(e.Current)[1].PointId, Is.EqualTo(e.Current.Sketch.Points[b].Id));
            Uses(e.Current, "path3", (0, 2));
            e.Undo();
            e.Undo();
            Assert.That(e.StartManualSites(false), Is.EqualTo(RouteIssue.None));
            Codes(e.Current, DraftProblemCode.NoSite);
            Uses(e.Current, "path3", (0, 2));
            e.UseAutomaticSites();
            Codes(e.Current);

            var fixedMap = new DraftEditor(StageDraft.Parse(Example("twinwake")));
            while (fixedMap.Current.Sites.Count > 0)
                Assert.That(fixedMap.RemoveSite(0), Is.EqualTo(RouteIssue.None));
            Codes(fixedMap.Current, DraftProblemCode.NoSite);
            Uses(fixedMap.Current, "north", (0, 0), (1, 0));
        }

        [Test]
        public void NinthAutomaticPathDoesNotBlockAHandPickedSubset()
        {
            var e = new DraftEditor(StageDraft.Parse(Example("bellport")));
            Assert.That(e.UseAutomaticPlan(), Is.EqualTo(PlanIssue.None));
            int third = Place(e, 50, 350, PointKind.Entrance);
            Assert.That(e.Connect(third, 2), Is.EqualTo(RouteIssue.None));
            Codes(e.Current, DraftProblemCode.TooManyRoutes);
            Assert.That(e.Current.Plan, Is.Null);
            Assert.That(e.AddRoute("Chosen", new[] { 8, 4, 7 }), Is.EqualTo(PlanIssue.None));
            Codes(e.Current);
            e.Undo();
            Codes(e.Current, DraftProblemCode.TooManyRoutes);
            e.Redo();
            Codes(e.Current);
        }

        private static void Uses(StageDraft draft, string id, params (int, int)[] expected) =>
            Assert.That(DraftDiagnostics.RouteUses(draft, id).Select(u => (u.WaveIndex, u.GroupIndex)),
                Is.EqualTo(expected));

        [Test]
        public void UsesFollowGroupAndWaveOrderAndIgnoreRejectedEdits()
        {
            var e = new DraftEditor(StageDraft.Parse(Example("bellport")));
            Assert.That(e.DeleteRoute(2), Is.EqualTo(PlanIssue.RouteInUse));
            Assert.That(e.DeleteRoad(4), Is.EqualTo(RouteIssue.RoadInUse));
            Assert.That(e.CanUndo, Is.False);
            Codes(e.Current);
            Uses(e.Current, "bridge", (0, 2), (1, 0));
            Assert.That(e.SetGroup(0, 2, 0, 1, 72, 213), Is.EqualTo(PlanIssue.None));
            Uses(e.Current, "bridge", (1, 0));
            Assert.That(e.MoveGroup(1, 0, 2), Is.EqualTo(PlanIssue.None));
            Uses(e.Current, "bridge", (1, 2));
            Assert.That(e.MoveWave(1, 0), Is.EqualTo(PlanIssue.None));
            Uses(e.Current, "bridge", (0, 2));
            e.Undo();
            Uses(e.Current, "bridge", (1, 2));
            e.Redo();
            e.MarkSaved();
            Uses(Reopen(e.Current), "bridge", (0, 2));
            Assert.That(e.Dirty, Is.False);
            Assert.That(e.SetGroup(0, 2, 1, 2, 135, 0), Is.EqualTo(PlanIssue.None));
            Uses(e.Current, "bridge");
            Assert.That(e.DeleteRoute(2), Is.EqualTo(PlanIssue.None));
            Uses(e.Current, "bridge");
            Codes(e.Current);
        }

        [Test]
        public void CrossClassReassignmentUpdatesEnemyAndUsesInOneUndoStep()
        {
            var e = new DraftEditor(StageDraft.Parse(Example("crosswind")));
            Assert.That(e.AddGroup(0, 0), Is.EqualTo(PlanIssue.GroupLimit));
            Assert.That(e.SetGroup(0, 2, 1, 1, 60, 60), Is.EqualTo(PlanIssue.None));
            Assert.That(e.Current.Plan.Waves[0].Groups[2].EnemyId, Is.EqualTo("base:glider"));
            Uses(e.Current, "arc", (0, 1), (0, 2), (0, 3));
            e.Undo();
            Assert.That(e.Current.Plan.Waves[0].Groups[2].EnemyId, Is.EqualTo("base:brute"));
            Uses(e.Current, "arc", (0, 1), (0, 3));
            e.Redo();
            Uses(Reopen(e.Current), "arc", (0, 1), (0, 2), (0, 3));
            Codes(e.Current);
        }

        [TestCase("lantern-bay", 1)]
        [TestCase("twinwake", 2)]
        [TestCase("twinwake", 3)]
        [TestCase("prism-bay", 3)]
        [TestCase("bellport", 4)]
        [TestCase("breakwater", 5)]
        [TestCase("skyreach", 6)]
        [TestCase("crosswind", 7)]
        public void SourceVersionRemainsIndependentOfTheSavedFormat(string name, int expected)
        {
            var obj = JObject.Parse(Example(name));
            if (expected == 2)
            {
                obj["formatVersion"] = 2;
                obj["sites"][0]["kind"] = "block";
                obj["sites"][0]["holdTicks"] = 60;
                obj["sites"][1]["range"] = obj["sites"][2]["range"] = 205;
            }
            Assert.That(StageDraft.TryParse(obj.ToString(), out var draft, out int version, out var problem));
            Assert.That(version, Is.EqualTo(expected));
            Assert.That(problem, Is.Null);
            Codes(draft);
            Assert.That((int)JObject.Parse(draft.ToJson())["formatVersion"], Is.EqualTo(expected == 2 ? 3 : expected));
        }

        private static DraftProblem Reject(string json, DraftProblemCode code, string path, int wave = -1, int group = -1)
        {
            Assert.That(StageDraft.TryParse(json, out var draft, out int version, out var problem), Is.False);
            Assert.That(draft, Is.Null);
            Assert.That(version, Is.Zero);
            Assert.That(problem.Code, Is.EqualTo(code));
            Assert.That(problem.FieldPath, Is.EqualTo(path));
            Assert.That((problem.WaveIndex, problem.GroupIndex), Is.EqualTo((wave, group)));
            if (json != null) Assert.That(StageDraft.TryParse(json, out _, out _), Is.False);
            return problem;
        }

        [TestCase("roads[0].from")]
        [TestCase("roads[0].to")]
        [TestCase("core")]
        [TestCase("entrances[0]")]
        [TestCase("routes[0].roads[0]")]
        [TestCase("routes[1].air.entry")]
        [TestCase("sites[0].road")]
        [TestCase("sites[1].point")]
        public void MissingIdsDoNotBecomeObjectIds(string path)
        {
            var doc = JObject.Parse(Example("crosswind"));
            doc.SelectToken(path).Replace("absent");
            var issue = Reject(doc.ToString(), DraftProblemCode.UnknownReference, path);
            Assert.That(issue.ReferenceId, Is.EqualTo("absent"));
            Assert.That(issue.PointId, Is.Null);
            Assert.That(issue.RoadId, Is.Null);
            Assert.That(issue.RouteId, Is.Null);
        }

        [TestCase(0, "base:Raider", DraftProblemCode.UnknownEnemy, "walk")]
        [TestCase(1, "base:missing", DraftProblemCode.UnknownEnemy, "arc")]
        [TestCase(2, "base:glider", DraftProblemCode.EnemyRouteMismatch, "walk")]
        [TestCase(3, "base:raider", DraftProblemCode.EnemyRouteMismatch, "arc")]
        public void WrongEnemyKeepsTheResolvedRoute(int index, string id, DraftProblemCode code, string route)
        {
            var doc = JObject.Parse(Example("crosswind"));
            doc["waves"][0]["groups"][index]["enemy"] = id;
            var problem = Reject(doc.ToString(), code, $"waves[0].groups[{index}].enemy", 0, index);
            Assert.That(problem.RouteId, Is.EqualTo(route));
            Assert.That(problem.ReferenceId, Is.EqualTo(code == DraftProblemCode.UnknownEnemy ? id : null));
        }

        [TestCase(0, "pattern", "unknown", DraftProblemCode.InvalidPattern)]
        [TestCase(0, "pattern", 3, DraftProblemCode.InvalidPattern)]
        [TestCase(0, "pattern", null, DraftProblemCode.InvalidPattern)]
        [TestCase(0, "seed", 7, DraftProblemCode.InvalidPattern)]
        [TestCase(3, "seed", "2", DraftProblemCode.InvalidPattern)]
        [TestCase(3, "seed", 10000, DraftProblemCode.InvalidPattern)]
        [TestCase(3, "seed", null, DraftProblemCode.InvalidPattern)]
        [TestCase(1, "count", 3, DraftProblemCode.InvalidGroup)]
        [TestCase(2, "count", 4, DraftProblemCode.InvalidGroup)]
        [TestCase(0, "count", 0, DraftProblemCode.InvalidGroup)]
        [TestCase(0, "count", 26, DraftProblemCode.InvalidGroup)]
        [TestCase(0, "count", null, DraftProblemCode.InvalidGroup)]
        [TestCase(2, "delay", "0", DraftProblemCode.InvalidGroup)]
        [TestCase(2, "delay", 901, DraftProblemCode.InvalidGroup)]
        [TestCase(1, "interval", 0, DraftProblemCode.InvalidGroup)]
        [TestCase(1, "interval", 301, DraftProblemCode.InvalidGroup)]
        public void FormationErrorsKeepTheExactField(int group, string key, object value, DraftProblemCode code)
        {
            var doc = JObject.Parse(Example("breakwater"));
            var row = (JObject)doc["waves"][0]["groups"][group];
            if (value == null) row.Remove(key);
            else row[key] = JToken.FromObject(value);
            Reject(doc.ToString(), code, $"waves[0].groups[{group}].{key}", 0, group);
        }

        [Test]
        public void WaveErrorsAndFirstOfMultipleRejectionsHaveStableIndices()
        {
            var doc = JObject.Parse(Example("bellport"));
            doc["waves"][1]["delay"] = -1;
            Reject(doc.ToString(), DraftProblemCode.InvalidGroup, "waves[1].delay", 1);
            doc["waves"][1]["groups"] = new JArray();
            Reject(doc.ToString(), DraftProblemCode.InvalidGroup, "waves[1].groups", 1);
            doc["waves"][0]["groups"][1]["route"] = "missing";
            Reject(doc.ToString(), DraftProblemCode.UnknownReference, "waves[0].groups[1].route", 0, 1);
        }

        [TestCase("formatVersion", 10, DraftProblemCode.UnsupportedVersion)]
        [TestCase("formatVersion", -1, DraftProblemCode.UnsupportedVersion)]
        [TestCase("formatVersion", "7", DraftProblemCode.InvalidData)]
        [TestCase("points[1].x", 0, DraftProblemCode.InvalidData)]
        [TestCase("routes[1].air.controls[0].y", 1, DraftProblemCode.InvalidData)]
        [TestCase("sites[0].along", 0, DraftProblemCode.InvalidData)]
        [TestCase("width", "10", DraftProblemCode.InvalidData)]
        [TestCase("health", 0, DraftProblemCode.InvalidData)]
        public void InvalidDataHasAFieldButNoInventedGroup(string path, object value, DraftProblemCode code)
        {
            var doc = JObject.Parse(Example("crosswind"));
            doc.SelectToken(path).Replace(JToken.FromObject(value));
            Reject(doc.ToString(), code, path);
        }

        [Test]
        public void RejectsDamagedTextAndDuplicateKeysWithoutLeakingTheSource()
        {
            Reject(null, DraftProblemCode.InvalidJson, null);
            Reject("", DraftProblemCode.InvalidJson, null);
            Reject("{", DraftProblemCode.InvalidJson, null);
            Reject(@"{""formatVersion"":4,""formatVersion"":7}", DraftProblemCode.InvalidJson, "formatVersion");
            Reject(@"{""waves"":[{""groups"":[{""count"": !", DraftProblemCode.InvalidJson, "waves[0].groups[0].count", 0, 0);
            Reject(Example("bellport") + "{}", DraftProblemCode.InvalidJson, null);
        }

        [Test]
        public void DiscontinuousAndTruncatedPathsIdentifyTheResolvedRoad()
        {
            var doc = JObject.Parse(Example("bellport"));
            doc["routes"][1]["roads"][1] = "high";
            var problem = Reject(doc.ToString(), DraftProblemCode.InvalidData, "routes[1].roads[1]");
            Assert.That(problem.RoadId, Is.EqualTo("high"));
            Assert.That(problem.ReferenceId, Is.Null);

            doc = JObject.Parse(Example("bellport"));
            doc["routes"][1]["roads"][3].Remove();
            problem = Reject(doc.ToString(), DraftProblemCode.InvalidData, "routes[1].roads[2]");
            Assert.That(problem.RoadId, Is.EqualTo("high"));

            doc = JObject.Parse(Example("crosswind"));
            doc["routes"][1]["air"]["entry"] = "quay";
            Reject(doc.ToString(), DraftProblemCode.InvalidData, "routes[1].air.entry");
        }

        [Test]
        public void IdentifiesTheUnusedPointAndTheInvalidGridCell()
        {
            var doc = JObject.Parse(Example("twinwake"));
            doc["sites"][2].Remove();
            var problem = Reject(doc.ToString(), DraftProblemCode.InvalidData, "points[11]");
            Assert.That(problem.PointId, Is.EqualTo("bank"));
            doc = JObject.Parse(Example("lantern-bay"));
            doc["route"][1] = 40;
            Reject(doc.ToString(), DraftProblemCode.InvalidData, "route[1]");
        }

        [Test]
        public void RouteIdSurvivesDeletingAnEarlierUnreferencedRoute()
        {
            var e = new DraftEditor(StageDraft.Parse(Example("bellport")));
            Assert.That(e.SetGroup(0, 1, 2, 3, 70, 5), Is.EqualTo(PlanIssue.None));
            Assert.That(e.SetGroup(1, 1, 0, 3, 70, 5), Is.EqualTo(PlanIssue.None));
            Uses(e.Current, "pier");
            Assert.That(e.DeleteRoute(1), Is.EqualTo(PlanIssue.None));
            Assert.That(e.Current.Plan.Routes[1].Id, Is.EqualTo("bridge"));
            Uses(Reopen(e.Current), "bridge", (0, 1), (0, 2), (1, 0));
            e.Undo();
            Assert.That(e.Current.Plan.Routes[2].Id, Is.EqualTo("bridge"));
            Uses(e.Current, "bridge", (0, 1), (0, 2), (1, 0));
        }

        [Test]
        public void AutomaticSitesCanFailOnATinyDrawingAndRecoverAfterOneMove()
        {
            var e = new DraftEditor(StageDraft.BlankRoads("local:small", "Small", 2, 2));
            Place(e, 50, 50, PointKind.Entrance);
            Place(e, 150, 150, PointKind.Core);
            Assert.That(e.Connect(0, 1), Is.EqualTo(RouteIssue.None));
            Codes(e.Current, DraftProblemCode.NoSite);
            Uses(e.Current, "path1", (0, 0));
            e.BeginMove(1);
            Assert.That(e.MoveTo(150, 50, false), Is.EqualTo(RouteIssue.None));
            e.EndStroke();
            Codes(e.Current);
            e.Undo();
            Codes(e.Current, DraftProblemCode.NoSite);
        }
    }
}
