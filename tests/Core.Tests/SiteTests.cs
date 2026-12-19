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
    public sealed class SiteTests
    {
        private static StageDraft Load(string file) => StageDraft.Parse(File.ReadAllText(
            Path.Combine(TestContext.CurrentContext.TestDirectory, file + ".json")));

        // The original Step 3.2 draft put the block at an existing road vertex.
        private static StageDraft VertexGate()
        {
            var d = JObject.Parse(Load("tidegate").ToJson());
            ((JArray)d["points"]).Insert(1, new JObject { ["id"] = "lock", ["x"] = 450, ["y"] = 250 });
            d["roads"][0]["to"] = "lock";
            ((JArray)d["roads"]).Add(new JObject { ["id"] = "out", ["from"] = "lock", ["to"] = "east" });
            d["sites"][0] = new JObject { ["id"] = "gate", ["kind"] = "block", ["point"] = "lock", ["holdTicks"] = 60 };
            return StageDraft.Parse(d.ToString());
        }

        private static void Ok(RouteIssue result) => Assert.That(result, Is.EqualTo(RouteIssue.None));

        private static Battle Play(StageDraft draft)
        {
            var battle = new Battle(Stage.Parse(draft.ToJson()));
            for (int i = 0; i < draft.Sites.Count; i++) Assert.That(battle.ToggleSite(i));
            battle.Start();
            while (battle.State == Phase.Running && battle.Tick < 2000) battle.Step();
            Assert.That(battle.State, Is.Not.EqualTo(Phase.Running));
            return battle;
        }

        [TestCase(60, 100, Phase.Victory, 188, 2)]
        [TestCase(60, 99, Phase.Defeat, 260, 0)]
        [TestCase(1, 100, Phase.Defeat, 201, 0)]
        public void TidegateDependsOnRadiusAndHold(int hold, int range, Phase phase, int tick, int life)
        {
            var e = new DraftEditor(Load("tidegate"));
            Ok(e.SetSiteValue(0, hold));
            Ok(e.SetSiteValue(1, range));
            var b = Play(e.Current);
            Assert.That((b.State, b.Tick, b.Blocks, b.Health), Is.EqualTo((phase, tick, 2, life)));
            Assert.That(b.Defeated, Is.EqualTo(life));
        }

        [Test]
        public void CanFreezeSuggestionsThenReturnToTheUnchangedGraph()
        {
            var source = Load("prism-bay");
            var e = new DraftEditor(source);
            Assert.That(source.Sketch.AutomaticSites);
            Assert.That(source.Sites, Is.Empty);
            Ok(e.StartManualSites(true));
            Assert.That(e.Current.Sites, Is.EqualTo(source.Sketch.Preview.Sites));
            Assert.That(e.Current.Sketch.Points, Is.EqualTo(source.Sketch.Preview.Points));
            var frozen = StageDraft.Parse(e.Current.ToJson());
            Assert.That(frozen.Sketch.AutomaticSites, Is.False);
            Assert.That(Play(frozen).Tick, Is.EqualTo(314));
            Assert.Throws<NotSupportedException>(() => ((IList<DeploymentSite>)frozen.Sites).Clear());
            Ok(e.SetSiteValue(0, 140));
            Ok(e.SetSiteValue(2, 220));
            e.UseAutomaticSites();
            Assert.That(e.Current.ToJson(), Is.EqualTo(source.ToJson()));
            e.Undo();
            Assert.That(e.Current.Sites[2].Range, Is.EqualTo(220));
            Assert.That(e.Current.Sites[0].HoldTicks, Is.EqualTo(140));
            e.Undo();
            e.Undo();
            e.Undo();
            Assert.That(e.Dirty || e.CanUndo, Is.False);
            Ok(e.StartManualSites(false));
            Assert.That(e.Current.Sketch.Issue, Is.EqualTo(SketchIssue.NoSite));
            Assert.That(e.Current.Sketch.Points.Count, Is.EqualTo(source.Sketch.Points.Count));
        }

        [TestCase("tidegate")]
        [TestCase("twinwake")]
        public void DeletingAllSitesCreatesAPersistentIncompleteDraft(string file)
        {
            var e = new DraftEditor(Load(file));
            var n = new Stage(e.Current).Network;
            while (e.Current.Sites.Count != 0) Ok(e.RemoveSite(0));
            string json = e.Current.ToJson();
            var reopened = StageDraft.Parse(json);
            Assert.That(reopened.ToJson(), Is.EqualTo(json));
            Assert.That(reopened.IsPlayable || reopened.IsGrid, Is.False);
            Assert.That(reopened.Sites, Is.Empty);
            Assert.Throws<InvalidDataException>(() => Stage.Parse(json));
            var restored = new DraftEditor(reopened);
            if (n.Sites[0].OnRoad) Ok(restored.PlaceBlockOnRoad(n.Sites[0].Road, 450, 250, false));
            else Ok(restored.PlaceBlock(n.Sites[0].Point));
            var ready = Stage.Parse(restored.Current.ToJson()).Network;
            Assert.That(ready.Sites.Single().Kind, Is.EqualTo(SiteKind.Block));
            Assert.That(ready.Roads, Is.EqualTo(n.Roads));
            Assert.That(ready.Routes.Select(r => r.Length), Is.EqualTo(n.Routes.Select(r => r.Length)));
            Assert.That(ready.UnitCount, Is.EqualTo(n.UnitCount));
            Assert.That(n.Sites.Count, Is.GreaterThan(1));
        }

        [Test]
        public void RemovingAnEarlyStandReindexesEveryReferenceInBothFormats()
        {
            foreach (string source in new[] { "tidegate", "twinwake" })
            {
                var json = JObject.Parse(Load(source).ToJson());
                var points = (JArray)json["points"];
                var stand = points.Single(p => (string)p["id"] == (string)json["sites"][1]["point"]);
                stand.Remove();
                points.AddFirst(stand);
                var e = new DraftEditor(StageDraft.Parse(json.ToString()));
                var previous = new Stage(e.Current).Network;
                Assert.That(previous.Sites[1].Point, Is.Zero);
                Ok(e.RemoveSite(1));
                var next = Stage.Parse(e.Current.ToJson()).Network;
                Assert.That(next.Core, Is.EqualTo(previous.Core - 1));
                Assert.That(next.Sites.Select(s => s.Point), Is.EqualTo(previous.Sites
                    .Where((_, index) => index != 1).Select(s => s.OnRoad ? -1 : s.Point - 1)));
                for (int i = 0; i < previous.Routes.Count; i++)
                    Assert.That(next.Routes[i].Nodes, Is.EqualTo(previous.Routes[i].Nodes.Select(p => p - 1)));
                e.Undo();
                Assert.That(e.Current.ToJson(), Is.EqualTo(StageDraft.Parse(json.ToString()).ToJson()));
            }
        }

        [TestCase("prism-bay", 3, 950, 350, 3)]
        [TestCase("twinwake", 6, 805, 450, 2)]
        public void AttachingToASharedSegmentKeepsAllItinerariesAndSharesOneSlot(string file, int road, int x, int y, int count)
        {
            var e = new DraftEditor(Load(file));
            var before = e.Current;
            Ok(e.CheckBlockOnRoad(road, x, y, false));
            Assert.That(e.Current, Is.SameAs(before));
            Assert.That(e.CanUndo, Is.False);
            Ok(e.PlaceBlockOnRoad(road, x, y, false));
            var n = Stage.Parse(e.Current.ToJson()).Network;
            var site = n.Sites.Last();
            Assert.That(site.OnRoad);
            Assert.That(site.Road, Is.EqualTo(road));
            Assert.That(Enumerable.Range(0, n.Routes.Count).Count(i => n.StopsOn(i).Any(s => s.Site == n.Sites.Count - 1)),
                Is.EqualTo(count));
            Assert.That(n.SitePosition(n.Sites.Count - 1), Is.EqualTo(new MapPosition(x, y)));
            Assert.That(n.Roads, Is.EqualTo(before.Network?.Roads ?? before.Sketch.Roads));
            Assert.That(n.Points, Is.EqualTo(before.Network?.Points ?? before.Sketch.Points));
            Assert.That(site.HoldTicks, Is.EqualTo(60));
            e.Undo();
            Assert.That(e.Current, Is.SameAs(before));
            // Test spacing against an endpoint or an existing gate, never a plain bend.
            int blockedX = file == "prism-bay" ? 1020 : x - 90;
            var rejected = e.CheckBlockOnRoad(road, blockedX, y, false);
            Assert.That(rejected, Is.Not.EqualTo(RouteIssue.None));
            Assert.That(e.PlaceBlockOnRoad(road, blockedX, y, false), Is.EqualTo(rejected));
            Assert.That(e.Current, Is.SameAs(before));
            e.Redo();
            Assert.That(new Stage(e.Current).Network.Sites.Last(), Is.EqualTo(site));
        }

        [Test]
        public void ManualPlatformsCanPrecedeRoadsAndBlocksFollowTheirWaypoints()
        {
            var e = new DraftEditor(StageDraft.BlankRoads("local:gate", "Gate", 9, 5));
            Ok(e.PlacePlatform(403, 59, true));
            e = new DraftEditor(StageDraft.Parse(e.Current.ToJson()));
            Assert.That(e.Current.Sketch.Issue, Is.EqualTo(SketchIssue.MissingEntrance));
            Ok(e.PlacePoint(PointKind.Entrance, 50, 250, false, out int a));
            Ok(e.PlacePoint(PointKind.Waypoint, 450, 250, false, out int m, a));
            Assert.That(e.PlaceBlock(m), Is.EqualTo(RouteIssue.BlockAnchor));
            Ok(e.PlacePoint(PointKind.Core, 850, 250, false, out int c, m));
            Ok(e.PlaceBlock(m));
            Assert.That(e.PlaceBlock(a), Is.EqualTo(RouteIssue.BlockAnchor));
            Assert.That(e.PlaceBlock(c), Is.EqualTo(RouteIssue.BlockAnchor));
            Assert.That(e.PlaceBlock(m), Is.EqualTo(RouteIssue.SiteOccupied));
            Assert.That(e.Connect(m, 0), Is.EqualTo(RouteIssue.PlatformLinked));
            Assert.That(e.SetPointKind(0, PointKind.Entrance), Is.EqualTo(RouteIssue.PlatformLinked));
            e.MarkSaved();
            var oldBattle = new Stage(e.Current);
            e.BeginMove(m);
            Ok(e.MoveTo(475, 275, false));
            Ok(e.MoveTo(500, 305, false));
            e.EndStroke();
            var moved = Stage.Parse(e.Current.ToJson()).Network;
            Assert.That(moved.Points[moved.Sites[1].Point].Position, Is.EqualTo(new MapPosition(500, 305)));
            Assert.That(oldBattle.Network.Points[m].Position, Is.EqualTo(new MapPosition(450, 250)));
            e.Undo();
            Assert.That(e.Dirty, Is.False);
            Ok(e.DeletePoint(m));
            Assert.That(e.Current.Sites.Single().Kind, Is.EqualTo(SiteKind.Platform));
            Assert.That(StageDraft.Parse(e.Current.ToJson()).Sketch.Issue, Is.EqualTo(SketchIssue.DeadEnd));
            e.Undo();
            e.UseAutomaticSites();
            Assert.That(e.Current.Sketch.Points.Count, Is.EqualTo(3));
            Assert.That(e.Current.Sketch.Entrances.Single(), Is.Zero);
            Assert.That(e.Current.IsPlayable);
        }

        [Test]
        public void CrossingGateStopsOnlyItsChosenRoadWithoutSplitting()
        {
            var e = new DraftEditor(Load("prism-bay"));
            Ok(e.StartManualSites(false));
            Ok(e.PlaceBlockOnRoad(1, 450, 350, false));
            var graph = e.Current.Sketch;
            Assert.That(graph.Roads.Count, Is.EqualTo(9));
            Assert.That(graph.Points.Count, Is.EqualTo(9));
            Assert.That(graph.Preview.Routes.Count, Is.EqualTo(3));
            Assert.That(graph.Sites.Single().Road, Is.EqualTo(1));
            Assert.That(Enumerable.Range(0, 3).Count(i => graph.Preview.StopsOn(i).Count != 0), Is.EqualTo(1));
            Assert.That(graph.Roads[5].From, Is.EqualTo(6));
            Assert.That(graph.Roads[5].To, Is.EqualTo(7));
        }

        [Test]
        public void HoverDoesNotConsumeUndoOrCloseAnActiveStroke()
        {
            var e = new DraftEditor(VertexGate());
            var initial = e.Current;
            Assert.That(e.CheckBlock(0), Is.EqualTo(RouteIssue.BlockAnchor));
            Assert.That(e.CheckBlock(1), Is.EqualTo(RouteIssue.SiteOccupied));
            Assert.That(e.CheckBlockOnRoad(0, 149, 250, false), Is.EqualTo(RouteIssue.MarkerSpacing));
            Ok(e.CheckBlockOnRoad(0, 150, 250, false));
            Ok(e.RemoveSite(0));
            e.BeginMove(1);
            Ok(e.MoveTo(550, 250, false));
            Ok(e.CheckBlock(1));
            Ok(e.CheckPlatform(250, 150, false));
            Ok(e.MoveTo(600, 250, false));
            e.EndStroke();
            e.Undo();
            Assert.That(e.Current.Sketch.Points[1].Position, Is.EqualTo(new MapPosition(450, 250)));
            e.Undo();
            Assert.That(e.Current, Is.SameAs(initial));
            Assert.That(e.CanUndo, Is.False);
        }

        [Test]
        public void BothRoadAndPlatformEditsRespectTheSameClearance()
        {
            var e = new DraftEditor(VertexGate());
            Assert.That(e.CheckPlatform(250, 176, false), Is.EqualTo(RouteIssue.Clearance));
            Assert.That(e.PlacePlatform(250, 176, false), Is.EqualTo(RouteIssue.Clearance));
            Assert.That(e.PlacePlatform(50, 170, false), Is.EqualTo(RouteIssue.MarkerSpacing));
            Assert.That(e.PlacePlatform(20, 250, false), Is.EqualTo(RouteIssue.Overlap));
            Assert.That(e.PlacePlatform(901, 50, false), Is.EqualTo(RouteIssue.Outside));
            Assert.That(e.CanUndo || e.Dirty, Is.False);
            Ok(e.CheckPlatform(250, 175, false));
            Ok(e.PlacePlatform(250, 175, false));
            e.MarkSaved();
            e.BeginMove(0);
            Assert.That(e.MoveTo(50, 235, false), Is.EqualTo(RouteIssue.Clearance));
            e.EndStroke();
            e.BeginMove(e.Current.Sites[2].Point);
            Assert.That(e.MoveTo(250, 176, false), Is.EqualTo(RouteIssue.Clearance));
            e.EndStroke();
            Assert.That(e.Dirty, Is.False);
            e.BeginMove(3);
            Ok(e.MoveTo(502, 57, true));
            e.EndStroke();
            Assert.That(Stage.Parse(e.Current.ToJson()).Network.Points[3].Position, Is.EqualTo(new MapPosition(550, 50)));
        }

        [Test]
        public void CapacityAndValueChecksNeverPolluteHistory()
        {
            var e = new DraftEditor(Load("tidegate"));
            foreach (int x in new[] { 50, 150, 250, 350, 450, 550 }) Ok(e.PlacePlatform(x, 50, false));
            Assert.That(e.Current.Sites.Count, Is.EqualTo(8));
            e.MarkSaved();
            Assert.That(e.CheckBlockOnRoad(0, 650, 250, false), Is.EqualTo(RouteIssue.SiteLimit));
            Assert.That(e.CheckBlock(1), Is.EqualTo(RouteIssue.SiteLimit));
            Assert.That(e.CheckPlatform(650, 50, false), Is.EqualTo(RouteIssue.SiteLimit));
            Assert.That(e.PlacePlatform(650, 50, false), Is.EqualTo(RouteIssue.SiteLimit));
            Assert.That(e.PlaceBlockOnRoad(0, 650, 250, false), Is.EqualTo(RouteIssue.SiteLimit));
            Assert.That(e.SetSiteValue(0, 0), Is.EqualTo(RouteIssue.InvalidSetting));
            Assert.That(e.SetSiteValue(0, 301), Is.EqualTo(RouteIssue.InvalidSetting));
            Assert.That(e.SetSiteValue(1, 49), Is.EqualTo(RouteIssue.InvalidSetting));
            Assert.That(e.SetSiteValue(1, 801), Is.EqualTo(RouteIssue.InvalidSetting));
            Assert.That(e.RemoveSite(-1), Is.EqualTo(RouteIssue.Outside));
            Ok(e.SetSiteValue(1, 100));
            Assert.That(e.Dirty, Is.False);
            Ok(e.SetSiteValue(0, 300));
            Ok(e.SetSiteValue(1, 800));
            var n = Stage.Parse(e.Current.ToJson()).Network;
            Assert.That((n.Sites[0].HoldTicks, n.Sites[1].Range), Is.EqualTo((300, 800)));
            Assert.That(n.Sites.Select(s => s.Id).Distinct().Count(), Is.EqualTo(8));
        }

        [TestCase("null")]
        [TestCase("repeated")]
        [TestCase("wrongField")]
        [TestCase("unknown")]
        [TestCase("role")]
        [TestCase("endpoint")]
        [TestCase("overlap")]
        [TestCase("range")]
        [TestCase("delay")]
        [TestCase("linked")]
        [TestCase("id")]
        public void RejectMalformedSitesEvenInSketches(string fault)
        {
            var doc = JObject.Parse(VertexGate().ToJson());
            var sites = doc["sites"];
            switch (fault)
            {
                case "null": doc["sites"] = JValue.CreateNull(); break;
                case "repeated": sites[1]["point"] = "lock"; break;
                case "wrongField": sites[0]["range"] = 80; break;
                case "unknown": sites[1]["point"] = "nowhere"; break;
                case "role": sites[0]["kind"] = "tower"; break;
                case "endpoint": sites[0]["point"] = "east"; break;
                case "overlap": doc["points"][3]["y"] = 175; break;
                case "range": sites[1]["range"] = 801; break;
                case "delay": sites[0]["holdTicks"] = 0; break;
                case "linked": doc["roads"][0]["to"] = "pier"; break;
                case "id": sites[1]["id"] = "gate"; break;
            }
            Assert.That(StageDraft.TryParse(doc.ToString(), out _), Is.False);
        }
    }
}
