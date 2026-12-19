using System.Collections.Generic;
using System.IO;
using System.Linq;
using Hxls.Content;
using Hxls.Simulation;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using static Hxls.Tests.Pre34Pier;

namespace Hxls.Tests
{
    public class Pre34ContentTests
    {
        [Test, Combinatorial]
        public void FormationSurvivesSaveAndSpawnsInOrder(
            [Values(Raider, Brute, Glider, Striker)] string enemy,
            [Values("single", "pairs", "alternating", "scatter")] string shape)
        {
            // Fixed S0 vectors at interval 12, scatter seed 73. A second formation
            // departs at 0 and 12 to distinguish group order from a lateral sort.
            (int tick, int lane)[] rows = shape switch
            {
                "single" => new[] { (0,0), (12,0), (24,0), (36,0), (48,0), (60,0) },
                "pairs" => new[] { (0,-25), (0,25), (12,-25), (12,25), (24,-25), (24,25) },
                "alternating" => new[] { (0,-25), (0,25), (12,0), (24,-25), (24,25), (36,0) },
                _ => new[] { (0,-10), (12,23), (21,-3), (39,-8), (47,25), (63,-17) }
            };
            bool sky = enemy == Glider || enemy == Striker;
            string other = sky ? Brute : Striker;
            string json = Pier(Group(enemy, shape, 6), Group(other, count: 2)).ToString();
            var invalid = JObject.Parse(json);
            invalid["waves"][0]["groups"][0]["route"] = sky ? "land" : "sky";
            Assert.That(StageDraft.TryParse(invalid.ToString(), out _), Is.False);
            Assert.Throws<InvalidDataException>(() => Stage.Parse(invalid.ToString()));

            string saved = StageDraft.Parse(json).ToJson();
            Assert.That(StageDraft.TryParse(saved, out var draft, out int version));
            Assert.That(version, Is.EqualTo(7));
            var wave = draft.Plan.Waves.Single();
            var first = wave.Groups[0];
            Assert.That((first.EnemyId, first.Seed, first.Pattern.ToString().ToLowerInvariant()),
                Is.EqualTo((enemy, shape == "scatter" ? 73 : 0, shape)));
            var want = rows.Select(r => (r.tick, r.lane, enemy, route: sky ? 1 : 0)).ToList();
            want.Add((0, 0, other, sky ? 0 : 1));
            want.Add((12, 0, other, sky ? 0 : 1));
            want = want.OrderBy(r => r.tick).ToList();
            Assert.That(wave.Departures.Select(d => (d.Tick, d.Lateral, d.EnemyId, d.Route)), Is.EqualTo(want));

            var b = new Battle(new Stage(draft));
            b.Start();
            var instances = new HashSet<long>();
            int seen = 0;
            for (int tick = 0; tick <= want.Last().tick; tick++)
            {
                b.Step();
                Assert.That(b.Spawned, Is.EqualTo(want.Count(r => r.tick <= tick)));
                while (seen < b.Spawned)
                {
                    var r = b.Runners[seen];
                    var w = want[seen++];
                    Assert.That(instances.Add(r.InstanceId));
                    Assert.That((r.Id, r.Lateral, r.EnemyId, r.Route.Id),
                        Is.EqualTo((seen, w.lane, w.enemy, w.route == 1 ? "sky" : "land")));
                }
            }
        }

        [TestCase("base:ghost")]
        [TestCase(null)]
        public void InvalidEnemyDoesNotFallBack(string enemy)
        {
            var json = Pier(Group(Brute));
            var group = (JObject)json["waves"][0]["groups"][0];
            if (enemy == null) group.Remove("enemy");
            else group["enemy"] = enemy;
            Assert.That(StageDraft.TryParse(json.ToString(), out _), Is.False);
            Assert.Throws<InvalidDataException>(() => Stage.Parse(json.ToString()));
        }

