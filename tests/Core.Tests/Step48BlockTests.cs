using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Hxls.Content;
using Hxls.Packs;
using Hxls.Simulation;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed class Step48BlockTests
    {
        private static string Samples
        {
            get
            {
                var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
                while (root != null && !File.Exists(Path.Combine(root.FullName, "HxlsNext.sln"))) root = root.Parent;
                return Path.Combine(root!.FullName, "content", "step48");
            }
        }

        // All variants go through the public package loader and complete Stage validation.
        private static Battle Game(string[] groups = null, int travel = 10, int capacity = 3,
            int range = 100, int body = 0, int speed = 100, Action<JObject, JObject> edit = null)
        {
            var pack = JObject.Parse(File.ReadAllText(Path.Combine(Samples, "packs", "inlet", "pack.json")));
            var map = JObject.Parse(File.ReadAllText(Path.Combine(Samples, "maps", "inlet.json")));
            map.Remove("draftType");
            map["travelTicks"] = travel;
            map["health"] = 20;
            map["rules"]["defenders"] = new JArray("inlet:warden", "base:guard");
            var guard = pack["defenders"][0];
            guard["blockCapacity"] = capacity;
            guard["blockRange"] = range;
            foreach (var e in pack["enemies"])
            {
                e["stats"]["radius"] = body;
                e["stats"]["speed"] = speed;
            }
            map["waves"][1].Remove();
            map["waves"][0]["groups"] = JArray.FromObject((groups ?? new[] { "light" }).Select(name => new
            {
                route = "cross", enemy = "inlet:" + name, delay = 0, interval = 1, count = 1, pattern = "single"
            }));
            edit?.Invoke(map, pack);
            string text = pack.ToString(Formatting.None);
            string sha = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
            map["requires"][0]["sha256"] = sha;
            var catalog = UnitCatalog.Load(new[] { new PackText("inlet", text, sha) }, out var issues);
            Assert.That(issues, Is.Empty);
            return new Battle(Stage.Parse(map.ToString(), catalog));
        }

        private static Deployment Place(Battle battle, int slot = 0, string id = "inlet:warden")
        {
            var unit = battle.AllowedDefenders(SiteKind.Ground).Single(d => d.Id == id);
            Assert.That(battle.Deploy(slot, unit), Is.True);
            return battle.DeploymentAt(slot);
        }

        private static void Until(Battle b, int tick)
        {
            while (b.Tick < tick && b.State == Phase.Running && !b.IsPaused) b.Step();
            Assert.That(b.Tick, Is.EqualTo(tick));
        }

        [Test]
        public void InletPackDemonstratesBothNewVictimsAndWeightedRefill()
        {
            var packs = new InstalledPacks(Path.Combine(Samples, "packs"));
            Assert.That(packs.Issues, Is.Empty);
            var b = new Battle(Stage.Parse(File.ReadAllText(Path.Combine(Samples, "maps", "inlet.json")), packs.Catalog));
            var guard = Place(b);
            Assert.That(b.Deploy(1, b.AllowedDefenders(SiteKind.Platform).Single()));
            var mortar = b.DeploymentAt(1);
            var firstHits = new List<Runner>();
            int firstImpact = -1;
            b.Shot += (slot, r) =>
            {
                if (slot != 1) return;
                if (firstImpact < 0) firstImpact = b.Tick;
                if (b.Tick == firstImpact) firstHits.Add(r);
            };
            Runner original = null;
            bool lightPair = false, heavyRefill = false;
            b.Start();
            while (b.State == Phase.Running && b.Tick < 1600)
            {
                b.Step();
                if (mortar.AimPoint.HasValue) original ??= (Runner)mortar.Target;
                Assert.That(guard.Occupants.Sum(r => r.Enemy.BlockCost), Is.EqualTo(guard.BlockUsed));
                if (guard.Occupants.Count != 2 || b.WaveIndex != 0) continue;
                if (guard.BlockUsed == 2) lightPair = true;
                if (lightPair && guard.BlockUsed == 3) heavyRefill = true;
            }
            Assert.That(original?.EnemyId, Is.EqualTo("inlet:free"));
            Assert.That(firstHits, Has.Count.GreaterThanOrEqualTo(2));
            Assert.That(firstHits, Does.Not.Contain(original));
            Assert.That(heavyRefill);
            Assert.That(b.State, Is.EqualTo(Phase.Victory));
        }

        [TestCase(0, 40)]
        [TestCase(100, 30)]
        public void SkipOverweightThenTakeLighterAndIgnoreUnblockable(int range, int arrival)
        {
            var b = Game(new[] { "light", "heavy", "light", "free" }, capacity: 2, range: range);
            var guard = Place(b);
            var facts = new List<BattleFact>();
            b.FactCommitted += f => { if (f.Kind == BattleFactKind.Blocked) facts.Add(f); };
            b.Start();
            Until(b, arrival + 2);
            Assert.That(guard.Occupants.Select(r => r.Id), Is.EqualTo(new[] { 1, 3 }));
            Assert.That(guard.BlockUsed, Is.EqualTo(2));
            Assert.That(facts.Select(f => f.TargetId), Is.EqualTo(guard.Occupants.Select(r => r.InstanceId)));
            Assert.That(b.Runners[1].HeldAt, Is.EqualTo(-1));
            Assert.That(b.Runners[3].HeldAt, Is.EqualTo(-1));
            Assert.That(b.Runners[1].Position.X, Is.GreaterThan(guard.Occupant.Position.X));
            Assert.That(guard.Occupants.All(r => r.Target == guard && r.HeldAt == guard.Slot));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void WholeRelationSetIsReleasedOnWithdrawAndReset(bool reset)
        {
            var b = Game(new[] { "light", "heavy" });
            var guard = Place(b);
            b.Start();
            Until(b, 32);
            var both = guard.Occupants.ToArray();
            Assert.That(both.Length, Is.EqualTo(2));
            Assert.That(guard.BlockUsed, Is.EqualTo(3));
            if (reset) b.Reset();
            else Assert.That(b.Withdraw(0));
            Assert.That(guard.Occupants, Is.Empty);
            Assert.That(guard.BlockUsed, Is.Zero);
            Assert.That(both.All(r => r.HeldAt == -1 && r.Target == null));
            var fresh = Place(b);
            if (reset) b.Start();
            Until(b, 45);
            Assert.That(fresh.Occupants.Count, Is.EqualTo(reset ? 2 : 0));
            Assert.That(b.Blocks, Is.EqualTo(2));
            Assert.That(b.Runners.All(r => reset != both.Contains(r)));
        }

        [Test]
        public void DestructionReleasesEveryoneBeforeMovementAndCannotResellTheSeat()
        {
            var b = Game(new[] { "light", "light" }, edit: (_, p) => p["defenders"][0]["stats"]["health"] = 1);
            var guard = Place(b);
            b.Start();
            Until(b, 35);
            Assert.That(guard.Occupants.Count, Is.EqualTo(2));
            b.Step();
            Assert.That(b.DeploymentAt(0), Is.Null);
            Assert.That(guard.Occupants, Is.Empty);
            Assert.That(b.Withdraw(0), Is.False);
            Assert.That(b.Runners.All(r => r.HeldAt == -1 && r.Target == null && r.LastAdvance > 0));
            var fresh = Place(b);
            b.Step();
            Assert.That(fresh.Occupants, Is.Empty);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void SwappingBetweenSpatialAndExactDoesNotStealTheSameArrival(bool spatial)
        {
            var b = Game();
            Place(b, id: spatial ? "inlet:warden" : "base:guard");
            b.Start();
            Until(b, spatial ? 30 : 40);
            Assert.That(b.Blocks, Is.EqualTo(1));
            var replacement = Place(b, id: spatial ? "base:guard" : "inlet:warden");
            Until(b, 55);
            Assert.That(b.Blocks, Is.EqualTo(1));
            Assert.That(replacement.Occupants, Is.Empty);
        }

        [TestCase(0, 350)]
        [TestCase(20, 330)]
        public void BodyExpandsClosedEntryButNotGuardBody(int body, int x)
        {
            var b = Game(body: body);
            var guard = Place(b);
            b.Start();
            Until(b, (x - 50) / 10 - 1);
            Assert.That(guard.Occupants, Is.Empty);
            b.Step();
            Assert.That(guard.Occupant.Position.X, Is.EqualTo(x));
            Assert.That(guard.Occupant.PreviousPosition.X, Is.EqualTo(x - 10));
            Assert.That(guard.Occupant.LastAdvance, Is.EqualTo(100));
        }

        [TestCase(101, true)]
        [TestCase(120, true)]
        [TestCase(121, false)]
        public void DisplacedOccupantChecksTheOuterBandBeforeAttack(int offset, bool bound)
        {
            var b = Game();
            var guard = Place(b);
            b.Start();
            Until(b, 35);
            var held = guard.Occupant;
            Assert.That(held.Target, Is.SameAs(guard));
            // Synthetic displacement isolates maintenance from normal walking.
            held.Position = new MapPosition(guard.Position.X - offset, guard.Position.Y);
            b.Step();
            Assert.That(held.HeldAt == guard.Slot, Is.EqualTo(bound));
            Assert.That(guard.Life, Is.EqualTo(bound ? 29 : 30));
        }

        [Test]
        public void AnEntireDiskCanBeCrossedBetweenTwoOutsideEndpoints()
        {
            var b = Game(travel: 1, range: 50, speed: 400, edit: (m, _) => m["sites"][0]["along"] = 2500);
            var guard = Place(b);
            b.Start();
            b.Step();
            Assert.That(guard.Occupant.Position.X, Is.EqualTo(200));
            Assert.That(guard.Occupant.RoadProgress, Is.EqualTo(150));
            Assert.That(guard.Occupant.LastAdvance, Is.EqualTo(150));
        }

        [Test]
        public void RoundingCannotDropADiagonalOneUnitContact()
        {
            var b = Game(range: 1, edit: (m, _) =>
            {
                m["height"] = 9;
                m["points"][0]["y"] = 50;
                m["points"][1]["y"] = 850;
            });
            var guard = Place(b);
            b.Start();
            Until(b, 57);
            Assert.That(guard.Occupant.Position.DistanceSquared(guard.Position), Is.LessThanOrEqualTo(1));
            Until(b, 60);
            Assert.That(guard.Occupants.Count, Is.EqualTo(1));
            Assert.That(b.Blocks, Is.EqualTo(1));
        }

        [TestCase(50, false, 0)]
        [TestCase(100, false, 0)]
        [TestCase(400, false, 0)]
        [TestCase(400, true, 0)]
        [TestCase(50, true, 2)]
        public void ReentryAfterATurnRearmsEvenWithinOneFastMove(int speed, bool fromPoint, int wait)
        {
            var b = Game(travel: 1, range: 50, speed: speed, edit: (m, p) =>
            {
                // This unused radius covers the whole loop. It must not be used by a replacement.
                var unused = p["defenders"][0].DeepClone();
                unused["id"] = "inlet:unused";
                unused["blockRange"] = 200;
                ((JArray)p["defenders"]).Add(unused);
                ((JArray)m["rules"]["defenders"]).Add("inlet:unused");
                m["points"][2] = JObject.Parse("{'id':'turn','x':450,'y':250}");
                ((JArray)m["points"]).Add(JObject.Parse("{'id':'far','x':450,'y':350}"));
                m["roads"] = JArray.Parse(@"[{'id':'pass','from':'west','to':'turn'},
                    {'id':'out','from':'turn','to':'far'},{'id':'back','from':'far','to':'turn'},
                    {'id':'after','from':'turn','to':'east'}]");
                m["routes"][0]["roads"] = new JArray("pass", "out", "back", "after");
                m["sites"] = JArray.Parse("[{'id':'gate','kind':'ground','point':'turn'}]");
            });
            int entry = fromPoint ? 400 : 350;
            var first = Place(b, id: fromPoint ? "base:guard" : "inlet:warden");
            b.Start();
            Until(b, (entry + speed - 1) / speed);
            var held = first.Occupant;
            Assert.That(held.RoadProgress, Is.EqualTo(entry));
            Assert.That(b.Withdraw(0));
            int arrival = b.Tick + (550 - entry + speed - 1) / speed;
            Until(b, b.Tick + wait);
            var second = Place(b);
            Until(b, arrival);
            Assert.That(b.Blocks, Is.EqualTo(2));
            Assert.That(second.Occupant, Is.SameAs(held));
            Assert.That(held.RoadProgress, Is.EqualTo(550));
            Assert.That(held.Position.Y, Is.EqualTo(300));
        }

        [Test]
        public void LargerSpatialReplacementCannotPullBackAPassingRunner()
        {
            var b = Game(range: 50, edit: (m, p) =>
            {
                var wide = p["defenders"][0].DeepClone();
                wide["id"] = "inlet:wide";
                wide["blockRange"] = 200;
                ((JArray)p["defenders"]).Add(wide);
                ((JArray)m["rules"]["defenders"]).Add("inlet:wide");
            });
            Place(b);
            b.Start();
            Until(b, 35);
            var wide = Place(b, id: "inlet:wide");
            Until(b, 68);
            Assert.That(wide.Occupants, Is.Empty);
            Assert.That(b.Blocks, Is.EqualTo(1));
        }

        [TestCase(0, 0)]
        [TestCase(99, 0)]
        [TestCase(100, 1)]
        [TestCase(110, 1)]
        public void ParallelRoadCanOnlyBindAtSpatialReachAndOnlyOnce(int range, int blocks)
        {
            var b = Game(range: range, edit: (m, _) =>
            {
                ((JArray)m["points"]).Add(JObject.Parse("{'id':'south','x':450,'y':350}"));
                var roads = (JArray)m["roads"];
                foreach (string branch in new[] { "pier", "south" })
                {
                    roads.Add(JObject.FromObject(new { id = "to" + branch, from = "west", to = branch }));
                    roads.Add(JObject.FromObject(new { id = "past" + branch, from = branch, to = "east" }));
                    ((JArray)m["routes"]).Add(JObject.FromObject(new { id = branch, name = branch,
                        roads = new[] { "to" + branch, "past" + branch } }));
                }
                m["sites"] = JArray.Parse(@"[{'id':'north','kind':'ground','point':'pier'},
                    {'id':'south','kind':'ground','point':'south'}]");
            });
            var first = Place(b, 1);
            var second = Place(b, 0);
            b.Start();
            Until(b, 42);
            Assert.That(b.Blocks, Is.EqualTo(blocks));
            Assert.That(second.Occupants, Is.Empty);
            Assert.That(first.Occupants.Count, Is.EqualTo(blocks));
            if (blocks > 0) Assert.That(b.Runners.Single().HeldAt, Is.EqualTo(1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void EarlierFractionOfStepWinsRegardlessOfDistantDeployment(bool extra)
        {
            var b = Game(new[] { "light", "heavy" }, travel: 1, speed: 105, edit: (m, p) =>
            {
                p["enemies"][1]["stats"]["speed"] = 250;
                p["enemies"][1]["blockCost"] = 1;
                m["waves"][0]["groups"][1]["delay"] = 2;
                m["points"][2].Remove();
                m["sites"][1] = JObject.Parse("{'id':'later','kind':'ground','road':'channel','along':8000}");
            });
            // At tick 3 the first has 85/105 of a step left. The second has only 150/250.
            var gate = Place(b, 0, "base:guard");
            if (extra) Place(b, 1);
            b.Start();
            Until(b, 4);
            Assert.That(gate.Occupant.Id, Is.EqualTo(2));
        }

        [Test]
        public void ASpatialSiteCannotGrabAirOrFreeRunners()
        {
            var b = Game(new[] { "free", "light" }, edit: (m, _) =>
            {
                ((JArray)m["routes"]).Add(JObject.Parse(
                    "{'id':'fly','name':'Fly','air':{'entry':'west','controls':[]}}"));
                var group = m["waves"][0]["groups"][1];
                group["route"] = "fly";
                group["enemy"] = "base:glider";
            });
            Place(b);
            b.Start();
            Until(b, 48);
            Assert.That(b.Blocks, Is.Zero);
        }

        [TestCase(0, 0, 0, 0, 1, 0)]
        [TestCase(2, 0, 2, 0, 1, -1)]
        [TestCase(-10, 5, 10, 5, 5, 32768)]
        [TestCase(-10, 6, 10, 6, 5, -1)]
        [TestCase(10, 0, 5, 0, 5, 65536)]
        [TestCase(10, 0, 11, 0, 5, -1)]
        [TestCase(-10, 0, 10, 0, 5, 16384)]
        public void ClosedDiskHandlesTangentMissAndStationarySegments(int x, int y, int endX, int endY,
            int radius, int fraction)
        {
            Assert.That(Battle.EntryFraction(new MapPosition(x, y), new MapPosition(endX, endY),
                new MapPosition(0, 0), radius), Is.EqualTo(fraction));
        }
    }
}
