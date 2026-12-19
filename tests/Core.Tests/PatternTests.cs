using System;
using System.IO;
using System.Linq;
using Hxls.Content;
using Hxls.Simulation;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed class PatternTests
    {
        private static string Json(string id) => File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, id + ".json"));
        private static DraftEditor Open(string id = "tidegate") => new DraftEditor(StageDraft.Parse(Json(id)));
        private static void Ok(PlanIssue issue) => Assert.That(issue, Is.EqualTo(PlanIssue.None));
        private static SpawnGroup Group(DraftEditor e) => e.Current.Plan.Waves[0].Groups[0];
        private static Departure[] List(SpawnGroup g) => Enumerable.Range(0, g.Count).Select(g.At).ToArray();

        [TestCase(SpawnPattern.Single, "11111", 5)]
        [TestCase(SpawnPattern.Pairs, "222", 6)]
        [TestCase(SpawnPattern.Alternating, "212", 5)]
        [TestCase(SpawnPattern.Scatter, "11111111", 8)]
        public void PresetsRetainTimingAndRouteAndCompileWholeRanks(SpawnPattern pattern, string layout, int count)
        {
            var e = Open("bellport");
            Ok(e.ApplyPreset(0, 0, SpawnPattern.Scatter));
            Ok(e.SetGroup(0, 0, 2, 8, 41, 90));
            var before = e.Current;
            Ok(e.ApplyPreset(0, 0, pattern));
            var g = Group(e);
            Assert.That((g.Pattern, g.Count, g.Rows, g.Interval, g.Delay, g.Route), Is.EqualTo((pattern, count, layout.Length, 41, 90, 2)));
            var slots = List(g);
            var rows = slots.GroupBy(s => s.Tick).ToArray();
            Assert.That(string.Join("", rows.Select(r => r.Count())), Is.EqualTo(layout));
            Assert.That(g.LastSpawn, Is.EqualTo(slots.Last().Tick));
            Assert.That(slots[0].Tick, Is.EqualTo(g.Delay));
            Assert.That(e.Current.Plan.Waves[0].Count, Is.EqualTo(count + 3));
            Assert.That(slots.All(s => s.Route == 2));
            if (pattern != SpawnPattern.Scatter)
            {
                Assert.That(rows.Select(r => r.Key), Is.EqualTo(Enumerable.Range(0, rows.Length).Select(i => 90 + 41 * i)));
                foreach (var row in rows)
                    Assert.That(row.Select(s => s.Lateral), Is.EqualTo(row.Count() == 1 ? new[] { 0 } : new[] { -25, 25 }));
                e.Undo();
                Assert.That(e.Current, Is.SameAs(before));
            }
            else Assert.That(e.Current, Is.SameAs(before));
        }

        [TestCase(SpawnPattern.Single, 25)]
        [TestCase(SpawnPattern.Pairs, 12)]
        [TestCase(SpawnPattern.Alternating, 16)]
        [TestCase(SpawnPattern.Scatter, 25)]
        public void EveryAllowedSizeUsesWholeRowsAndRoundTrips(SpawnPattern pattern, int max)
        {
            var e = Open();
            Ok(e.ApplyPreset(0, 0, pattern));
            Assert.That(Group(e).MaxRows, Is.EqualTo(max));
            for (int rows = 1; rows <= max; rows++)
            {
                int count = Group(e).CountForRows(rows);
                Ok(e.SetGroup(0, 0, 0, count, 3, 900));
                var current = Group(e);
                var actual = Stage.Parse(e.Current.ToJson()).Network.Waves.Single();
                Assert.That(actual.Count, Is.EqualTo(count));
                Assert.That(actual.Groups[0].Rows, Is.EqualTo(rows));
                Assert.That(actual.Departures, Is.EqualTo(List(current)));
                Assert.That(actual.Departures.Select(d => d.Tick).Distinct().Count(), Is.EqualTo(rows));
                Assert.That(current.LastSpawn, Is.EqualTo(actual.Departures.Last().Tick));
            }
            Assert.Throws<ArgumentOutOfRangeException>(() => Group(e).CountForRows(max + 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => Group(e).At(Group(e).Count));
            Assert.Throws<ArgumentOutOfRangeException>(() => Group(e).At(-1));
        }

        [Test]
        public void ScatterUsesRepeatableOffsetsAndNeverDependsOnCallOrderOrDelay()
        {
            var e = Open();
            Ok(e.ApplyPreset(0, 0, SpawnPattern.Scatter));
            Ok(e.SetGroup(0, 0, 0, 8, 30, 0));
            Ok(e.SetScatterSeed(0, 0, 2));
            var g = Group(e);
            var slots = List(g);
            Assert.That(slots.Select(d => d.Tick), Is.EqualTo(new[] { 0, 35, 51, 100, 118, 153, 188, 211 }));
            Assert.That(slots.Select(d => d.Lateral), Is.EqualTo(new[] { -16, 24, 4, -25, 8, -22, -5, 6 }));
            Assert.That(Enumerable.Range(0, 8).Reverse().Select(g.At).Reverse(), Is.EqualTo(slots));
            var saved = e.Current;
            Ok(e.SetScatterSeed(0, 0, 3));
            Assert.That(List(Group(e)), Is.Not.EqualTo(slots));
            e.Undo();
            Assert.That(e.Current, Is.SameAs(saved));
            Ok(e.SetGroup(0, 0, 0, 10, 30, 120));
            var edited = Stage.Parse(e.Current.ToJson()).Network.Waves.Single();
            Assert.That(edited.Groups[0].Seed, Is.EqualTo(2));
            Assert.That(edited.Departures.Take(8).Select(d => d.Tick - 120), Is.EqualTo(slots.Select(d => d.Tick)));
            Assert.That(edited.Departures.Take(8).Select(d => d.Lateral), Is.EqualTo(slots.Select(d => d.Lateral)));
            Ok(e.ApplyPreset(0, 0, SpawnPattern.Single));
            Assert.That((int)JObject.Parse(e.Current.ToJson())["formatVersion"], Is.EqualTo(4));
            Assert.That(e.Current.ToJson(), Does.Not.Contain("seed").And.Not.Contain("pattern"));
            Ok(e.UseAutomaticPlan());
            Assert.That(e.Current.ToJson(), Is.EqualTo(Open().Current.ToJson()));
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        [TestCase(29)]
        [TestCase(300)]
        public void ScatterIntervalsCannotInvertOrGoBeforeTheStart(int interval)
        {
            var e = Open();
            Ok(e.ApplyPreset(0, 0, SpawnPattern.Scatter));
            Ok(e.SetGroup(0, 0, 0, 25, interval, 900));
            foreach (int seed in new[] { 1, 2, 107, 4824, 9999 })
            {
                Ok(e.SetScatterSeed(0, 0, seed));
                int last = -1;
                var g = Group(e);
                for (int i = 0; i < g.Count; i++)
                {
                    var p = g.At(i);
                    Assert.That(p.Tick, Is.GreaterThan(last));
                    Assert.That(Math.Abs(p.Tick - 900 - interval * i), Is.LessThanOrEqualTo(interval / 3));
                    Assert.That(Math.Abs(p.Lateral), Is.LessThanOrEqualTo(SpawnGroup.Lane));
                    last = p.Tick;
                }
            }
        }

        [Test]
        public void SimultaneousPairsHaveSeparateHealthAndOnlyOneCanOccupyTheGate()
        {
            var e = Open();
            Ok(e.ApplyPreset(0, 0, SpawnPattern.Pairs));
            Ok(e.SetGroup(0, 0, 0, 2, 30, 0));
            var battle = new Battle(new Stage(e.Current));
            Assert.That(battle.Deploy(0, Roster.Snare));
            battle.Start();
            for (int i = 0; i < 64; i++) battle.Step();
            Assert.That(battle.Spawned, Is.EqualTo(2));
            Assert.That(battle.Blocks, Is.EqualTo(1));
            var left = battle.Runners[0];
            var right = battle.Runners[1];
            Assert.That((left.Lateral, right.Lateral), Is.EqualTo((-25, 25)));
            Assert.That((left.HeldAt, right.HeldAt), Is.EqualTo((0, -1)));
            Assert.That(left.Route.PositionAt(400, left.Lateral), Is.EqualTo(new MapPosition(450, 225)));
            Assert.That(right.Route.PositionAt(400, right.Lateral), Is.EqualTo(new MapPosition(450, 275)));
            battle.Step();
            Assert.That(right.RoadProgress, Is.GreaterThan(left.RoadProgress));
        }

        [Test]
        public void TowerRangeCanDistinguishTheTwoSidesOfOneRank()
        {
            var e = Open();
            Ok(e.ApplyPreset(0, 0, SpawnPattern.Pairs));
            Ok(e.SetGroup(0, 0, 0, 2, 30, 0));
            var json = JObject.Parse(e.Current.ToJson());
            json["points"][2]["y"] = 350;
            var battle = new Battle(Stage.Parse(json.ToString()), Defender.Tower(Roster.Beacon.Id, 90, 90));
            Assert.That(battle.Deploy(1, Roster.Beacon));
            battle.Start();
            for (int i = 0; i < 65; i++) battle.Step();
            Assert.That(battle.Runners.Select(r => r.Life), Is.EqualTo(new[] { 4, 3 }));
        }

        [TestCase(0, "pattern", null)]
        [TestCase(0, "pattern", "pulse")]
        [TestCase(0, "pattern", 2)]
        [TestCase(0, "seed", 2)]
        [TestCase(1, "count", 3)]
        [TestCase(2, "count", 4)]
        [TestCase(3, "seed", null)]
        [TestCase(3, "seed", 0)]
        [TestCase(3, "seed", 10000)]
        [TestCase(3, "seed", "2")]
        public void InvalidFormationsAreNeverSilentlyReinterpreted(int group, string field, object value)
        {
            var json = JObject.Parse(Json("breakwater"));
            var g = (JObject)json["waves"][0]["groups"][group];
            if (value == null) g.Remove(field);
            else g[field] = new JValue(value);
            Assert.That(StageDraft.TryParse(json.ToString(), out _), Is.False);
        }

        [Test]
        public void LegacyDraftsAndBadEditsCannotDropPartOfARow()
        {
            var json = JObject.Parse(Json("breakwater"));
            json["formatVersion"] = 4;
            Assert.That(StageDraft.TryParse(json.ToString(), out _), Is.False);
            var e = Open("breakwater");
            var before = e.Current;
            Assert.That(e.SetGroup(0, 1, 0, 5, 23, 100), Is.EqualTo(PlanIssue.Outside));
            Assert.That(e.SetGroup(0, 2, 0, 1, 23, 100), Is.EqualTo(PlanIssue.Outside));
            Assert.That(e.ApplyPreset(0, 0, (SpawnPattern)42), Is.EqualTo(PlanIssue.Outside));
            Assert.That(e.SetScatterSeed(0, 1, 1), Is.EqualTo(PlanIssue.Unavailable));
            Assert.That(e.SetScatterSeed(0, 3, 0), Is.EqualTo(PlanIssue.Outside));
            Ok(e.ApplyPreset(0, 1, SpawnPattern.Pairs));
            Ok(e.SetScatterSeed(0, 3, 2));
            Assert.That(e.Current, Is.SameAs(before));
            Assert.That(e.CanUndo, Is.False);
        }

        [Test]
        public void TiedDeparturesUseGroupOrderThenLeftToRight()
        {
            var e = Open("bellport");
            Ok(e.ApplyPreset(0, 1, SpawnPattern.Pairs));
            Ok(e.SetGroup(0, 1, 1, 2, 30, 0));
            Ok(e.SetGroup(0, 2, 2, 1, 30, 0));
            void Check(string[] routes, int[] lateral)
            {
                var battle = new Battle(Stage.Parse(e.Current.ToJson()));
                battle.Start();
                battle.Step();
                Assert.That(battle.Runners.Select(r => r.Route.Id), Is.EqualTo(routes));
                Assert.That(battle.Runners.Select(r => r.Lateral), Is.EqualTo(lateral));
            }
            Check(new[] { "ridge", "pier", "pier", "bridge" }, new[] { 0, -25, 25, 0 });
            Ok(e.MoveGroup(0, 1, 0));
            Check(new[] { "pier", "pier", "ridge", "bridge" }, new[] { -25, 25, 0, 0 });
        }

        [Test]
        public void ReassignAndDeleteRoutePreserveSeedOnFixedRoads()
        {
            var e = Open("twinwake");
            Ok(e.ApplyPreset(1, 1, SpawnPattern.Scatter));
            Ok(e.SetScatterSeed(1, 1, 9999));
            e.GroupSettings("Wake", 1, 1, 11, 42, 123, 16, 5);
            Ok(e.SetGroup(0, 0, 1, 2, 25, 0));
            Ok(e.SetGroup(1, 0, 1, 3, 50, 0));
            Ok(e.DeleteRoute(0));
            var d = StageDraft.Parse(e.Current.ToJson());
            var g = d.Network.Waves[1].Groups[1];
            Assert.That((g.Pattern, g.Seed, g.Count, g.Interval, g.Delay, g.Route),
                Is.EqualTo((SpawnPattern.Scatter, 9999, 11, 42, 123, 0)));
            Assert.That(d.Network.Routes[g.Route].Id, Is.EqualTo("south"));
        }

        [Test]
        public void PairsRotateWithTheRoadAndKeepTheAuthoredDistance()
        {
            var road = Stage.Parse(Json("breakwater")).Network.Routes[0];
            Assert.That(road.PositionAt(0, 25), Is.EqualTo(new MapPosition(100, 225)));
            Assert.That(road.PositionAt(road.Length, 25), Is.EqualTo(new MapPosition(100, 475)));
            for (int i = 0; i <= road.Length; i++)
            {
                var a = road.PositionAt(i, -25);
                var b = road.PositionAt(i, 25);
                var c = road.PositionAt(i, 0);
                Assert.That((a.X + b.X, a.Y + b.Y), Is.EqualTo((2 * c.X, 2 * c.Y)));
                Assert.That((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y), Is.InRange(46 * 46, 52 * 52));
            }
        }

        [TestCase(0, 25, 2261)]
        [TestCase(1, 24, 2248)]
        [TestCase(2, 24, 2252)]
        [TestCase(3, 25, 2261)]
        public void FourSimultaneousGroupsWithOneTickGapsAccountForEveryArrival(int index, int size, int finish)
        {
            var json = JObject.Parse(Json("breakwater"));
            json["health"] = 100;
            var wave = json["waves"][0];
            wave["delay"] = 900;
            var group = wave["groups"][index];
            group["interval"] = 1;
            group["delay"] = 900;
            group["count"] = size;
            wave["groups"] = new JArray(Enumerable.Range(0, 4).Select(_ => group.DeepClone()));
            var battle = new Battle(Stage.Parse(json.ToString()));
            battle.Start();
            for (int i = 0; i < finish; i++) battle.Step();
            Assert.That((battle.Tick, battle.Spawned, battle.Health), Is.EqualTo((finish, 4 * size, 100 - 4 * size)));
            Assert.That(battle.State, Is.EqualTo(size == 25 ? Phase.Defeat : Phase.Victory));
        }

        [TestCase(true, 74536)]
        [TestCase(false, 74464)]
        public void FullScatterScheduleRestartsAfterEachWaveClears(bool historical, int finish)
        {
            var json = JObject.Parse(Json("breakwater"));
            json["health"] = 100;
            var groups = new JArray(Enumerable.Range(0, 4).Select(i => new JObject
            {
                ["route"] = "tide", ["pattern"] = "scatter", ["count"] = 25,
                ["delay"] = 900, ["interval"] = 300, ["seed"] = 9999 - i
            }));
            json["waves"] = new JArray(Enumerable.Range(0, 8).Select(_ => new JObject
                { ["delay"] = 900, ["groups"] = groups.DeepClone() }));
            var stage = Stage.Parse(json.ToString());
            var battle = historical ? HistoricalBattle.Create(stage) : new Battle(stage);
            Assert.That(battle.Deploy(0, Roster.Snare));
            Assert.That(battle.Deploy(1, Roster.Beacon));
            Assert.That(battle.Deploy(2, Roster.Beacon));
            battle.Start();
            // The live snare eventually breaks. Later waves clear sooner with
            // no gate, but every wave must still wait for all 100 departures.
            int wave = 0;
            while (battle.Tick < 80000 && battle.State == Phase.Running)
            {
                battle.Step();
                if (battle.WaveIndex == wave) continue;
                Assert.That(battle.Spawned, Is.EqualTo(++wave * 100));
                Assert.That(battle.Runners, Is.Empty);
                Assert.That(battle.WaveStartTick, Is.EqualTo(battle.Tick + 900));
            }
            Assert.That(battle.UnitAt(0) != null, Is.EqualTo(historical));
            Assert.That(battle.Balance, Is.EqualTo(BattleEconomy.BalanceCap));
            Assert.That((battle.State, battle.Tick, battle.WaveIndex, battle.Spawned, battle.Defeated, battle.Health),
                Is.EqualTo((Phase.Victory, finish, 7, 800, 800, 100)));
        }

        [Test]
        public void HistoricalBreakwaterExecutesThePreviewScheduleExactly()
        {
            var map = Stage.Parse(Json("breakwater"));
            var wave = map.Network.Waves.Single();
            var battle = HistoricalBattle.Create(map);
            Assert.That(wave.Count, Is.EqualTo(24));
            Assert.That(wave.Departures.Last().Tick, Is.EqualTo(811));
            Assert.That(battle.Deploy(0, Roster.Snare));
            Assert.That(battle.Deploy(1, Roster.Beacon));
            Assert.That(battle.Deploy(2, Roster.Beacon));
            battle.Start();
            int spawned = 0;
            for (int tick = 0; tick < 1070; tick++)
            {
                battle.Step();
                foreach (var departure in wave.Departures.Where(d => d.Tick == tick))
                {
                    spawned++;
                    Assert.That(battle.Runners.Single(r => r.Id == spawned).Lateral, Is.EqualTo(departure.Lateral));
                }
                Assert.That(battle.Spawned, Is.EqualTo(spawned));
            }
            Assert.That((battle.State, battle.Tick, battle.Blocks, battle.Defeated, battle.Health),
                Is.EqualTo((Phase.Victory, 1070, 10, 24, 5)));
        }
    }
}