        [TestCase(Brute, 0, Glider, Striker)]
        [TestCase(Striker, 1, Raider, Brute)]
        public void RouteAndRosterHistoryCannotChangeLaunchedBattle(
            string enemy, int from, string fallback, string replacement)
        {
            var editor = new DraftEditor(StageDraft.Parse(Pier(Group(enemy, "scatter", 6)).ToString()));
            var original = editor.Current;
            var b = new Battle(new Stage(original));
            b.Start();
            b.Step();
            Assert.That(editor.SetGroupEnemy(0, 0, "qa:absent"), Is.EqualTo(PlanIssue.UnknownEnemy));
            Assert.That(editor.SetGroupEnemy(0, 0, replacement), Is.EqualTo(PlanIssue.EnemyRouteMismatch));
            Assert.That(editor.CanUndo, Is.False);
            Assert.That(editor.RenameRoute(from, "North"), Is.EqualTo(PlanIssue.None));
            var renamed = editor.Current;
            Assert.That(renamed.Plan.Routes[from].Id, Is.EqualTo(original.Plan.Routes[from].Id));
            Assert.That(renamed.Plan.Routes[from].Name, Is.EqualTo("North"));
            Assert.That(editor.SetGroup(0, 0, 1 - from, 6, 12, 0), Is.EqualTo(PlanIssue.None));
            var changed = editor.Current;
            var g = changed.Plan.Waves[0].Groups[0];
            Assert.That((g.EnemyId, g.Route, g.Seed), Is.EqualTo((fallback, 1 - from, 73)));
            editor.Undo();
            Assert.That(editor.Current.ToJson(), Is.EqualTo(renamed.ToJson()));
            editor.Redo();
            Assert.That(editor.Current.ToJson(), Is.EqualTo(changed.ToJson()));
            Assert.That(editor.SetGroupEnemy(0, 0, replacement), Is.EqualTo(PlanIssue.None));
            Assert.That(editor.SetScatterSeed(0, 0, 19), Is.EqualTo(PlanIssue.None));
            Assert.That(editor.AddGroup(0, from), Is.EqualTo(PlanIssue.None));
            var both = editor.Current.ToJson();
            Assert.That(editor.DeleteGroup(0, 0), Is.EqualTo(PlanIssue.None));
            Assert.That(editor.Current.Plan.Waves[0].Groups.Single().EnemyId, Is.EqualTo(from == 1 ? Glider : Raider));
            editor.Undo();
            Assert.That(editor.Current.ToJson(), Is.EqualTo(both));
            editor.Redo();
            Assert.That(editor.Current.Plan.Waves[0].Groups.Count, Is.EqualTo(1));
            Until(b, 64);
            Assert.That(b.Map.Network.Routes[from].Name, Is.EqualTo(from == 1 ? "Sky" : "Land"));
            Assert.That(b.Runners.Select(r => r.EnemyId), Is.EqualTo(Enumerable.Repeat(enemy, 6)));
            Assert.That(b.Runners.Select(r => r.Lateral), Is.EqualTo(new[] { -10, 23, -3, -8, 25, -17 }));
        }

        [TestCase("tideway", 1)]
        [TestCase("twinwake", 2)]
        [TestCase("tidegate", 3)]
        [TestCase("bellport", 4)]
        [TestCase("breakwater", 5)]
        [TestCase("skyreach", 6)]
        public void LegacyDefaultsSurviveMigration(string name, int version)
        {
            var input = JObject.Parse(Example(name));
            if (version == 2)
            {
                input["formatVersion"] = 2;
                foreach (var site in input["sites"])
                {
                    if ((string)site["kind"] == "ground")
                    {
                        site["kind"] = "block";
                        site["holdTicks"] = 97;
                    }
                    else site["range"] = 701;
                }
            }
            Assert.That(StageDraft.TryParse(input.ToString(), out var draft, out var read));
            Assert.That(read, Is.EqualTo(version));
            var saved = Stage.Parse(draft.ToJson());
            if (version == 1)
            {
                var b = new Battle(saved);
                b.Start();
                b.Step();
                Assert.That(b.Runners.Single().EnemyId, Is.EqualTo(Raider));
                return;
            }
            static IEnumerable<(int, string, int, int, string)> Manifest(Stage stage) =>
                stage.Network.Waves.SelectMany((w, index) => w.Departures.Select(d =>
                    (index, stage.Network.Routes[d.Route].Id, d.Tick, d.Lateral, d.EnemyId)));
            Assert.That(Manifest(saved), Is.EqualTo(Manifest(new Stage(draft))));
            foreach (var wave in saved.Network.Waves)
                foreach (var d in wave.Departures)
                    Assert.That(d.EnemyId, Is.EqualTo(saved.Network.Routes[d.Route].IsAir ? Glider : Raider));
            if (version == 2)
            {
                var battle = new Battle(saved);
                Assert.That(battle.Deploy(Gate, Roster.Snare) && battle.Deploy(West, Roster.Beacon));
                Assert.That((battle.UnitAt(Gate).HoldTicks, battle.UnitAt(West).Range), Is.EqualTo((60, 205)));
            }
        }
    }
}
