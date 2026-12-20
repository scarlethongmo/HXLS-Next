using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Hxls.Content;
using Hxls.Simulation;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed class SketchTests
    {
        private static StageDraft Bay => StageDraft.Parse(File.ReadAllText(
            Path.Combine(TestContext.CurrentContext.TestDirectory, "prism-bay.json")));
        private static DraftEditor Blank(int w = 11, int h = 7) =>
            new DraftEditor(StageDraft.BlankRoads("local:test", "Sketch", w, h));

        private static int Place(DraftEditor e, int x, int y, PointKind kind = PointKind.Waypoint, int from = -1)
        {
            Assert.That(e.PlacePoint(kind, x, y, false, out int i, from), Is.EqualTo(RouteIssue.None));
            return i;
        }

        private static void Incomplete(StageDraft draft, SketchIssue issue)
        {
            Assert.That(draft.IsGrid, Is.False);
            Assert.That(draft.IsPlayable, Is.False);
            Assert.That(draft.Sketch.Issue, Is.EqualTo(issue));
            Assert.That(draft.Sketch.Preview, Is.Null);
            Assert.That(draft.UnitCount, Is.Zero);
            var json = draft.ToJson();
            Assert.That(StageDraft.Parse(json).ToJson(), Is.EqualTo(json));
            Assert.Throws<InvalidDataException>(() => Stage.Parse(json));
        }

        [Test]
        public void IncompleteWorkIsSavedBeforeAndAfterAPlayableRevision()
        {
            var editor = Blank();
            Incomplete(editor.Current, SketchIssue.MissingEntrance);
            int entry = Place(editor, 50, 50, PointKind.Entrance);
            Incomplete(editor.Current, SketchIssue.MissingCore);
            Place(editor, 850, 250, PointKind.Core);
            Incomplete(editor.Current, SketchIssue.DeadEnd);
            Assert.That(editor.Current.Sketch.ProblemPoint, Is.EqualTo(entry));
            editor.MarkSaved();
            var restored = new DraftEditor(StageDraft.Parse(editor.Current.ToJson()));
            Assert.That(restored.Connect(entry, 1), Is.EqualTo(RouteIssue.None));
            Assert.That(restored.Current.IsPlayable);
            var preview = new Stage(restored.Current);
            Assert.That(preview.Network.Routes.Single().Nodes, Is.EqualTo(new[] { entry, 1 }));
            // One uninterrupted diagonal is long enough for a gate and two stands.
            var gate = preview.Network.Sites.Single(s => s.Kind == SiteKind.Ground);
            Assert.That((gate.Road, gate.Along), Is.EqualTo((0, 5000)));
            Assert.That(preview.Network.Sites.Count(s => s.Kind == SiteKind.Platform), Is.EqualTo(2));
            Assert.That(restored.Current.Sketch.Points.Count, Is.EqualTo(2));
            Assert.That(restored.Current.Sites, Is.Empty);
            restored.SketchSettings("小港", 32, 9);
            var copy = StageDraft.Parse(restored.Current.CopyAs("local:copy").ToJson());
            Assert.That((copy.Id, copy.Title, copy.TravelTicks, copy.Health), Is.EqualTo(("local:copy", "小港", 32, 9)));
            Assert.That(preview.Title, Is.EqualTo("Sketch"));
            restored.DeleteRoad(0);
            Incomplete(restored.Current, SketchIssue.DeadEnd);
            Assert.That(preview.Network.Roads.Count, Is.EqualTo(1));
            restored.Undo();
            restored.Undo();
            restored.Undo();
            Assert.That(restored.Dirty, Is.False);
            restored.Redo();
            Assert.That(restored.Current.IsPlayable);
        }

        [Test]
        public void PreviewResolvesDirectedForkAndSharedSuffixButNeverInfersACrossing()
        {
            var draft = Bay;
            var graph = draft.Sketch;
            Assert.That(graph.Issue, Is.EqualTo(SketchIssue.None));
            var preview = new Stage(draft).Network;
            Assert.That(preview.Routes.Select(r => string.Join("/", r.Nodes.Select(i => graph.Points[i].Id))),
                Is.EqualTo(new[] { "north/fork/ebb/join/light", "north/fork/cape/join/light",
                    "south/turn/flow/join/light" }));
            Assert.That(preview.Routes.All(r => r.Roads.Last() == 3));
            Assert.That(preview.Sites.Single(s => s.Kind == SiteKind.Ground).Point, Is.EqualTo(4));
            Assert.That(graph.Points.Count, Is.EqualTo(9));
            Assert.That(preview.Points.Count, Is.EqualTo(11));
            var doc = JObject.Parse(draft.ToJson());
            Assert.That(doc["routes"], Is.Null);
            Assert.That(doc["sites"], Is.Null);
            Assert.That(doc["waves"], Is.Null);
            Assert.That(draft.Network, Is.Null);
            Assert.Throws<NotSupportedException>(() => ((IList<Waypoint>)graph.Points).Clear());
            Assert.Throws<NotSupportedException>(() => ((IList<Road>)graph.Roads).Clear());
            Assert.Throws<NotSupportedException>(() => ((IList<int>)graph.Entrances).Clear());
            var battle = new Battle(Stage.Parse(draft.ToJson()), Defender.Tower(Roster.Beacon.Id, 360, 17));
            for (int i = 0; i < preview.Sites.Count; i++) Assert.That(battle.Deploy(i,
                preview.Sites[i].Kind == SiteKind.Ground ? Roster.Snare : Roster.Beacon));
            battle.Start();
            while (battle.State == Phase.Running && battle.Tick < 1000) battle.Step();
            Assert.That((battle.State, battle.Tick, battle.Defeated, battle.Blocks, battle.Health),
                Is.EqualTo((Phase.Victory, 314, 6, 2, 3)));
        }

        [Test]
        public void DeliberateJunctionJoinsTwoCrossingRoadsAsASingleChange()
        {
            var e = new DraftEditor(Bay);
            var start = e.Current;
            var issue = e.PlacePoint(PointKind.Waypoint, 450, 350, false, out int junction, split: new[] { 1, 5 });
            Assert.That(issue, Is.EqualTo(RouteIssue.None));
            var joined = e.Current;
            var preview = Stage.Parse(joined.ToJson()).Network;
            Assert.That(preview.Routes.Count, Is.EqualTo(5));
            Assert.That(preview.Routes.Count(r => r.Nodes.Contains(junction)), Is.EqualTo(4));
            Assert.That(preview.Waves.Select(w => w.Count), Is.EqualTo(new[] { 8, 2 }));
            Assert.That(preview.Waves.SelectMany(w => w.Groups).Select(g => g.Route), Is.EqualTo(Enumerable.Range(0, 5)));
            e.Undo();
            Assert.That(e.Current, Is.SameAs(start));
            Assert.That(e.CanUndo, Is.False);
            e.Redo();
            Assert.That(e.Current, Is.SameAs(joined));
        }

        [Test]
        public void BranchCanJoinARoadWithoutEditingItsEndpoints()
        {
            var e = Blank();
            int start = Place(e, 50, 50, PointKind.Entrance);
            int core = Place(e, 850, 50, PointKind.Core, start);
            int second = Place(e, 450, 550, PointKind.Entrance);
            var saved = e.Current;
            Assert.That(e.PlacePoint(PointKind.Waypoint, 414, 23, true, out int mid, second, new[] { 0 }),
                Is.EqualTo(RouteIssue.None));
            var preview = new Stage(e.Current).Network;
            Assert.That(preview.Points[mid].Position, Is.EqualTo(new MapPosition(450, 50)));
            Assert.That(preview.Routes[0].Nodes, Is.EqualTo(new[] { start, mid, core }));
            Assert.That(preview.Routes[1].Nodes, Is.EqualTo(new[] { second, mid, core }));
            e.Undo();
            Assert.That(e.Current, Is.SameAs(saved));
            Assert.That(e.PlacePoint(PointKind.Waypoint, 50, 50, false, out int index, second, new[] { 0 }),
                Is.EqualTo(RouteIssue.Overlap));
            Assert.That(index, Is.EqualTo(-1));
            Assert.That(e.CanRedo);
            Assert.That(e.Current, Is.SameAs(saved));
        }

        [Test]
        public void DeletionKeepsStableIdsAndDropsOnlyIncidentReferences()
        {
            var e = new DraftEditor(Bay);
            var start = e.Current;
            Assert.That(e.DeletePoint(1), Is.EqualTo(RouteIssue.None));
            Incomplete(e.Current, SketchIssue.Unreachable);
            var graph = e.Current.Sketch;
            Assert.That(graph.Points[graph.ProblemPoint].Id, Is.EqualTo("fork"));
            Assert.That(graph.Points[graph.Entrances.Single()].Id, Is.EqualTo("south"));
            Assert.That(graph.Roads.Count, Is.EqualTo(8));
            Assert.That(e.SetPointKind(graph.ProblemPoint, PointKind.Entrance), Is.EqualTo(RouteIssue.None));
            Assert.That(e.Current.IsPlayable);
            Assert.That(e.DeletePoint(0), Is.EqualTo(RouteIssue.None));
            Incomplete(e.Current, SketchIssue.MissingCore);
            e.Undo();
            e.Undo();
            e.Undo();
            Assert.That(e.Current, Is.SameAs(start));
            e.DeletePoint(4);
            Assert.That(e.Current.Sketch.Roads.Count, Is.EqualTo(5));
            Incomplete(e.Current, SketchIssue.DeadEnd);
            Assert.That(e.CanRedo, Is.False);
        }

        [Test]
        public void MoveSnapsOnlyWhenRequestedAndRecordsOneUndo()
        {
            var e = new DraftEditor(Bay);
            var start = e.Current;
            e.BeginMove(2);
            Assert.That(e.MoveTo(327, 185, true), Is.EqualTo(RouteIssue.None));
            Assert.That(e.Current.Sketch.Points[2].Position, Is.EqualTo(new MapPosition(350, 150)));
            var snapped = e.Current;
            e.MoveTo(328, 186, true);
            Assert.That(e.Current, Is.SameAs(snapped));
            e.MoveTo(327, 185, false);
            e.EndStroke();
            var moved = e.Current;
            Assert.That(Stage.Parse(moved.ToJson()).Network.Points[2].Position, Is.EqualTo(new MapPosition(327, 185)));
            e.BeginMove(2);
            Assert.That(e.MoveTo(50, 150, false), Is.EqualTo(RouteIssue.Overlap));
            Assert.That(e.MoveTo(1100, 33, false), Is.EqualTo(RouteIssue.Outside));
            e.EndStroke();
            Assert.That(e.Current, Is.SameAs(moved));
            e.Undo();
            Assert.That(e.Current, Is.SameAs(start));
            Assert.That(e.CanUndo, Is.False);
        }

        [Test]
        public void InvalidLinksAndMarkerChangesDoNotPolluteHistory()
        {
            var e = new DraftEditor(Bay);
            Assert.That(e.Connect(0, 3), Is.EqualTo(RouteIssue.Direction));
            Assert.That(e.Connect(2, 1), Is.EqualTo(RouteIssue.Direction));
            Assert.That(e.Connect(2, 2), Is.EqualTo(RouteIssue.Repeated));
            Assert.That(e.Connect(1, 2), Is.EqualTo(RouteIssue.Repeated));
            Assert.That(e.Connect(1, 9), Is.EqualTo(RouteIssue.Outside));
            Assert.That(e.SetPointKind(2, PointKind.Entrance), Is.EqualTo(RouteIssue.Direction));
            Assert.That(e.SetPointKind(4, PointKind.Core), Is.EqualTo(RouteIssue.HasCore));
            Assert.That(e.PlacePoint(PointKind.Core, 500, 500, true, out _), Is.EqualTo(RouteIssue.HasCore));
            Assert.That(e.PlacePoint(PointKind.Entrance, 110, 150, false, out _), Is.EqualTo(RouteIssue.Overlap));
            Assert.That(e.PlacePoint(PointKind.Waypoint, 100, 450, true, out _, split: new[] { 42 }),
                Is.EqualTo(RouteIssue.Outside));
            Assert.That(e.CanUndo || e.Dirty, Is.False);
            Assert.Throws<InvalidOperationException>(() => e.BeginStroke(0));
            Assert.Throws<InvalidOperationException>(() => e.Current.WithRoute(new[] { 0, 1 }));
            Assert.Throws<InvalidOperationException>(() => new DraftEditor(new StageDraft("a:b", "X", 4, 4)).Connect(0, 1));
        }

        [Test]
        public void CyclesAreSavableAndHighlightAnActualMemberEvenWhenTheCoreIsDownstream()
        {
            var e = new DraftEditor(Bay);
            e.Connect(4, 3);
            Incomplete(e.Current, SketchIssue.Cycle);
            Assert.That(e.Current.Sketch.ProblemPoint, Is.AnyOf(3, 4));
            e.DeleteRoad(9);
            Assert.That(e.Current.IsPlayable);
            int a = Place(e, 250, 650);
            int b = Place(e, 450, 650, from: a);
            e.Connect(b, a);
            Incomplete(e.Current, SketchIssue.Cycle);
            Assert.That(e.Current.Sketch.ProblemPoint, Is.AnyOf(a, b));
        }

        [Test]
        public void PathExpansionStopsAtEightAndAnIncompleteNinthPathCanBeRepaired()
        {
            var e = Blank(32, 5);
            int previous = Place(e, 50, 250, PointKind.Entrance);
            int core = Place(e, 3150, 250, PointKind.Core);
            for (int i = 0; i < 4; i++)
            {
                int upper = Place(e, 150 + 400 * i, 150, from: previous);
                int lower = Place(e, 150 + 400 * i, 350, from: previous);
                previous = Place(e, 350 + 400 * i, 250, from: upper);
                e.Connect(lower, previous);
                if (i != 2) continue;
                e.Connect(previous, core);
                Assert.That(new Stage(e.Current).Network.Routes.Count, Is.EqualTo(8));
                e.Undo();
            }
            e.Connect(previous, core);
            Incomplete(e.Current, SketchIssue.TooManyRoutes);
            e.DeletePoint(previous - 1);
            Assert.That(new Stage(e.Current).Network.Routes.Count, Is.EqualTo(8));
        }

        [Test]
        public void AllFourPointGraphsAgreeWithTheFivePossibleSimplePaths()
        {
            // 0 is the sole entrance and 3 is the core. Enumerate every possible
            // directed graph under the endpoint rules using an independent path oracle.
            var edges = new[] { "01", "02", "03", "12", "13", "21", "23" };
            var paths = new[] { "03", "013", "023", "0123", "0213" };
            for (int mask = 0; mask < 1 << edges.Length; mask++)
            {
                var e = Blank();
                Place(e, 50, 350, PointKind.Entrance);
                Place(e, 350, 150);
                Place(e, 350, 550);
                Place(e, 850, 350, PointKind.Core);
                var chosen = edges.Where((edge, i) => (mask & (1 << i)) != 0).ToArray();
                foreach (var edge in chosen) e.Connect(edge[0] - '0', edge[1] - '0');
                var available = paths.Where(path => Enumerable.Range(0, path.Length - 1)
                    .All(i => chosen.Contains(path.Substring(i, 2)))).ToArray();
                bool complete = !(chosen.Contains("12") && chosen.Contains("21")) &&
                    available.SelectMany(p => p).Distinct().Count() == 4 &&
                    chosen.All(edge => available.Any(path => path.Contains(edge)));
                var draft = StageDraft.Parse(e.Current.ToJson());
                Assert.That(draft.IsPlayable, Is.EqualTo(complete), $"edges: {string.Join(",", chosen)}");
                if (complete)
                    Assert.That(new Stage(draft).Network.Routes.Select(r => string.Concat(r.Nodes)),
                        Is.EquivalentTo(available));
            }
        }

        [Test]
        public void EightEntrancesPreserveTheirOrderAndRejectANinthWithoutEditingTheGraph()
        {
            var e = Blank(12, 12);
            Place(e, 1050, 550, PointKind.Core);
            for (int i = 1; i <= 8; i++)
            {
                int entry = Place(e, 50, i * 100, PointKind.Entrance);
                e.Connect(entry, 0);
            }
            var draft = e.Current;
            Assert.That(e.PlacePoint(PointKind.Entrance, 50, 950, false, out _), Is.EqualTo(RouteIssue.NoSpace));
            Assert.That(e.Current, Is.SameAs(draft));
            var network = Stage.Parse(draft.ToJson()).Network;
            Assert.That(network.Routes.Select(r => r.Nodes[0]), Is.EqualTo(Enumerable.Range(1, 8)));
            Assert.That(network.Waves.Select(w => w.Groups.Count), Is.EqualTo(new[] { 4, 4 }));
        }

        [Test]
        public void DenseAndTinyMapsProvideActionableOutcomesWithoutAddingInvalidSites()
        {
            var e = Blank(2, 2);
            Place(e, 50, 50, PointKind.Entrance);
            Place(e, 150, 150, PointKind.Core, 0);
            Incomplete(e.Current, SketchIssue.NoSite);
            e.BeginMove(1);
            e.MoveTo(150, 50, false);
            e.EndStroke();
            var shortRoad = new Stage(e.Current).Network;
            Assert.That(shortRoad.Sites.Count, Is.EqualTo(2));
            Assert.That(shortRoad.Sites.All(s => s.Kind == SiteKind.Platform));
            e = Blank(32, 4);
            for (int i = 0; i < RoadNetwork.MaxPoints; i++)
                Place(e, 50 + i % 24 * 100, 50 + i / 24 * 200, i == 0 ? PointKind.Entrance :
                    i == RoadNetwork.MaxPoints - 1 ? PointKind.Core : PointKind.Waypoint, i - 1);
            Assert.That(new Stage(e.Current).Network.Points.Count, Is.EqualTo(RoadNetwork.MaxPoints));
            Assert.That(e.PlacePoint(PointKind.Waypoint, 3150, 350, false, out _), Is.EqualTo(RouteIssue.NoSpace));
            Assert.That(e.Connect(1, 3), Is.EqualTo(RouteIssue.None));
            Assert.That(e.Connect(1, 4), Is.EqualTo(RouteIssue.NoSpace));
        }

        [TestCase("missing")]
        [TestCase("unknown")]
        [TestCase("type")]
        [TestCase("extra")]
        [TestCase("entrances")]
        [TestCase("overlap")]
        [TestCase("role")]
        [TestCase("duplicate")]
        [TestCase("direction")]
        [TestCase("outside")]
        [TestCase("badId")]
        [TestCase("wrongVersion")]
        public void IncompleteDoesNotMeanMalformed(string fault)
        {
            var doc = JObject.Parse(Bay.ToJson());
            switch (fault)
            {
                case "missing": doc.Remove("core"); break;
                case "unknown": doc["roads"][0]["from"] = "ghost"; break;
                case "type": doc["points"][0]["x"] = 150.5; break;
                case "extra": doc["waves"] = new JArray(); break;
                case "entrances": doc["entrances"][0] = "south"; break;
                case "overlap": doc["points"][1]["x"] = 250; break;
                case "role": doc["core"] = "south"; break;
                case "duplicate": doc["roads"][0]["id"] = "r2"; break;
                case "direction": doc["roads"][0]["to"] = "south"; break;
                case "outside": doc["points"][0]["x"] = 1051; break;
                case "badId": doc["points"][0]["id"] = "bad id"; break;
                case "wrongVersion": doc["draftType"] = "unknown"; break;
            }
            Assert.That(StageDraft.TryParse(doc.ToString(), out _), Is.False);
        }
    }
}
