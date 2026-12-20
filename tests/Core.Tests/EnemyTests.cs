using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Hxls.Content;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed class EnemyTests
    {
        private static string Json(string id = "crosswind") =>
            File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, id + ".json"));
        private static DraftEditor Open(string id = "crosswind") => new DraftEditor(StageDraft.Parse(Json(id)));
        private static void Ok(PlanIssue result) => Assert.That(result, Is.EqualTo(PlanIssue.None));
        private static int Version(StageDraft d) => (int)JObject.Parse(d.ToJson())["formatVersion"];

        [Test]
        public void CatalogIsReadOnlyAndMatchesTheOriginalMovingClock()
        {
            Assert.That(EnemyCatalog.All.Select(e => e.Id), Is.EqualTo(new[]
                { "base:raider", "base:brute", "base:glider", "base:striker" }));
            Assert.Throws<NotSupportedException>(() => ((IList<EnemyDefinition>)EnemyCatalog.All).Clear());
            foreach (var e in EnemyCatalog.All)
            {
                Assert.That(EnemyCatalog.TryGet(e.Id, out var found));
                Assert.That(found, Is.SameAs(e));
                Assert.That(e.Stats.MoveSpeed, Is.Positive);
                Assert.That(e.Stats.CanAttack, Is.EqualTo(e != EnemyCatalog.Glider));
            }
            Assert.That(EnemyCatalog.DefaultFor(false), Is.SameAs(EnemyCatalog.Raider));
            Assert.That(EnemyCatalog.DefaultFor(true), Is.SameAs(EnemyCatalog.Glider));
            Assert.That((UnitStats.TicksPerSecond, UnitStats.NormalSpeed), Is.EqualTo((30, 100)));
            foreach (var route in Stage.Parse(Json()).Network.Routes)
            {
                var stats = EnemyCatalog.DefaultFor(route.IsAir).Stats;
                Assert.That((stats.MaxHealth, stats.IsAir, stats.MoveSpeed), Is.EqualTo((4, route.IsAir, 100)));
                foreach (int travel in new[] { 1, 16, 29, StageDraft.MaxTravel })
                    Assert.That((route.Length * travel + stats.MoveSpeed - 1) / stats.MoveSpeed,
                        Is.EqualTo(route.TravelTime(travel)));
            }

            var brute = EnemyCatalog.Brute.Stats;
            var raider = EnemyCatalog.Raider.Stats;
            Assert.That(brute.MaxHealth, Is.GreaterThan(raider.MaxHealth));
            Assert.That(brute.AttackPower, Is.GreaterThan(raider.AttackPower));
            Assert.That(brute.MoveSpeed, Is.LessThan(raider.MoveSpeed));
            var glider = EnemyCatalog.Glider.Stats;
            Assert.That((glider.AttackPower, glider.AttackRange, glider.AttackIntervalTicks,
                glider.WindupTicks, glider.AttacksPerSecond), Is.EqualTo((0, 0, 0, 0, 0m)));
            var striker = EnemyCatalog.Striker.Stats;
            Assert.That(striker.IsAir && striker.WindupTicks > 0 && striker.WindupTicks < striker.AttackIntervalTicks);
            Assert.That(striker.AttacksPerSecond, Is.EqualTo(30m / striker.AttackIntervalTicks));
        }

        [Test]
        public void StaticAndContactUnitsCanReuseTheFullStatRange()
        {
            var passive = new UnitStats(1, 0, 0, 0, 0, 0, 0, false);
            var contact = new UnitStats(1, 1, 0, 0, 0, 1, 0, false);
            var max = new UnitStats(UnitStats.HealthLimit, UnitStats.PowerLimit, UnitStats.RangeLimit,
                UnitStats.RadiusLimit, UnitStats.SpeedLimit, UnitStats.IntervalLimit, UnitStats.IntervalLimit - 1, true);
            Assert.That(passive.CanAttack, Is.False);
            Assert.That(contact.CanAttack && contact.AttacksPerSecond == 30m);
            Assert.That(max.CanAttack && max.AttacksPerSecond == 0.1m);
        }

        [TestCase(0, 1, 0, 0, 0, 30, 0)]
        [TestCase(1_000_001, 1, 0, 0, 0, 30, 0)]
        [TestCase(1, -1, 0, 0, 0, 30, 0)]
        [TestCase(1, 1_000_001, 0, 0, 0, 30, 0)]
        [TestCase(1, 1, -1, 0, 0, 30, 0)]
        [TestCase(1, 1, 801, 0, 0, 30, 0)]
        [TestCase(1, 1, 0, -1, 0, 30, 0)]
        [TestCase(1, 1, 0, 101, 0, 30, 0)]
        [TestCase(1, 1, 0, 0, -1, 30, 0)]
        [TestCase(1, 1, 0, 0, 401, 30, 0)]
        [TestCase(1, 1, 0, 0, 0, 0, 0)]
        [TestCase(1, 1, 0, 0, 0, 301, 0)]
        [TestCase(1, 1, 0, 0, 0, 30, -1)]
        [TestCase(1, 1, 0, 0, 0, 30, 30)]
        [TestCase(1, 0, 1, 0, 0, 0, 0)]
        [TestCase(1, 0, 0, 0, 0, 1, 0)]
        [TestCase(1, 0, 0, 0, 0, 0, 1)]
        public void RejectsOutOfRangeStatsAndContradictoryAttacks(int hp, int power, int reach,
            int radius, int speed, int interval, int windup) =>
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                new UnitStats(hp, power, reach, radius, speed, interval, windup, false));

        [TestCase("tideway", 1)]
        [TestCase("twinwake", 3)]
        [TestCase("tidegate", 3)]
        [TestCase("bellport", 4)]
        [TestCase("breakwater", 5)]
        [TestCase("skyreach", 6)]
        public void LegacyDefaultsRequireNoFormatUpgrade(string id, int version)
        {
            Assert.That(StageDraft.TryParse(Json(id), out var draft, out int source));
            Assert.That((source, Version(draft)), Is.EqualTo((version, version)));
            Assert.That(draft.ToJson(), Does.Not.Contain("\"enemy\""));
            var stage = Stage.Parse(draft.ToJson());
            if (version == 1)
            {
                Assert.That(stage.Network, Is.Null);
                Assert.That(stage.Route, Is.EqualTo(draft.Route));
                return;
            }
            foreach (var wave in stage.Network.Waves)
            {
                foreach (var group in wave.Groups)
                    Assert.That(group.Enemy, Is.SameAs(EnemyCatalog.DefaultFor(stage.Network.Routes[group.Route].IsAir)));
                foreach (var d in wave.Departures)
                    Assert.That(d.EnemyId, Is.EqualTo(stage.Network.Routes[d.Route].IsAir ? "base:glider" : "base:raider"));
            }
        }

        [Test]
        public void LegacyBlockFileAlsoGetsGroundDefaults()
        {
            var doc = JObject.Parse(Json("twinwake"));
            doc["formatVersion"] = 2;
            doc["sites"][0]["kind"] = "block";
            doc["sites"][0]["holdTicks"] = 60;
            doc["sites"][1]["range"] = doc["sites"][2]["range"] = 205;
            Assert.That(StageDraft.TryParse(doc.ToString(), out var draft, out int version));
            Assert.That((version, Version(draft)), Is.EqualTo((2, 3)));
            Assert.That(draft.Plan.Waves.SelectMany(w => w.Departures).All(d => d.Enemy == EnemyCatalog.Raider));
        }

        [TestCase(0, "base:striker", "ground")]
        [TestCase(1, "base:brute", "air")]
        [TestCase(2, "base:glider", "ground")]
        [TestCase(3, "base:raider", "air")]
        [TestCase(0, "base:guard", "Unknown enemy")]
        [TestCase(0, "base:Raider", "Unknown enemy")]
        [TestCase(0, "base:raider ", "Unknown enemy")]
        [TestCase(0, "", "Unknown enemy")]
        public void FilesCannotImplicitlySubstituteEnemies(int index, string id, string reason)
        {
            var doc = JObject.Parse(Json());
            doc["waves"][0]["groups"][index]["enemy"] = id;
            var error = Assert.Throws<InvalidDataException>(() => StageDraft.Parse(doc.ToString()));
            Assert.That(error.Message, Does.Contain(reason).And.Contain($"waves[0].groups[{index}]"));
            Assert.That(StageDraft.TryParse(doc.ToString(), out var draft, out int source), Is.False);
            Assert.That(draft, Is.Null);
            Assert.That(source, Is.Zero);
        }

        [TestCase("missing")]
        [TestCase("null")]
        [TestCase("number")]
        [TestCase("route")]
        [TestCase("site")]
        [TestCase("stat")]
        [TestCase("old")]
        [TestCase("future")]
        [TestCase("missingSeed")]
        [TestCase("extraSeed")]
        public void EnemyFieldIsRequiredOnlyOnV7Groups(string issue)
        {
            var doc = JObject.Parse(Json());
            var g = (JObject)doc["waves"][0]["groups"][0];
            switch (issue)
            {
                case "missing": g.Remove("enemy"); break;
                case "null": g["enemy"] = JValue.CreateNull(); break;
                case "number": g["enemy"] = 1; break;
                case "route": doc["routes"][0]["enemy"] = "base:raider"; break;
                case "site": doc["sites"][0]["enemy"] = "base:raider"; break;
                case "stat": g["attackPower"] = 999; break;
                case "old": doc["formatVersion"] = 6; break;
                case "future": doc["formatVersion"] = 10; break;
                case "missingSeed": ((JObject)doc["waves"][0]["groups"][3]).Remove("seed"); break;
                case "extraSeed": g["seed"] = 7; break;
            }
            Assert.That(StageDraft.TryParse(doc.ToString(), out _), Is.False);
        }

        [Test]
        public void InvalidAndRedundantSelectionsDoNotDirtyOrOverwriteHistory()
        {
            var e = Open();
            var before = e.Current;
            Ok(e.SetGroupEnemy(0, 0, "base:brute"));
            e.Undo();
            Assert.That(e.SetGroupEnemy(0, 0, null), Is.EqualTo(PlanIssue.UnknownEnemy));
            Assert.That(e.SetGroupEnemy(0, 1, "base:guard"), Is.EqualTo(PlanIssue.UnknownEnemy));
            Assert.That(e.SetGroupEnemy(0, 1, "base:brute"), Is.EqualTo(PlanIssue.EnemyRouteMismatch));
            Assert.That(e.SetGroupEnemy(0, 0, "base:striker"), Is.EqualTo(PlanIssue.EnemyRouteMismatch));
            Assert.That(e.SetGroupEnemy(1, 0, "base:brute"), Is.EqualTo(PlanIssue.Outside));
            Assert.That(e.SetGroupEnemy(0, -1, "base:brute"), Is.EqualTo(PlanIssue.Outside));
            Assert.That(Open("tideway").SetGroupEnemy(0, 0, "base:raider"), Is.EqualTo(PlanIssue.Outside));
            Ok(e.SetGroupEnemy(0, 0, "base:raider"));
            Assert.That(e.Current, Is.SameAs(before));
            Assert.That(!e.Dirty && !e.CanUndo && e.CanRedo);
            e.Redo();
            Assert.That(e.Current.Plan.Waves[0].Groups[0].EnemyId, Is.EqualTo("base:brute"));
        }

        [TestCase(2, 1, "base:glider")]
        [TestCase(3, 0, "base:raider")]
        public void CrossingRouteClassReplacesEnemyInOneEdit(int group, int route, string expected)
        {
            var e = Open();
            var before = e.Current;
            var g = before.Plan.Waves[0].Groups[group];
            Ok(e.SetGroup(0, group, route, g.Count, g.Interval, g.Delay));
            var after = e.Current;
            var updated = Stage.Parse(after.ToJson()).Network.Waves[0].Groups[group];
            Assert.That((updated.Route, updated.EnemyId, updated.Pattern, updated.Seed),
                Is.EqualTo((route, expected, g.Pattern, g.Seed)));
            e.Undo();
            Assert.That(e.Current, Is.SameAs(before));
            Assert.That(e.CanUndo, Is.False);
            e.Redo();
            Assert.That(e.Current, Is.SameAs(after));
        }

        [Test]
        public void EveryDepartureCarriesItsOwnTypeInStableGroupAndLaneOrder()
        {
            var e = Open();
            Assert.That(e.Current.Plan.Waves[0].Groups.Select(g => g.EnemyId),
                Is.EqualTo(new[] { "base:raider", "base:glider", "base:brute", "base:striker" }));
            Ok(e.ApplyPreset(0, 3, SpawnPattern.Pairs));
            Ok(e.SetGroup(0, 3, 1, 2, 45, 0));
            Ok(e.SetGroup(0, 2, 0, 1, 45, 0));
            Ok(e.MoveGroup(0, 3, 1));
            var wave = Stage.Parse(e.Current.ToJson()).Network.Waves.Single();
            Assert.That(wave.Departures.Select(d => (d.Tick, d.Route, d.EnemyId, d.Lateral)), Is.EqualTo(new[]
            {
                (0, 0, "base:raider", -25), (0, 0, "base:raider", 25),
                (0, 1, "base:striker", -25), (0, 1, "base:striker", 25),
                (0, 1, "base:glider", 0), (0, 0, "base:brute", 0)
            }));
        }

        [Test]
        public void NewWaveAndGroupDefaultByRouteAndSurviveReorderAndDeletion()
        {
            var e = Open("skyreach");
            Ok(e.AddWave(1));
            Ok(e.AddGroup(2, 0));
            Assert.That(e.Current.Plan.Waves[2].Groups.Select(g => g.EnemyId),
                Is.EqualTo(new[] { "base:glider", "base:raider" }));
            Ok(e.SetGroupEnemy(2, 0, "base:striker"));
            Ok(e.SetGroupEnemy(2, 1, "base:brute"));
            Ok(e.AddGroup(2, 1));
            Ok(e.MoveGroup(2, 0, 2));
            Ok(e.DeleteGroup(2, 1));
            Ok(e.MoveWave(2, 0));
            Ok(e.DeleteWave(1));
            var reopened = Stage.Parse(e.Current.ToJson()).Network;
            Assert.That(reopened.Waves[0].Groups.Select(g => g.EnemyId),
                Is.EqualTo(new[] { "base:brute", "base:striker" }));
            Assert.That(reopened.Waves[1].Groups.Select(g => g.EnemyId),
                Is.EqualTo(new[] { "base:glider", "base:raider" }));
            Assert.That(reopened.Routes[1].Air.Controls, Is.EqualTo(new[] { new MapPosition(750, 50) }));
        }

        [Test]
        public void SameClassRouteChangesKeepSelectionsOnFixedNetworksThroughReindex()
        {
            var e = Open("twinwake");
            Ok(e.AddAirRoute("Arc", 0, new[] { new MapPosition(600, 50) }));
            Ok(e.AddAirRoute("Direct", 0, Array.Empty<MapPosition>()));
            Ok(e.SetGroupEnemy(0, 0, "base:brute"));
            Ok(e.SetGroup(0, 0, 1, 2, 30, 0));
            Ok(e.SetGroup(1, 0, 1, 2, 30, 0));
            Ok(e.AddGroup(0, 2));
            Ok(e.SetGroupEnemy(0, 1, "base:striker"));
            Ok(e.SetGroup(0, 1, 3, 5, 40, 4));
            e.GroupSettings("Rerouted", 0, 1, 3, 50, 5, 18, 3);
            Ok(e.DeleteRoute(0));
            Ok(e.DeleteRoute(1));
            var n = Stage.Parse(e.Current.ToJson()).Network;
            Assert.That(n.Waves[0].Groups.Select(g => (g.EnemyId, g.Route, g.Count)), Is.EqualTo(new[]
                { ("base:brute", 0, 2), ("base:striker", 1, 3) }));
            Assert.That(n.Routes[1].Name, Is.EqualTo("Direct"));
            Assert.That(n.Waves[1].Departures.All(d => d.Enemy == EnemyCatalog.Raider));
        }

        [Test]
        public void FirstFlightAndSuggestedRoadUseCompatibleDefaults()
        {
            var e = new DraftEditor(StageDraft.BlankRoads("test:flight", "Flight", 10, 6));
            Assert.That(e.PlacePoint(PointKind.Entrance, 50, 50, false, out var entry), Is.EqualTo(RouteIssue.None));
            Assert.That(e.PlacePoint(PointKind.Core, 850, 350, false, out _), Is.EqualTo(RouteIssue.None));
            Ok(e.AddAirRoute("Direct", entry, Array.Empty<MapPosition>()));
            Assert.That(e.Current.Plan.Waves[0].Groups[0].Enemy, Is.SameAs(EnemyCatalog.Glider));
            Ok(e.SetGroupEnemy(0, 0, "base:striker"));
            var n = Stage.Parse(e.Current.ToJson()).Network;
            Assert.That(n.Roads, Is.Empty);
            Assert.That(n.Waves[0].Departures.All(d => d.Enemy == EnemyCatalog.Striker));

            var ground = Open("tidegate");
            var auto = ground.Current;
            Ok(ground.SetGroupEnemy(0, 0, "base:brute"));
            Assert.That(Version(ground.Current), Is.EqualTo(7));
            Assert.That(Stage.Parse(ground.Current.ToJson()).Network.Waves[0].Departures.All(d => d.Enemy == EnemyCatalog.Brute));
            ground.Undo();
            Assert.That(ground.Current, Is.SameAs(auto));
            Assert.That(auto.Sketch.AutomaticPlan);
        }

        [TestCase("bellport", 4)]
        [TestCase("breakwater", 5)]
        [TestCase("skyreach", 6)]
        public void OnlyTheLastNonDefaultSelectionCanReturnToOlderFormat(string id, int original)
        {
            var e = Open(id);
            var baseline = e.Current.ToJson();
            Ok(e.SetGroupEnemy(0, 0, "base:brute"));
            var doc = JObject.Parse(e.Current.ToJson());
            Assert.That((int)doc["formatVersion"], Is.EqualTo(7));
            Assert.That(doc.SelectTokens("waves[*].groups[*].enemy").Count(),
                Is.EqualTo(e.Current.Plan.Waves.Sum(w => w.Groups.Count)));
            Assert.That(Stage.Parse(doc.ToString()).Network.Waves[0].Groups[0].EnemyId, Is.EqualTo("base:brute"));
            if (original == 6)
            {
                Ok(e.SetGroupEnemy(0, 1, "base:striker"));
                Ok(e.SetGroupEnemy(0, 0, "base:raider"));
                Assert.That(Version(e.Current), Is.EqualTo(7));
                Ok(e.SetGroupEnemy(0, 1, "base:glider"));
            }
            else Ok(e.SetGroupEnemy(0, 0, "base:raider"));
            Assert.That(Version(e.Current), Is.EqualTo(original));
            Assert.That(e.Current.ToJson(), Is.EqualTo(baseline));
        }

        [Test]
        public void PresetsScatterAndSaveAsKeepEnemyAndExactDepartures()
        {
            var e = Open();
            var initial = e.Current;
            foreach (SpawnPattern pattern in Enum.GetValues(typeof(SpawnPattern)))
            {
                Ok(e.ApplyPreset(0, 3, pattern));
                var group = Stage.Parse(e.Current.ToJson()).Network.Waves.Single().Groups[3];
                Assert.That((group.Pattern, group.EnemyId), Is.EqualTo((pattern, "base:striker")));
                Assert.That(Enumerable.Range(0, group.Count).All(i => group.At(i).Enemy == EnemyCatalog.Striker));
            }
            Ok(e.SetScatterSeed(0, 3, 9999));
            Ok(e.SetGroup(0, 3, 1, 8, 41, 90));
            var expected = new Stage(e.Current).Network.Waves[0];
            var copy = e.Current.CopyAs("local:wind", "Wind");
            Assert.That(StageDraft.TryParse(copy.ToJson(), out var saved, out int version));
            Assert.That(version, Is.EqualTo(7));
            var reopened = new Stage(saved).Network.Waves[0];
            Assert.That(reopened.Groups[3].Seed, Is.EqualTo(9999));
            Assert.That(reopened.Departures, Is.EqualTo(expected.Departures));
            Assert.That(reopened.Departures.Count(d => d.EnemyId == "base:striker"), Is.EqualTo(8));
            Assert.That(initial.Plan.Waves[0].Groups[3].Seed, Is.EqualTo(7));
            Assert.That(saved.Id, Is.EqualTo("local:wind"));
        }
    }
}
