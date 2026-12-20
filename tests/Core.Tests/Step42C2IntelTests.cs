using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Hxls.Content;
using Hxls.Simulation;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed partial class Step42C2Tests
    {
        private static string Json(string name) =>
            File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, name + ".json"));

        private static Stage Load(string name) => Stage.Parse(Json(name));

        private static void Lineup(Battle b)
        {
            Assert.That(b.Actions.Deploy(0, Roster.Snare).Accepted);
            Assert.That(b.Actions.Deploy(1, Roster.Beacon).Accepted);
            Assert.That(b.Actions.Deploy(2, Roster.Beacon).Accepted);
            Assert.That(b.Actions.ConfirmStart().Accepted);
        }

        private static void NextWave(Battle b)
        {
            for (int i = 0; i < 1000 && b.WaveIndex == 0 && b.State == Phase.Running; i++) b.Step();
            Assert.That((b.WaveIndex, b.State), Is.EqualTo((1, Phase.Running)));
        }

        private static void Reject(PlayerActionResult result, PlayerActions source, PlayerActionKind kind,
            PlayerActionIssue issue, int wave)
        {
            Assert.That(result.Source, Is.SameAs(source));
            Assert.That((result.Kind, result.Issue, result.WaveIndex), Is.EqualTo((kind, issue, wave)));
            Assert.That(result.Accepted, Is.False);
            Assert.That(result.InstanceId, Is.Null);
            Assert.That(result.Change, Is.Null);
            if (issue != PlayerActionIssue.TradeRejected) Assert.That(result.Quote, Is.Null);
            if (issue != PlayerActionIssue.NoGroups) Assert.That(result.Intel, Is.Null);
        }

        [Test]
        public void BellportFiltersAuthoredGroupsAndSwitchesBeforeTheDelayExpires()
        {
            var b = new Battle(Load("bellport"));
            var a = b.Actions;
            var north = a.QueryIntel("north");
            Assert.That((north.WaveIndex, north.WaveCount, north.Count, north.WaveTotal), Is.EqualTo((0, 2, 3, 5)));
            Assert.That(north.Groups.Select(g => (g.GroupIndex, g.EntranceIndex, g.Route.Id, g.Group.Count)),
                Is.EqualTo(new[] { (0, 0, "ridge", 2), (2, 0, "bridge", 1) }));
            var south = a.QueryIntel("south");
            var pier = south.Groups.Single();
            Assert.That((pier.GroupIndex, pier.EntranceIndex, pier.Route.Id, south.Count), Is.EqualTo((1, 1, "pier", 2)));
            Assert.That(a.QueryIntel().Groups.Select(g => g.Route.Id), Is.EqualTo(new[] { "ridge", "pier", "bridge" }));
            Lineup(b);
            for (int i = 0; i < 379; i++) b.Step();
            Assert.That(b.WaveIndex, Is.Zero);
            Assert.That(b.Defeated, Is.Positive);
            Assert.That(a.QueryIntel().Count, Is.EqualTo(5));
            b.Step();
            Assert.That((b.Tick, b.WaveIndex, b.WaveStartTick, b.Spawned), Is.EqualTo((380, 1, 425, 5)));
            Assert.That(a.QueryIntel().Groups.Select(g => g.Route.Id), Is.EqualTo(new[] { "bridge", "pier", "ridge" }));
            Assert.That(a.QueryIntel("south").Count, Is.EqualTo(2));
            var current = a.QueryIntel(north.EntranceId);
            Assert.That((current.WaveIndex, current.Count, current.WaveTotal), Is.EqualTo((1, 4, 6)));
            Assert.That(current.Groups.Select(g => g.GroupIndex), Is.EqualTo(new[] { 0, 2 }));
            Assert.That((north.WaveIndex, north.Count, north.Groups[0].Route.Id), Is.EqualTo((0, 3, "ridge")));
            Reject(a.ViewIntel(0, "north"), a, PlayerActionKind.ViewIntel, PlayerActionIssue.StaleWave, 1);
            Reject(a.ViewIntel(0, "missing"), a, PlayerActionKind.ViewIntel, PlayerActionIssue.StaleWave, 1);

            b.SetPaused(true);
            int balance = b.Balance;
            var view = a.ViewIntel(1, "north");
            Assert.That(view.Accepted);
            Assert.That(view.Intel.Groups, Is.EqualTo(current.Groups));
            Reject(a.ConfirmStart(), a, PlayerActionKind.ConfirmStart, PlayerActionIssue.WrongPhase, 1);
            b.Step();
            Assert.That((b.IsPaused, b.Tick, b.Balance, a.OpeningIntelViewed), Is.EqualTo((true, 380, balance, false)));
            b.SetPaused(false);
            for (int i = 0; i < 45; i++) b.Step();
            Assert.That((b.Tick, b.Spawned), Is.EqualTo((425, 5)));
            b.Step();
            Assert.That((b.Tick, b.Spawned, a.QueryIntel().Count), Is.EqualTo((426, 6, 6)));
        }

        [Test]
        public void BellportQueriesEveryTickPreserveLegacyReplayAndHitOrder()
        {
            var map = Load("bellport");
            var legacy = new Battle(map);
            var active = new Battle(map);
            var expected = new List<(int, long, long, int)>();
            var actual = new List<(int, long, long, int)>();
            legacy.Hit += (from, to, damage) => expected.Add((legacy.Tick, from.InstanceId, to.InstanceId, damage));
            active.Hit += (from, to, damage) => actual.Add((active.Tick, from.InstanceId, to.InstanceId, damage));
            Assert.That(legacy.Deploy(0, Roster.Snare) && legacy.Deploy(1, Roster.Beacon) && legacy.Deploy(2, Roster.Beacon));
            legacy.Start();
            Lineup(active);
            for (int i = 0; i < 805; i++)
            {
                var intel = active.Actions.QueryIntel();
                Assert.That((intel.WaveIndex, intel.Count), Is.EqualTo((legacy.WaveIndex, legacy.WaveIndex == 0 ? 5 : 6)));
                Assert.That(active.Actions.QueryIntel("north").Count + active.Actions.QueryIntel("south").Count,
                    Is.EqualTo(intel.WaveTotal));
                active.Step();
                legacy.Step();
                Assert.That((active.Tick, active.State, active.Spawned, active.Defeated, active.Health, active.Blocks, active.Balance),
                    Is.EqualTo((legacy.Tick, legacy.State, legacy.Spawned, legacy.Defeated, legacy.Health, legacy.Blocks, legacy.Balance)));
            }
            Assert.That(active.State, Is.EqualTo(Phase.Victory));
            Assert.That(active.Actions.OpeningIntelViewed, Is.False);
            Assert.That(actual, Is.Not.Empty);
            Assert.That(actual, Is.EqualTo(expected));
        }

        [Test]
        public void TwinwakeEmptyEntranceCannotUnlockStartAndBecomesPopulatedNextWave()
        {
            var b = new Battle(Load("twinwake"), requireOpeningIntel: true);
            var a = b.Actions;
            Assert.That(a.QueryIntel("north").Count, Is.EqualTo(3));
            foreach (string invalid in new[] { "", "North", "south ", "west", "junction" })
            {
                Assert.That(a.QueryIntel(invalid), Is.Null);
                Reject(a.ViewIntel(0, invalid), a, PlayerActionKind.ViewIntel, PlayerActionIssue.UnknownEntrance, 0);
            }
            var empty = a.QueryIntel("south");
            Assert.That((empty.EntranceId, empty.Count, empty.WaveTotal), Is.EqualTo(("south", 0, 3)));
            var denied = a.ViewIntel(0, "south");
            Reject(denied, a, PlayerActionKind.ViewIntel, PlayerActionIssue.NoGroups, 0);
            Assert.That(denied.Intel.Groups, Is.Empty);
            Assert.That((denied.Intel.Count, denied.Intel.EntranceId), Is.EqualTo((0, "south")));
            Assert.That(a.SelectSite(0).Accepted);
            b.Step();
            b.Start();
            Reject(a.ConfirmStart(), a, PlayerActionKind.ConfirmStart, PlayerActionIssue.IntelRequired, 0);
            Assert.That((b.Tick, b.State, b.Balance, a.OpeningIntelViewed), Is.EqualTo((0, Phase.Planning, 400, false)));
            Assert.That(a.ViewIntel(0, "north").Accepted);
            Lineup(b);
            NextWave(b);
            var refreshed = a.QueryIntel(empty.EntranceId);
            Assert.That((refreshed.WaveIndex, refreshed.Count, refreshed.WaveTotal), Is.EqualTo((1, 4, 8)));
            Assert.That(refreshed.Groups.Single().EntranceIndex, Is.EqualTo(1));
            Assert.That(a.QueryIntel("north").Count, Is.EqualTo(4));
            Assert.That(empty.Groups, Is.Empty);
        }

        [Test]
        public void SkyreachReversesGroundAndAirOrderAtOneEntrance()
        {
            var b = new Battle(Load("skyreach"));
            Lineup(b);
            var first = b.Actions.ViewIntel(0, "inlet");
            Assert.That(first.Accepted);
            Assert.That(first.Intel.Groups.Select(g => (g.Route.Id, g.Route.IsAir, g.Group.Count)),
                Is.EqualTo(new[] { ("seawall", false, 4), ("glide", true, 3) }));
            NextWave(b);
            var second = b.Actions.QueryIntel("inlet");
            Assert.That(second.Count, Is.EqualTo(9));
            Assert.That(second.Groups.Select(g => (g.Route.Id, g.Route.IsAir, g.Group.Count)),
                Is.EqualTo(new[] { ("glide", true, 4), ("seawall", false, 5) }));
            Assert.That(second.Groups[0].Route, Is.SameAs(first.Intel.Groups[1].Route));
            Assert.That(b.Actions.OpeningIntelViewed, Is.False);
        }

        [Test]
        public void AirOnlyGroupsStayDistinctEvenWhenTheSecondDepartsFirst()
        {
            var e = new DraftEditor(StageDraft.BlankRoads("test:flight", "Flight", 15, 8));
            Assert.That(e.PlacePoint(PointKind.Entrance, 100, 650, false, out int entry), Is.EqualTo(RouteIssue.None));
            Assert.That(e.PlacePoint(PointKind.Core, 1400, 650, false, out _), Is.EqualTo(RouteIssue.None));
            Assert.That(e.AddAirRoute("Arc", entry, new[] { new MapPosition(750, 50) }), Is.EqualTo(PlanIssue.None));
            Assert.That(e.AddGroup(0, 0), Is.EqualTo(PlanIssue.None));
            Assert.That(e.SetGroup(0, 0, 0, 2, 40, 90), Is.EqualTo(PlanIssue.None));
            Assert.That(e.SetGroup(0, 1, 0, 1, 40, 0), Is.EqualTo(PlanIssue.None));
            var map = Stage.Parse(e.Current.ToJson());
            var network = map.Network;
            Assert.That(network.Roads, Is.Empty);
            Assert.That(network.Waves[0].Departures[0].Tick, Is.Zero);
            string id = network.Points[network.Entrances.Single()].Id;
            var intel = new Battle(map).Actions.ViewIntel(0, id).Intel;
            Assert.That(intel.Count, Is.EqualTo(3));
            Assert.That(intel.Groups.Select(g => (g.GroupIndex, g.Group.Count, g.Group.At(0).Tick)),
                Is.EqualTo(new[] { (0, 2, 90), (1, 1, 0) }));
            Assert.That(intel.Groups.All(g => g.Route.IsAir && g.EntranceId == id && g.EntranceIndex == 0));
            Assert.That(intel.Groups[0].Group.EnemyId, Is.EqualTo(intel.Groups[1].Group.EnemyId));
            Assert.That(intel.Groups[0].Route, Is.SameAs(intel.Groups[1].Route));
        }
    }
}
