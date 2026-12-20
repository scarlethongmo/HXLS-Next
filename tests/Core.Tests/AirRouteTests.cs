using System;
using System.IO;
using System.Linq;
using Hxls.Content;
using Hxls.Simulation;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed class AirRouteTests
    {
        private static string Json(string id = "skyreach") =>
            File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, id + ".json"));
        private static DraftEditor Open(string id = "skyreach") => new DraftEditor(StageDraft.Parse(Json(id)));
        private static void Ok(PlanIssue issue) => Assert.That(issue, Is.EqualTo(PlanIssue.None));
        private static void Ok(RouteIssue issue) => Assert.That(issue, Is.EqualTo(RouteIssue.None));
        private static MapPosition P(int x, int y) => new MapPosition(x, y);
        private static DraftEditor AirOnly()
        {
            var e = new DraftEditor(StageDraft.BlankRoads("test:sky", "Sky", 15, 8));
            Ok(e.PlacePoint(PointKind.Entrance, 100, 650, false, out int entry));
            Ok(e.PlacePoint(PointKind.Core, 1400, 650, false, out _));
            Ok(e.AddAirRoute("Arc", entry, new[] { P(750, 50) }));
            return e;
        }

        [Test]
        public void FlightMeasuresTheCurveAndUsesRealProgressAcrossIt()
        {
            var s = Stage.Parse(Json());
            var net = s.Network;
            var r = net.Routes[1];
            Assert.That(r.IsAir && !net.Routes[0].IsAir);
            Assert.That(r.Roads, Is.Empty);
            Assert.That((r.Length, r.TravelTime(s.TravelTicks)), Is.EqualTo((1466, 264)));
            Assert.That(r.PositionAt(-20), Is.EqualTo(P(100, 650)));
            Assert.That(r.PositionAt(r.Length + 20), Is.EqualTo(P(1400, 650)));
            Assert.That(r.PositionAt(733), Is.EqualTo(net.SitePosition(0)));
            Assert.That(r.PositionAt(733, 25), Is.EqualTo(P(750, 375)));
            Assert.That(net.StopsOn(1), Is.Empty);
            Assert.That(net.StopsOn(0).Single().Distance, Is.EqualTo(950));
            for (int d = 0; d + 50 <= r.Length; d += 10)
            {
                double step = Math.Sqrt(r.PositionAt(d).DistanceSquared(r.PositionAt(d + 50)));
                Assert.That(step, Is.InRange(48.5, 51.5));
            }
        }

        [Test]
        public void DirectFlightIsStraightAndDoesNotRequireGroundRoads()
        {
            var e = AirOnly();
            Ok(e.ReplaceAirRoute(0, "Direct", 0, Array.Empty<MapPosition>()));
            var s = Stage.Parse(e.Current.ToJson());
            Assert.That(s.Network.Roads, Is.Empty);
            Assert.That(s.Network.Sites.All(t => t.Kind == SiteKind.Platform));
            var r = s.Network.Routes.Single();
            Assert.That(r.IsAir && r.Air.Controls.Count == 0);
            Assert.That(r.Length, Is.EqualTo(1300));
            Assert.That(r.PositionAt(377), Is.EqualTo(P(477, 650)));
            Assert.That(r.TravelTime(s.TravelTicks), Is.EqualTo(208));
            var battle = new Battle(s);
            battle.Start();
            for (int i = 0; i < 280; i++) battle.Step();
            Assert.That((battle.State, battle.Spawned, battle.Blocks, battle.Health), Is.EqualTo((Phase.Victory, 2, 0, 1)));
        }

        [Test]
        public void SuggestedPlatformsFollowTheFlightAndCoverDifferentPartsOfTheArc()
        {
            var e = AirOnly();
            var s = Stage.Parse(e.Current.ToJson());
            var n = s.Network;
            Assert.That(n.Sites.Count, Is.EqualTo(2));
            var battle = new Battle(s);
            var route = n.Routes.Single();
            for (int i = 0; i < 2; i++)
            {
                var point = route.PositionAt(route.Length * (i + 1) / 3);
                Assert.That(n.SitePosition(i).DistanceSquared(point), Is.InRange(30 * 30, 180 * 180));
                Assert.That(battle.Deploy(i, Roster.Beacon));
            }
            Assert.That(n.SitePosition(0).DistanceSquared(n.SitePosition(1)), Is.GreaterThan(300 * 300));
            battle.Start();
            while (battle.State == Phase.Running && battle.Tick < 500) battle.Step();
            Assert.That((battle.State, battle.Defeated, battle.Blocks), Is.EqualTo((Phase.Victory, 2, 0)));
        }

        [Test]
        public void MultipleAndCoincidentHandlesAreBoundedAndImmutable()
        {
            var e = AirOnly();
            var handles = new[] { P(50, 50), P(50, 50), P(50, 50), P(1450, 750),
                P(50, 750), P(1450, 50), P(50, 50), P(1450, 750) };
            Ok(e.ReplaceAirRoute(0, "Chain", 0, handles));
            handles[0] = P(500, 300);
            var original = e.Current.Plan.Routes.Single();
            var saved = Stage.Parse(e.Current.ToJson()).Network.Routes.Single();
            Assert.That(original.Air.Controls[0], Is.EqualTo(P(50, 50)));
            Assert.That(saved.Length, Is.GreaterThan(5000));
            Assert.That(saved.Length, Is.EqualTo(original.Length));
            for (int i = 0; i <= saved.Length; i += 5)
            {
                var p = saved.PositionAt(i);
                Assert.That(p, Is.EqualTo(original.PositionAt(i)));
                Assert.That(p.X, Is.InRange(50, 1450));
                Assert.That(p.Y, Is.InRange(50, 750));
            }
        }

        [Test]
        public void FlightDoesNotResolveAnUnfinishedRoadOrAddAGroundSite()
        {
            var e = AirOnly();
            Assert.That(e.Current.IsPlayable, Is.True);
            Assert.That(e.Current.Sketch.Preview.Sites.Any(s => s.Kind == SiteKind.Ground), Is.False);
            Ok(e.PlacePoint(PointKind.Waypoint, 250, 400, false, out int orphan, 0));
            Assert.That(e.Current.IsPlayable, Is.False);
            Assert.That(e.Current.Sketch.Issue, Is.EqualTo(SketchIssue.DeadEnd));
            Assert.That(e.Current.Sketch.ProblemPoint, Is.EqualTo(orphan));
            Assert.That(StageDraft.Parse(e.Current.ToJson()).Plan.Routes.Single().IsAir);
            Ok(e.DeletePoint(orphan));
            Assert.That(e.Current.IsPlayable);
            Ok(e.StartManualSites(false));
            Assert.That(e.Current.Sketch.Issue, Is.EqualTo(SketchIssue.NoSite));
            Ok(e.PlacePlatform(750, 350, false));
            Assert.That(e.Current.IsPlayable);
            Assert.That(e.PlaceGround(0), Is.Not.EqualTo(RouteIssue.None));
        }

        [Test]
        public void SeparateAirEntryRetainsSuggestedGroundTrafficAfterReopening()
        {
            var e = Open("tidegate");
            var auto = e.Current.Plan;
            Ok(e.PlacePoint(PointKind.Entrance, 50, 50, false, out int takeoff));
            Assert.That(e.Current.IsPlayable, Is.False);
            Assert.That(e.Current.Sketch.ProblemPoint, Is.EqualTo(takeoff));
            var pending = StageDraft.Parse(e.Current.ToJson());
            Assert.That(pending.Sketch.AutomaticPlan && !pending.IsPlayable);
            e = new DraftEditor(pending);
            Ok(e.AddAirRoute("Glide", takeoff, Array.Empty<MapPosition>()));
            var plan = e.Current.Plan;
            Assert.That(e.Current.IsPlayable, Is.True);
            Assert.That(plan.Routes.Select(r => r.IsAir), Is.EqualTo(new[] { false, true }));
            Assert.That(plan.Routes[0].Roads, Is.EqualTo(auto.Routes.Single().Roads));
            Assert.That(plan.Waves.Single().Departures, Is.EqualTo(auto.Waves.Single().Departures));
            Ok(e.AddGroup(0, 1));
            var stage = Stage.Parse(e.Current.ToJson());
            Assert.That(stage.Network.Routes[1].Nodes[0], Is.EqualTo(takeoff));
            Assert.That(stage.Network.Waves.Single().Groups.Select(g => g.Route), Is.EqualTo(new[] { 0, 1 }));
        }

        [Test]
        public void EditingFlightKeepsWaveReferencesAndGroundTopology()
        {
            var e = Open("tidegate");
            var auto = e.Current;
            Ok(e.AddAirRoute("A", 0, Array.Empty<MapPosition>()));
            Assert.That(e.Current.Plan.Routes.Count, Is.EqualTo(2));
            Assert.That(e.Current.Sketch.Roads, Is.EqualTo(auto.Sketch.Roads));
            Assert.That(e.Current.Plan.Waves.Single().Departures, Is.EqualTo(auto.Plan.Waves.Single().Departures));
            var id = e.Current.Plan.Routes[1].Id;
            Ok(e.AddGroup(0, 1));
            Ok(e.ApplyPreset(0, 1, SpawnPattern.Scatter));
            Ok(e.SetScatterSeed(0, 1, 567));
            Ok(e.RenameRoute(1, "Gull"));
            Ok(e.ReplaceAirRoute(1, "Gull", 0, new[] { P(330, 50), P(650, 400) }));
            var curved = e.Current;
            Assert.That(e.DeleteRoute(1), Is.EqualTo(PlanIssue.RouteInUse));
            Assert.That(e.Current, Is.SameAs(curved));
            e.Undo();
            Assert.That(e.Current.Plan.Routes[1].Air.Controls, Is.Empty);
            e.Redo();
            Assert.That(e.Current, Is.SameAs(curved));
            var reread = StageDraft.Parse(curved.ToJson());
            Assert.That(reread.Plan.Routes[1].Id, Is.EqualTo(id));
            Assert.That(reread.Plan.Routes[1].Name, Is.EqualTo("Gull"));
            Assert.That(reread.Plan.Waves[0].Groups[1].Seed, Is.EqualTo(567));
            Assert.That(reread.Plan.Routes[1].Air.Controls, Is.EqualTo(curved.Plan.Routes[1].Air.Controls));
            Ok(e.SetGroup(0, 1, 0, 8, 30, 0));
            Ok(e.DeleteRoute(1));
            Assert.That((int)JObject.Parse(e.Current.ToJson())["formatVersion"], Is.EqualTo(5));
            Ok(e.DeleteGroup(0, 1));
            Assert.That((int)JObject.Parse(e.Current.ToJson())["formatVersion"], Is.EqualTo(4));
            Ok(e.UseAutomaticPlan());
            Assert.That(e.Current.ToJson(), Is.EqualTo(auto.ToJson()));
        }

        [Test]
        public void AirEndpointFollowsIdThroughPointReindexAndMovement()
        {
            var e = new DraftEditor(StageDraft.BlankRoads("test:sky", "Sky", 15, 8));
            Ok(e.PlacePoint(PointKind.Waypoint, 350, 350, false, out int spare));
            Ok(e.PlacePoint(PointKind.Entrance, 100, 650, false, out int entry));
            Ok(e.PlacePoint(PointKind.Core, 1400, 650, false, out _));
            Ok(e.AddAirRoute("Arc", entry, new[] { P(750, 50) }));
            Ok(e.DeletePoint(spare));
            Assert.That(e.Current.Plan.Routes.Single().Nodes, Is.EqualTo(new[] { 0, 1 }));
            var before = e.Current;
            Assert.That(e.DeletePoint(0), Is.EqualTo(RouteIssue.RoadInUse));
            Assert.That(e.DeletePoint(1), Is.EqualTo(RouteIssue.RoadInUse));
            Assert.That(e.SetPointKind(0, PointKind.Waypoint), Is.EqualTo(RouteIssue.RoadInUse));
            Assert.That(e.Current, Is.SameAs(before));
            e.BeginMove(0);
            Ok(e.MoveTo(225, 675, false));
            e.EndStroke();
            e.BeginMove(1);
            Ok(e.MoveTo(1350, 525, false));
            e.EndStroke();
            var flight = Stage.Parse(e.Current.ToJson()).Network.Routes.Single().Air;
            Assert.That((flight.Start, flight.End, flight.Controls[0]), Is.EqualTo((P(225, 675), P(1350, 525), P(750, 50))));
            e.Undo();
            e.Undo();
            Assert.That(e.Current, Is.SameAs(before));
        }

        [Test]
        public void MovingOrSplittingFixedRoadsLeavesTheAirRouteIndependent()
        {
            var e = Open("twinwake");
            Ok(e.AddAirRoute("Arc", e.Current.Network.Entrances[0], new[] { P(350, 60), P(700, 820) }));
            Ok(e.AddGroup(0, 2));
            var before = e.Current.Plan.Routes.Last().Air;
            var net = e.Current.Network;
            var road = net.Roads[0];
            var a = net.Points[road.From].Position;
            var b = net.Points[road.To].Position;
            Ok(e.InsertBend(0, (a.X + b.X) / 2, (a.Y + b.Y) / 2, false));
            var split = Stage.Parse(e.Current.ToJson()).Network;
            Assert.That(split.Routes.Last().Air.Length, Is.EqualTo(before.Length));
            Assert.That(split.Routes.Last().Roads, Is.Empty);
            Ok(e.RemoveBend(net.Points.Count));
            Assert.That(e.Current.Plan.Routes.Last().Air.Controls, Is.EqualTo(before.Controls));
            Assert.That(e.Current.Network.StopsOn(2), Is.Empty);
        }

        [Test]
        public void InvalidFlightEditsKeepTheLastSnapshot()
        {
            var e = AirOnly();
            var before = e.Current;
            Assert.That(e.AddAirRoute("B", 1, Array.Empty<MapPosition>()), Is.EqualTo(PlanIssue.InvalidPath));
            Assert.That(e.AddAirRoute("B", 0, new[] { P(20, 1) }), Is.EqualTo(PlanIssue.InvalidPath));
            Assert.That(e.AddAirRoute("B", 0, null), Is.EqualTo(PlanIssue.InvalidPath));
            Assert.That(e.AddAirRoute("Arc", 0, Array.Empty<MapPosition>()), Is.EqualTo(PlanIssue.DuplicateName));
            Assert.That(e.ReplaceAirRoute(0, "C", 0, Enumerable.Repeat(P(150, 200), 9).ToArray()), Is.EqualTo(PlanIssue.InvalidPath));
            Ok(e.ReplaceAirRoute(0, "Arc", 0, new[] { P(750, 50) }));
            Assert.That(e.Current, Is.SameAs(before));
        }

        [TestCase("entry")]
        [TestCase("missing")]
        [TestCase("extra")]
        [TestCase("height")]
        [TestCase("control")]
        [TestCase("both")]
        [TestCase("count")]
        [TestCase("old")]
        [TestCase("wrong-type")]
        [TestCase("lost-core")]
        public void RejectsMalformedOrAmbiguousAirRoutes(string fault)
        {
            var d = JObject.Parse(Json());
            var route = (JObject)d["routes"][1];
            var air = (JObject)route["air"];
            var controls = (JArray)air["controls"];
            switch (fault)
            {
                case "entry": air["entry"] = "base"; break;
                case "missing": air.Remove("controls"); break;
                case "extra": air["speed"] = 2; break;
                case "height": controls[0]["y"] = 751; break;
                case "control": controls[0]["x"] = 123.5; break;
                case "both": route["roads"] = d["routes"][0]["roads"].DeepClone(); break;
                case "count": while (controls.Count < 9) controls.Add(controls[0].DeepClone()); break;
                case "old": d["formatVersion"] = 5; break;
                case "wrong-type": route["air"] = true; break;
                case "lost-core": d["core"] = null; break;
            }
            Assert.That(StageDraft.TryParse(d.ToString(), out _), Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void OnlyTheWalkerIsHeldOrDuelledAtTheSharedCrossing(bool guard)
        {
            var e = Open();
            Ok(e.DeleteWave(1));
            Ok(e.SetGroup(0, 0, 0, 1, 1, 0));
            Ok(e.SetGroup(0, 1, 1, 1, 1, 39));
            var b = new Battle(new Stage(e.Current));
            Assert.That(b.Deploy(0, guard ? Roster.Guard : Roster.Snare));
            b.Shot += (slot, unit) => Assert.That(unit.Airborne, Is.False);
            b.Start();
            for (int i = 0; i < 171; i++) b.Step();
            var walker = b.Runners[0];
            var flyer = b.Runners[1];
            Assert.That(walker.HeldAt, Is.Zero);
            Assert.That(flyer.Airborne);
            Assert.That(flyer.Route.PositionAt(flyer.RoadProgress / b.Map.TravelTicks),
                Is.EqualTo(b.Map.Network.SitePosition(0)));
            for (int i = 0; i < 132; i++) b.Step();
            Assert.That(b.Runners.Contains(flyer), Is.False);
            Assert.That((flyer.HeldAt, flyer.Life, b.Blocks, b.Health), Is.EqualTo((-1, 4, 1, 4)));
            Assert.That(b.Defeated, Is.EqualTo(guard ? 1 : 0));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RangedShotsCheckTheCurvedProjectionInsteadOfTheChord(bool direct)
        {
            var e = AirOnly();
            if (direct) Ok(e.ReplaceAirRoute(0, "Direct", 0, Array.Empty<MapPosition>()));
            Ok(e.StartManualSites(false));
            Ok(e.PlacePlatform(750, 350, false));
            Ok(e.SetGroup(0, 0, 0, 1, 30, 0));
            var b = new Battle(new Stage(e.Current), Defender.Tower(Roster.Beacon.Id, 35, 2));
            Assert.That(b.Deploy(0, Roster.Beacon));
            int hits = 0;
            b.Shot += (slot, unit) =>
            {
                var at = unit.Route.PositionAt(unit.RoadProgress / b.Map.TravelTicks, unit.Lateral);
                Assert.That(at.DistanceSquared(b.Map.Network.SitePosition(slot)), Is.LessThanOrEqualTo(35 * 35));
                Assert.That(b.UnitAt(slot).IsRanged && unit.Airborne);
                hits++;
            };
            b.Start();
            for (int i = 0; i < 300 && b.State == Phase.Running; i++) b.Step();
            Assert.That(hits, Is.EqualTo(direct ? 0 : 4));
            Assert.That(b.Health, Is.EqualTo(direct ? 2 : 3));
        }

        [Test]
        public void AirOverAnEmptyGroundGateNeverTakesItsCapacity()
        {
            var e = Open("tidegate");
            Ok(e.AddAirRoute("Over", 0, Array.Empty<MapPosition>()));
            Ok(e.SetGroup(0, 0, 1, 1, 30, 0));
            Ok(e.AddGroup(0, 0));
            Ok(e.SetGroup(0, 1, 0, 1, 30, 0));
            var b = new Battle(new Stage(e.Current));
            Assert.That(b.Deploy(0, Roster.Guard));
            b.Start();
            for (int i = 0; i < 64; i++) b.Step();
            Assert.That(b.Runners.Select(r => r.HeldAt), Is.EqualTo(new[] { -1, 0 }));
            Assert.That(b.Blocks, Is.EqualTo(1));
            Assert.That(Roster.Guard.CanHit(true) || Roster.Snare.CanHit(true), Is.False);
            Assert.That(Roster.Watch.CanHit(true) && Roster.Beacon.CanHit(true));
        }

        [TestCase(false, 984)]
        [TestCase(true, 977)]
        public void HistoricalSkyreachReplaysMixedFlightsPairsAndAlternatingGroups(bool guard, int finish)
        {
            var b = HistoricalBattle.Create(Stage.Parse(Json()));
            b.Deploy(0, guard ? Roster.Guard : Roster.Snare);
            b.Deploy(1, Roster.Beacon);
            b.Deploy(2, Roster.Beacon);
            int airHits = 0;
            b.Shot += (slot, unit) =>
            {
                if (!unit.Airborne) return;
                airHits++;
                Assert.That(b.UnitAt(slot).IsRanged);
            };
            b.Start();
            for (int t = 0; t < 1800 && b.State == Phase.Running; t++)
            {
                b.Step();
                Assert.That(b.Runners.All(r => !r.Airborne || r.HeldAt < 0));
            }
            Assert.That((b.State, b.Tick, b.Defeated, b.Health, b.Blocks, airHits),
                Is.EqualTo((Phase.Victory, finish, 16, 5, 6, 28)));
        }
    }
}
