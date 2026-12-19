using System.IO;
using System.Linq;
using Hxls.Content;
using Hxls.Simulation;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed class SlidingBlockTests
    {
        private static StageDraft Load(string name) => StageDraft.Parse(File.ReadAllText(
            Path.Combine(TestContext.CurrentContext.TestDirectory, name + ".json")));

        private static void Ok(RouteIssue result) => Assert.That(result, Is.EqualTo(RouteIssue.None));

        private static void SameRoads(StageDraft a, StageDraft b)
        {
            var before = a.Network ?? a.Sketch.Preview;
            var after = b.Network ?? b.Sketch.Preview;
            Assert.That(after.Points, Is.EqualTo(before.Points));
            Assert.That(after.Roads, Is.EqualTo(before.Roads));
            Assert.That(after.Routes.Count, Is.EqualTo(before.Routes.Count));
            for (int i = 0; i < before.Routes.Count; i++)
            {
                Assert.That(after.Routes[i].Roads, Is.EqualTo(before.Routes[i].Roads));
                Assert.That(after.Routes[i].Nodes, Is.EqualTo(before.Routes[i].Nodes));
                Assert.That(after.Routes[i].Offsets, Is.EqualTo(before.Routes[i].Offsets));
            }
        }

        [Test]
        public void DragProjectsToRoadAndSavesWithoutInventingWaypoints()
        {
            var before = Load("tidegate");
            var e = new DraftEditor(before);
            var old = new Stage(before);
            e.BeginSiteMove(0);
            Ok(e.MoveTo(350, 120, false));
            Ok(e.MoveTo(615, 420, false));
            Ok(e.MoveTo(615, 222, true));
            e.EndStroke();
            var moved = e.Current;
            Assert.That(moved.SitePosition(0), Is.EqualTo(new MapPosition(650, 250)));
            Assert.That(old.Network.SitePosition(0), Is.EqualTo(new MapPosition(450, 250)));
            Assert.That(moved.Sites[0].Along, Is.EqualTo(7500));
            Assert.That(moved.Sites[0].Id, Is.EqualTo(before.Sites[0].Id));
            SameRoads(before, moved);
            e.Undo();
            Assert.That(e.Current, Is.SameAs(before));
            Assert.That(e.CanUndo || e.Dirty, Is.False);
            e.Redo();
            Ok(e.SetSiteValue(0, 77));
            var json = JObject.Parse(e.Current.ToJson());
            Assert.That(json["sites"][0]["point"], Is.Null);
            Assert.That((string)json["sites"][0]["road"], Is.EqualTo("channel"));
            var read = StageDraft.Parse(json.ToString());
            SameRoads(before, read);
            Assert.That(read.Sites[0].HoldTicks, Is.EqualTo(77));
            Assert.That(read.SitePosition(0), Is.EqualTo(moved.SitePosition(0)));
            Assert.That(new Stage(read).Network.StopsOn(0).Single().Distance, Is.EqualTo(600));
        }

        [Test]
        public void InvalidDropAndReturningToStartLeaveNoHistory()
        {
            var before = Load("tidegate");
            var e = new DraftEditor(before);
            e.BeginSiteMove(0);
            Ok(e.MoveTo(610, 401, false));
            Assert.That(e.MoveTo(130, 280, false), Is.EqualTo(RouteIssue.MarkerSpacing));
            e.EndStroke();
            e.BeginSiteMove(0);
            Ok(e.MoveTo(610, 401, false));
            Assert.That(e.MoveTo(-1, 250, false), Is.EqualTo(RouteIssue.Outside));
            e.EndStroke();
            e.BeginSiteMove(0);
            Ok(e.MoveTo(621, 250, false));
            Ok(e.MoveTo(450, 300, false));
            e.EndStroke();
            Assert.That(e.Current, Is.SameAs(before));
            Assert.That(e.CanUndo || e.Dirty, Is.False);
        }

        [Test]
        public void SnapProjectsBackOntoDiagonalInsteadOfCreatingABend()
        {
            var e = new DraftEditor(StageDraft.BlankRoads("local:slope", "Slope", 9, 6));
            Ok(e.PlacePoint(PointKind.Entrance, 50, 100, false, out int start));
            Ok(e.PlacePoint(PointKind.Core, 850, 500, false, out _, start));
            var road = e.Current.Sketch;
            Ok(e.CheckBlockOnRoad(0, 325, 316, true, out var preview));
            Ok(e.PlaceBlockOnRoad(0, 325, 316, true));
            var n = new Stage(e.Current).Network;
            Assert.That(n.SitePosition(0), Is.EqualTo(preview));
            Assert.That(preview.DistanceSquared(new MapPosition(390, 270)), Is.LessThanOrEqualTo(2));
            Assert.That(n.Points, Is.EqualTo(road.Points));
            Assert.That(n.Roads, Is.EqualTo(road.Roads));
            Assert.That(n.Routes[0].PositionAt(n.StopsOn(0).Single().Distance), Is.EqualTo(preview));
            e.BeginSiteMove(0);
            Ok(e.MoveTo(670, 430, true));
            e.EndStroke();
            var at = e.Current.SitePosition(0);
            Assert.That(at.X - 2 * at.Y + 150, Is.InRange(-2, 2));
            Assert.That(e.Current.Sketch.Roads, Is.EqualTo(road.Roads));
        }

        [Test]
        public void ReturnToVisibleDiagonalPositionPreservesExactSavedFractionAndRedo()
        {
            var e = new DraftEditor(StageDraft.BlankRoads("local:offset", "Offset", 9, 6));
            Ok(e.PlacePoint(PointKind.Entrance, 50, 100, false, out int start));
            Ok(e.PlacePoint(PointKind.Core, 850, 500, false, out _, start));
            Ok(e.PlaceBlockOnRoad(0, 310, 310, false));
            var before = e.Current;
            var origin = before.SitePosition(0);
            Assert.That(before.Sites[0].Along, Is.EqualTo(3650));
            e = new DraftEditor(before);
            Ok(e.SetSiteValue(0, 7));
            e.Undo();
            e.BeginSiteMove(0);
            Ok(e.MoveTo(635, 400, false));
            Ok(e.MoveTo(origin.X, origin.Y, false));
            e.EndStroke();
            Assert.That(e.Current, Is.SameAs(before));
            Assert.That(e.CanUndo || e.Dirty, Is.False);
            e.Redo();
            Assert.That(e.Current.Sites[0].HoldTicks, Is.EqualTo(7));
        }

        [TestCase("tidegate")]
        [TestCase("twinwake")]
        public void MovingAnExistingBlockReusesTheUnchangedNetworkAndWaves(string name)
        {
            var e = new DraftEditor(Load(name));
            var initial = e.Current;
            var before = new Stage(initial).Network;
            int x = name == "tidegate" ? 550 : 805;
            int y = name == "tidegate" ? 250 : 450;
            e.BeginSiteMove(0);
            Ok(e.MoveTo(x, y, false));
            var first = e.Current;
            Ok(e.MoveTo(x, y, false));
            Assert.That(e.Current, Is.SameAs(first));
            e.EndStroke();
            Ok(e.SetSiteValue(0, 85));
            var after = new Stage(e.Current).Network;
            Assert.That(after.Points, Is.SameAs(before.Points));
            Assert.That(after.Roads, Is.SameAs(before.Roads));
            Assert.That(after.Routes, Is.SameAs(before.Routes));
            Assert.That(after.Waves, Is.SameAs(before.Waves));
            Assert.That(after.SitePosition(0), Is.EqualTo(new MapPosition(x, y)));
            Assert.That(after.Sites[0].HoldTicks, Is.EqualTo(85));
            Assert.That(before.Sites[0].HoldTicks, Is.EqualTo(60));
            Assert.That(before.SitePosition(0), Is.Not.EqualTo(after.SitePosition(0)));
        }

        [Test]
        public void StraightSketchCanRecommendAndAdoptAnInteriorBlockWithoutABend()
        {
            var e = new DraftEditor(StageDraft.BlankRoads("local:direct", "Direct", 9, 5));
            Ok(e.PlacePoint(PointKind.Entrance, 50, 250, false, out int start));
            Ok(e.PlacePoint(PointKind.Core, 850, 250, false, out _, start));
            var before = e.Current;
            var preview = before.Sketch.Preview;
            Assert.That(preview.Sites[0].Kind, Is.EqualTo(SiteKind.Block));
            Assert.That(preview.SitePosition(0), Is.EqualTo(new MapPosition(450, 250)));
            Assert.That(before.Sites, Is.Empty);
            Ok(e.StartManualSites(true));
            Assert.That(e.Current.Sites[0].OnRoad);
            e.BeginSiteMove(0);
            Ok(e.MoveTo(250, 320, false));
            e.EndStroke();
            Assert.That(new Stage(e.Current).Network.SitePosition(0), Is.EqualTo(new MapPosition(250, 250)));
            e.UseAutomaticSites();
            Assert.That(e.Current.ToJson(), Is.EqualTo(before.ToJson()));
        }

        [Test]
        public void CrossingCannotStealADrag()
        {
            var e = new DraftEditor(Load("prism-bay"));
            Ok(e.StartManualSites(false));
            Ok(e.PlaceBlockOnRoad(1, 350, 250, false));
            var initial = e.Current;
            e.BeginSiteMove(0);
            Ok(e.MoveTo(450, 350, false));
            Ok(e.MoveTo(500, 300, false)); // On the other road, past the visual crossing.
            e.EndStroke();
            SameRoads(initial, e.Current);
            Assert.That(e.Current.Sites[0].Road, Is.EqualTo(1));
            Assert.That(e.Current.SitePosition(0), Is.EqualTo(new MapPosition(450, 350)));
            Assert.That(e.Current.Sketch.Preview.StopsOn(2), Is.Empty);
        }

        [Test]
        public void GateCanLeaveAndReturnToJunctionWithoutDraggingIt()
        {
            var before = Load("twinwake");
            var e = new DraftEditor(before);
            e.BeginSiteMove(0);
            Ok(e.MoveTo(805, 495, false));
            e.EndStroke();
            var shared = e.Current.Network;
            Assert.That(shared.SitePosition(0), Is.EqualTo(new MapPosition(805, 450)));
            Assert.That(shared.StopsOn(0).Single().Site, Is.EqualTo(shared.StopsOn(1).Single().Site));
            SameRoads(before, e.Current);
            e.BeginSiteMove(0);
            Ok(e.MoveTo(675, 450, false));
            Ok(e.MoveTo(580, 375, false));
            e.EndStroke();
            Assert.That(e.Current.Network.StopsOn(0).Count, Is.EqualTo(1));
            Assert.That(e.Current.Network.StopsOn(1), Is.Empty);
            SameRoads(before, e.Current);
            e.BeginSiteMove(0);
            Ok(e.MoveTo(675, 450, false));
            e.EndStroke();
            Assert.That(e.Current.ToJson(), Is.EqualTo(before.ToJson()));
        }

        [Test]
        public void FullPointAndRoadBudgetsDoNotBlockDeployment()
        {
            var e = new DraftEditor(StageDraft.BlankRoads("local:full", "Full", 16, 6));
            int previous = -1;
            for (int i = 0; i < 48; i++)
            {
                int column = i / 8 % 2 == 0 ? i % 8 : 7 - i % 8;
                var kind = i == 0 ? PointKind.Entrance : i == 47 ? PointKind.Core : PointKind.Waypoint;
                Ok(e.PlacePoint(kind, 50 + column * 200, 50 + i / 8 * 100, false, out int next, previous));
                previous = next;
            }
            Ok(e.Connect(2, 5));
            Ok(e.PlaceBlockOnRoad(0, 150, 50, false));
            Assert.That(e.Current.Sketch.Points.Count, Is.EqualTo(48));
            Assert.That(e.Current.Sketch.Roads.Count, Is.EqualTo(48));
            Assert.That(e.Current.IsPlayable);
            Assert.That(e.PlacePlatform(50, 250, false), Is.EqualTo(RouteIssue.NoSpace));
        }

        [Test]
        public void ALongDragCanFollowTheBendInEitherDirectionInOneUndoStep()
        {
            var before = Load("twinwake");
            var e = new DraftEditor(before);
            e.BeginSiteMove(0);
            Ok(e.MoveTo(810, 485, false));
            Ok(e.MoveTo(1003, 368, false));
            e.EndStroke();
            var moved = e.Current;
            SameRoads(before, moved);
            Assert.That(moved.Network.Roads[moved.Sites[0].Road].Id, Is.EqualTo("rise"));
            Assert.That(moved.SitePosition(0).DistanceSquared(new MapPosition(1003, 368)), Is.LessThanOrEqualTo(2));
            Assert.That(moved.Network.StopsOn(0).Single().Site, Is.EqualTo(moved.Network.StopsOn(1).Single().Site));
            e.Undo();
            Assert.That(e.Current, Is.SameAs(before));
            e.Redo();
            e.BeginSiteMove(0);
            Ok(e.MoveTo(805, 450, false));
            Ok(e.MoveTo(675, 450, false));
            e.EndStroke();
            Assert.That(e.Current.ToJson(), Is.EqualTo(before.ToJson()));
        }

        [Test]
        public void SavingASlideOnlyChangesArrivalAtTheDeployedGate()
        {
            var original = Load("tidegate");
            var e = new DraftEditor(original);
            e.BeginSiteMove(0);
            Ok(e.MoveTo(550, 350, false));
            e.EndStroke();
            var a = new Stage(original);
            var b = Stage.Parse(e.Current.ToJson());
            int FirstHold(Stage stage)
            {
                var battle = new Battle(stage);
                Assert.That(battle.ToggleSite(0));
                battle.Start();
                while (battle.Blocks == 0 && battle.Tick < 150) battle.Step();
                var stopped = battle.Runners.Single(r => r.HeldAt == 0);
                Assert.That(stopped.Route.PositionAt(stopped.RoadProgress / stage.TravelTicks),
                    Is.EqualTo(stage.Network.SitePosition(0)));
                return battle.Tick;
            }
            Assert.That(FirstHold(a), Is.EqualTo(64));
            Assert.That(FirstHold(b), Is.EqualTo(80));

            var before = new Battle(a);
            var after = new Battle(b);
            before.Start();
            after.Start();
            while (before.State == Phase.Running && before.Tick < 300)
            {
                before.Step();
                after.Step();
                Assert.That(after.Runners.Select(r => (r.Id, r.RoadProgress)),
                    Is.EqualTo(before.Runners.Select(r => (r.Id, r.RoadProgress))));
                Assert.That((after.State, after.Health), Is.EqualTo((before.State, before.Health)));
            }
            Assert.That(before.State, Is.EqualTo(Phase.Defeat));
        }

        [Test]
        public void MultipleGatesStopFastTargetsInTravelOrder()
        {
            var e = new DraftEditor(Load("tidegate"));
            Ok(e.RemoveSite(1));
            Ok(e.PlaceBlockOnRoad(0, 630, 250, false));
            Ok(e.PlaceBlockOnRoad(0, 280, 250, false));
            for (int slot = 0; slot < 3; slot++) Ok(e.SetSiteValue(slot, 1));
            e.SketchSettings("Fast", 1, 2);
            var stage = Stage.Parse(e.Current.ToJson());
            Assert.That(stage.Network.StopsOn(0).Select(s => s.Site), Is.EqualTo(new[] { 2, 0, 1 }));
            Assert.That(stage.Network.StopsOn(0).Select(s => s.Distance), Is.EqualTo(new[] { 230, 400, 580 }));
            var battle = new Battle(stage);
            for (int slot = 0; slot < 3; slot++) Assert.That(battle.ToggleSite(slot));
            battle.Start();
            int count = 0;
            while (battle.State == Phase.Running && battle.Tick < 200)
            {
                battle.Step();
                if (count == battle.Blocks) continue;
                var held = battle.Runners.Single(u => u.HeldAt >= 0);
                Assert.That(held.HeldAt, Is.EqualTo(new[] { 2, 0, 1 }[count % 3]));
                Assert.That(held.Route.PositionAt(held.RoadProgress / stage.TravelTicks),
                    Is.EqualTo(stage.Network.SitePosition(held.HeldAt)));
                count++;
            }
            Assert.That(count, Is.EqualTo(6));
            var empty = new Battle(stage);
            empty.Start();
            while (empty.State == Phase.Running && empty.Tick < 200) empty.Step();
            Assert.That(empty.Tick, Is.EqualTo(80), "undeployed stops never change traversal");
        }

        [TestCase(775)]
        [TestCase(805)]
        [TestCase(850)]
        public void ExplicitSplitAndCollapsePreserveExistingBlock(int splitX)
        {
            var e = new DraftEditor(Load("twinwake"));
            Ok(e.PlaceBlockOnRoad(6, 805, 450, false));
            var initial = e.Current;
            Ok(e.InsertBend(6, splitX, 450, false));
            Assert.That(e.Current.SitePosition(3), Is.EqualTo(initial.SitePosition(3)));
            Assert.That(e.Current.Network.StopsOn(1).Count, Is.EqualTo(2));
            Ok(e.RemoveBend(e.Current.Network.Points.Count - 1));
            SameRoads(initial, e.Current);
            Assert.That(e.Current.SitePosition(3), Is.EqualTo(initial.SitePosition(3)));
            Assert.That(Stage.Parse(e.Current.ToJson()).Network.StopsOn(0).Count, Is.EqualTo(2));
        }

        [Test]
        public void SketchSplitReindexAndDeleteHaveNoDanglingReferences()
        {
            var e = new DraftEditor(Load("prism-bay"));
            Ok(e.StartManualSites(false));
            Ok(e.PlaceBlockOnRoad(3, 950, 350, false));
            var position = e.Current.SitePosition(0);
            Ok(e.PlacePoint(PointKind.Waypoint, 900, 350, false, out int bend, split: new[] { 3 }));
            Assert.That(e.Current.Sites[0].Road, Is.EqualTo(9));
            Assert.That(e.Current.SitePosition(0), Is.EqualTo(position));
            Ok(e.DeleteRoad(1));
            Assert.That(e.Current.Sites[0].Road, Is.EqualTo(8));
            Assert.That(StageDraft.Parse(e.Current.ToJson()).SitePosition(0), Is.EqualTo(position));
            Ok(e.DeletePoint(bend));
            Assert.That(e.Current.Sites, Is.Empty);
            e.Undo();
            Assert.That(e.Current.SitePosition(0), Is.EqualTo(position));
            Ok(e.DeleteRoad(8));
            Assert.That(e.Current.Sites, Is.Empty);
            Assert.That(StageDraft.Parse(e.Current.ToJson()).Sketch.AutomaticSites, Is.False);
        }

        [Test]
        public void ARepeatedSegmentKeepsEveryPassEvenAtTheStepLimit()
        {
            var doc = JObject.Parse(Load("twinwake").ToJson());
            ((JArray)doc["roads"]).Add(new JObject { ["id"] = "back", ["from"] = "wharf", ["to"] = "north" });
            var path = (JArray)doc["routes"][0]["roads"];
            for (int i = 0; i < 21; i++)
            {
                path.Insert(1, "back");
                path.Insert(2, "n1");
            }
            var before = StageDraft.Parse(doc.ToString());
            var e = new DraftEditor(before);
            Ok(e.PlaceBlockOnRoad(0, 200, 150, false));
            SameRoads(before, e.Current);
            var stops = Stage.Parse(e.Current.ToJson()).Network.StopsOn(0);
            Assert.That(stops.Count(s => s.Site == 3), Is.EqualTo(22));
            Assert.That(stops.Select(s => s.Distance), Is.Ordered.Ascending);
        }

        [TestCase("zero")]
        [TestCase("end")]
        [TestCase("missing")]
        [TestCase("mixed")]
        [TestCase("fraction")]
        [TestCase("unknown")]
        [TestCase("kind")]
        [TestCase("overlap")]
        public void InvalidRoadAnchorsCannotEnterTheEditor(string error)
        {
            var doc = JObject.Parse(Load("tidegate").ToJson());
            var site = (JObject)doc["sites"][0];
            switch (error)
            {
                case "zero": site["along"] = 0; break;
                case "end": site["along"] = 10000; break;
                case "missing": site.Remove("along"); break;
                case "mixed": site["point"] = "west"; break;
                case "fraction": site["along"] = 0.5; break;
                case "unknown": site["road"] = "other"; break;
                case "kind": site["kind"] = "platform"; break;
                case "overlap": site["along"] = 1000; break;
            }
            Assert.That(StageDraft.TryParse(doc.ToString(), out _), Is.False);
        }
    }
}
