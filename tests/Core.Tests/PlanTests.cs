using System;
using System.IO;
using System.Linq;
using Hxls.Content;
using Hxls.Simulation;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed class PlanTests
    {
        private static DraftEditor Open(string id = "prism-bay") =>
            new DraftEditor(StageDraft.Parse(File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, id + ".json"))));

        private static void Ok(PlanIssue result) => Assert.That(result, Is.EqualTo(PlanIssue.None));

        private static StageDraft RoundTrip(DraftEditor e)
        {
            string json = e.Current.ToJson();
            var restored = StageDraft.Parse(json);
            Assert.That(restored.ToJson(), Is.EqualTo(json));
            return restored;
        }

        [Test]
        public void AdoptingFreezesThePlanAndLeavesSitesIndependent()
        {
            var e = Open();
            var old = e.Current;
            Ok(e.AdoptPlan());
            Assert.That(e.Current.Sketch.AutomaticPlan, Is.False);
            Assert.That(e.Current.Sketch.AutomaticSites);
            Assert.That(e.Current.Plan.Routes, Is.SameAs(old.Plan.Routes));
            Assert.That(e.Current.Plan.Waves, Is.SameAs(old.Plan.Waves));
            var obj = JObject.Parse(e.Current.ToJson());
            Assert.That((int)obj["formatVersion"], Is.EqualTo(4));
            Assert.That(obj["sites"], Is.Null);
            var custom = e.Current;
            e.StartManualSites(false);
            Assert.That(RoundTrip(e).Sketch.Issue, Is.EqualTo(SketchIssue.NoSite));
            Ok(e.RenameRoute(0, "北 · 灯塔"));
            Assert.That(RoundTrip(e).Plan.Routes[0].Name, Is.EqualTo("北 · 灯塔"));
            e.UseAutomaticSites();
            Assert.That(RoundTrip(e).IsPlayable);
            Ok(e.UseAutomaticPlan());
            Assert.That(RoundTrip(e).ToJson(), Is.EqualTo(old.ToJson()));
            for (int i = 0; i < 4; i++) e.Undo();
            Assert.That(e.Current, Is.SameAs(custom));
            e.Undo();
            Assert.That(e.Dirty, Is.False);
            e.Redo();
            Assert.That(e.Current, Is.SameAs(custom));
        }

        [Test]
        public void ManualSelectionOwnsItsPathAndCanLeaveRoadsUnused()
        {
            var e = Open();
            var path = new[] { 0, 7, 8, 3 };
            Ok(e.AddRoute("北岬", path));
            path[0] = 4;
            Assert.That(e.Current.Plan.Routes.Single().Roads.First(), Is.Zero);
            Assert.That(e.Current.Plan.Waves.Single().Groups.Single().Route, Is.Zero);
            Ok(e.AddRoute("南岸", new[] { 4, 5, 6, 3 }));
            Ok(e.AddGroup(0, 1));
            var before = e.Current;
            var battle = new Battle(new Stage(before));
            Ok(e.ReplaceRoute(0, "近岸", new[] { 0, 1, 2, 3 }));
            var after = RoundTrip(e);
            Assert.That(after.Plan.Routes[0].Id, Is.EqualTo(before.Plan.Routes[0].Id));
            Assert.That(after.Plan.Waves[0].Groups[1].Route, Is.EqualTo(1));
            Assert.That(after.Sketch.Roads.Count, Is.EqualTo(9));
            Assert.That(battle.Map.Network.Routes[0].Name, Is.EqualTo("北岬"));
            Assert.That(after.Sketch.Preview.Routes[0].Name, Is.EqualTo("近岸"));
            e.Undo();
            Assert.That(e.Current, Is.SameAs(before));
        }

        [TestCase("")]
        [TestCase("  ")]
        [TestCase("line\nbreak")]
        [TestCase("x\u2029y")]
        [TestCase("123456789012345678901234567890123")]
        public void RejectsUnusableLabelsWithoutTouchingRedo(string name)
        {
            var e = Open();
            Ok(e.AdoptPlan());
            e.Undo();
            Assert.That(e.RenameRoute(0, name), Is.EqualTo(PlanIssue.InvalidName));
            Assert.That(e.RenameRoute(0, "path2"), Is.EqualTo(PlanIssue.DuplicateName));
            Assert.That(e.CanRedo && !e.Dirty);
        }

        [Test]
        public void CrossingDoesNotConnectAndPathsMustRunFromAnEntranceToCore()
        {
            var e = Open();
            foreach (var bad in new[] { null, Array.Empty<int>(), new[] { 1, 2, 3 }, new[] { 0, 1 },
                new[] { 0, 1, 6, 3 }, new[] { 0, 5, 6, 3 }, new[] { 0, 7, -1 }, new[] { 99 },
                Enumerable.Repeat(0, 49).ToArray() })
                Assert.That(e.AddRoute("Test", bad), Is.EqualTo(PlanIssue.InvalidPath));
            Assert.That(e.CanUndo || e.Dirty, Is.False);
        }

        [Test]
        public void RemovingUnusedRouteRebasesGroupsAcrossEveryWaveAndPreservesIds()
        {
            var e = Open("bellport");
            Assert.That(e.DeleteRoute(1), Is.EqualTo(PlanIssue.RouteInUse));
            Ok(e.SetGroup(0, 1, 2, 3, 70, 5));
            Assert.That(e.DeleteRoute(1), Is.EqualTo(PlanIssue.RouteInUse));
            Ok(e.SetGroup(1, 1, 0, 3, 70, 5));
            Ok(e.DeleteRoute(1));
            var p = RoundTrip(e).Plan;
            Assert.That(p.Routes.Select(r => r.Id), Is.EqualTo(new[] { "ridge", "bridge" }));
            Assert.That(p.Waves.SelectMany(w => w.Groups).Select(g => g.Route), Is.EqualTo(new[] { 0, 1, 1, 1, 0, 0 }));
            Assert.That(e.Current.Sketch.Roads.Count, Is.EqualTo(8));
            e.Undo();
            Assert.That(e.Current.Plan.Routes.Count, Is.EqualTo(3));
        }

        [Test]
        public void ReferencedRoadsAreProtectedSplitAndRebasedInOneUndoItem()
        {
            var e = Open();
            Ok(e.AddRoute("South", new[] { 4, 5, 6, 3 }));
            e.MarkSaved();
            Assert.That(e.DeleteRoad(5), Is.EqualTo(RouteIssue.RoadInUse));
            Assert.That(e.DeletePoint(4), Is.EqualTo(RouteIssue.RoadInUse));
            Assert.That(e.SetPointKind(5, PointKind.Waypoint), Is.EqualTo(RouteIssue.RoadInUse));
            Assert.That(e.SetPointKind(0, PointKind.Waypoint), Is.EqualTo(RouteIssue.RoadInUse));
            Assert.That(e.Dirty, Is.False);
            Assert.That(e.DeleteRoad(0), Is.EqualTo(RouteIssue.None));
            Assert.That(RoundTrip(e).IsPlayable, Is.False);
            Assert.That(e.Current.Plan.Routes[0].Roads, Is.EqualTo(new[] { 3, 4, 5, 2 }));
            e.Undo();
            Assert.That(e.PlacePoint(PointKind.Waypoint, 450, 350, false, out _, split: new[] { 1, 5 }),
                Is.EqualTo(RouteIssue.None));
            Assert.That(RoundTrip(e).Plan.Routes[0].Roads, Is.EqualTo(new[] { 4, 5, 10, 6, 3 }));
            e.Undo();
            Assert.That(e.Dirty, Is.False);
        }

        [Test]
        public void MoreThanEightPossiblePathsCanUseOneHandPickedRoute()
        {
            var e = Open("bellport");
            Ok(e.UseAutomaticPlan());
            Assert.That(e.Current.Plan.Routes.Count, Is.EqualTo(6));
            Assert.That(e.PlacePoint(PointKind.Entrance, 50, 350, false, out int third), Is.EqualTo(RouteIssue.None));
            Assert.That(e.Connect(third, 2), Is.EqualTo(RouteIssue.None));
            Assert.That(e.Current.Sketch.Issue, Is.EqualTo(SketchIssue.TooManyRoutes));
            Assert.That(e.AdoptPlan(), Is.EqualTo(PlanIssue.Unavailable));
            Ok(e.AddRoute("Chosen", new[] { 8, 4, 7 }));
            Assert.That(RoundTrip(e).IsPlayable);
            Assert.That(e.Current.Sketch.Preview.Entrances.Count, Is.EqualTo(3));
            e.Undo();
            Assert.That(e.Current.Sketch.Issue, Is.EqualTo(SketchIssue.TooManyRoutes));
        }

        [Test]
        public void AuthoredNetworkRetainsUnassignedEntrancesNamesAndPhysicalEdits()
        {
            var e = Open("twinwake");
            Ok(e.DeleteGroup(1, 1));
            int[] path = e.Current.Network.Routes[1].Roads.ToArray();
            Ok(e.DeleteRoute(1));
            Assert.That(RoundTrip(e).Network.Entrances.Count, Is.EqualTo(2));
            Ok(e.AddRoute("South", path));
            Ok(e.RenameRoute(0, "North"));
            Ok(e.AddWave(1));
            var n = e.Current.Network;
            var a = n.Points[n.Roads[0].From].Position;
            var b = n.Points[n.Roads[0].To].Position;
            Assert.That(e.InsertBend(0, (a.X + b.X) / 2, (a.Y + b.Y) / 2, false), Is.EqualTo(RouteIssue.None));
            Assert.That(RoundTrip(e).Network.Routes[0].Name, Is.EqualTo("North"));
            Assert.That(e.RemoveBend(n.Points.Count), Is.EqualTo(RouteIssue.None));
            e.GroupSettings("Retitled", 0, 0, 2, 10, 11, 12, 4);
            var restored = RoundTrip(e);
            Assert.That(restored.Network.Routes[1].Name, Is.EqualTo("South"));
            Assert.That(restored.Network.Waves[2].Groups[0].Route, Is.EqualTo(1));
            Assert.That(restored.Network.Entrances, Is.EqualTo(n.Entrances));
        }

        [Test]
        public void TieOrderAndBetweenWaveDelaysReachTheActualSimulation()
        {
            var e = Open();
            Ok(e.DeleteGroup(0, 1));
            Ok(e.SetGroup(0, 0, 0, 1, 1, 3));
            Ok(e.SetGroup(0, 1, 2, 1, 1, 3));
            Ok(e.MoveGroup(0, 1, 0));
            Ok(e.SetWaveDelay(0, 7));
            Ok(e.AddWave(1));
            Ok(e.SetWaveDelay(1, 31));
            Ok(e.SetGroup(1, 0, 1, 1, 10, 5));
            var battle = new Battle(new Stage(RoundTrip(e)));
            battle.Start();
            while (battle.Tick < 10) battle.Step();
            Assert.That(battle.Spawned, Is.Zero);
            battle.Step();
            Assert.That(battle.Runners.Select(r => r.Route.Id), Is.EqualTo(new[] { "path3", "path1" }));
            while (battle.WaveIndex == 0 && battle.Tick < 1000) battle.Step();
            Assert.That(battle.WaveStartTick, Is.EqualTo(battle.Tick + 31));
            for (int i = 0; i < 36; i++) battle.Step();
            Assert.That(battle.Spawned, Is.EqualTo(2));
            battle.Step();
            Assert.That(battle.Runners.Single().Route.Id, Is.EqualTo("path2"));
        }

        [Test]
        public void StructuralEditsHaveBoundsAndNoOpsDoNotDirtyTheDraft()
        {
            var e = Open("bellport");
            Ok(e.MoveWave(0, 0));
            Ok(e.MoveGroup(0, 2, 2));
            Ok(e.SetWaveDelay(0, 0));
            Ok(e.SetGroup(0, 1, 1, 2, 96, 48));
            Assert.That(e.SetWaveDelay(-1, 2), Is.EqualTo(PlanIssue.Outside));
            Assert.That(e.SetWaveDelay(1, 901), Is.EqualTo(PlanIssue.Outside));
            Assert.That(e.SetGroup(0, 0, 3, 5, 1, 0), Is.EqualTo(PlanIssue.Outside));
            Assert.That(e.SetGroup(0, 0, 0, 26, 1, 0), Is.EqualTo(PlanIssue.Outside));
            Assert.That(e.SetGroup(0, 0, 0, 1, 0, 0), Is.EqualTo(PlanIssue.Outside));
            Assert.That(e.SetGroup(0, 0, 0, 1, 10, -1), Is.EqualTo(PlanIssue.Outside));
            Assert.That(e.MoveGroup(0, 3, 0), Is.EqualTo(PlanIssue.Outside));
            Assert.That(e.MoveWave(0, 2), Is.EqualTo(PlanIssue.Outside));
            Assert.That(e.CanUndo || e.Dirty, Is.False);

            Ok(e.MoveWave(1, 0));
            Assert.That(RoundTrip(e).Plan.Waves[0].Delay, Is.EqualTo(45));
            Ok(e.DeleteWave(1));
            Assert.That(e.DeleteWave(0), Is.EqualTo(PlanIssue.LastWave));
            Ok(e.AddGroup(0, 2));
            Assert.That(e.AddGroup(0, 1), Is.EqualTo(PlanIssue.GroupLimit));
            for (int i = 0; i < 3; i++) Ok(e.DeleteGroup(0, 0));
            Assert.That(e.DeleteGroup(0, 0), Is.EqualTo(PlanIssue.LastGroup));
            for (int i = 1; i < 8; i++) Ok(e.AddWave(0));
            Assert.That(e.AddWave(0), Is.EqualTo(PlanIssue.WaveLimit));
            Ok(e.SetWaveDelay(7, 900));
            Ok(e.SetGroup(7, 0, 0, 25, 300, 900));
            for (int i = 3; i < 8; i++) Ok(e.AddRoute("Path " + i, new[] { 1, 4, 7 }));
            Assert.That(e.AddRoute("Extra", new[] { 1, 4, 7 }), Is.EqualTo(PlanIssue.RouteLimit));
            Assert.That(RoundTrip(e).Plan.Waves[7].Groups.Single().LastSpawn, Is.EqualTo(8100));
        }

        [TestCase("routes[1].name", "  ")]
        [TestCase("routes[0].name", "南堤 · Pier")]
        [TestCase("routes[1].id", "ridge")]
        [TestCase("routes[0].roads[1]", "high")]
        [TestCase("routes[0].roads[0]", "missing")]
        [TestCase("waves[1].groups[0].route", "invalid")]
        [TestCase("waves[1].groups[1].delay", "2")]
        [TestCase("entrances[0]", "gate")]
        [TestCase("entrances[1]", "north")]
        public void RejectsMalformedPlans(string path, string value)
        {
            var obj = JObject.Parse(Open("bellport").Current.ToJson());
            obj.SelectToken(path).Replace(value);
            Assert.Throws<InvalidDataException>(() => StageDraft.Parse(obj.ToString()));
        }

        [Test]
        public void SuggestedGroundPositionCannotEndUpOnAnUnselectedBranch()
        {
            var e = Open("tidegate");
            e.UseAutomaticSites();
            var original = e.Current.Plan.Routes.Single();
            Assert.That(e.PlacePoint(PointKind.Waypoint, 450, 450, false, out int turn, original.Nodes[0]),
                Is.EqualTo(RouteIssue.None));
            Assert.That(e.Connect(turn, e.Current.Sketch.Core), Is.EqualTo(RouteIssue.None));
            Ok(e.AddRoute("Direct", original.Roads));
            var map = RoundTrip(e).Sketch.Preview;
            Assert.That(map.Sites.Single(s => s.Kind == SiteKind.Ground).Road, Is.EqualTo(original.Roads.Single()));
            Assert.That(map.StopsOn(0).Count, Is.EqualTo(1));
        }

        [Test]
        public void AuthoredPlansAcceptSpareRoadsButNotDisconnectedRoadsOrUnreachableEntrances()
        {
            var editor = Open("twinwake");
            Ok(editor.DeleteGroup(1, 1));
            Ok(editor.DeleteRoute(1));
            var json = JObject.Parse(RoundTrip(editor).ToJson());
            json["roads"][3]["from"] = json["core"].DeepClone();
            Assert.Throws<InvalidDataException>(() => StageDraft.Parse(json.ToString()));
            json = JObject.Parse(editor.Current.ToJson());
            json["entrances"][1] = json["roads"][4]["from"].DeepClone();
            Assert.Throws<InvalidDataException>(() => StageDraft.Parse(json.ToString()));
        }

        [Test]
        public void VersionedFieldsAreStrictOnAuthoredMapsAndSketches()
        {
            foreach (string file in new[] { "twinwake", "prism-bay" })
            {
                var e = Open(file);
                Ok(e.RenameRoute(0, "Manual"));
                var obj = JObject.Parse(e.Current.ToJson());
                string json = obj.ToString();
                foreach (string path in new[] { "routes", "waves", "routes[0].name", "entrances" })
                {
                    obj = JObject.Parse(json);
                    obj.SelectToken(path).Parent.Remove();
                    Assert.Throws<InvalidDataException>(() => StageDraft.Parse(obj.ToString()));
                }
                obj = JObject.Parse(json);
                obj["formatVersion"] = 3;
                Assert.Throws<InvalidDataException>(() => StageDraft.Parse(obj.ToString()));
            }
        }
    }
}
