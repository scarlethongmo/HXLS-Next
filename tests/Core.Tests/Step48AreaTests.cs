using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Hxls.Content;
using Hxls.Simulation;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed class Step48AreaTests
    {
        // Original pack and stage. Both routes run from (50,250) to (850,250).
        // Each departure is one runner. The default road speed is 10 units per step.
        private static Battle Create(int[] delays, int windup = 4, int radius = 10, int travel = 10,
            int air = -1, int range = 800, bool quickGuard = false, bool slowFirst = false)
        {
            object Post(string name, string role, int reach, int interval, int charge, int area = 0) => new
            {
                id = "reef:" + name, nameZh = name, nameEn = name, role, price = 20,
                holdTicks = role == "trap" ? 5 : 0, blockCapacity = role == "tower" ? 0 : 2,
                blockRange = 0, areaRadius = area,
                stats = new { health = 20, power = interval == 0 ? 0 : 6, range = reach, radius = 20,
                    speed = 0, interval, windup = charge, air = false }
            };
            var text = JsonConvert.SerializeObject(new
            {
                formatVersion = 2, id = "reef", version = 1, dependencies = Array.Empty<string>(),
                defenders = new[]
                {
                    Post("burst", "tower", range, 16, windup, radius),
                    Post("bolt", "tower", 800, 16, 2), Post("pin", "tower", 150, 16, 0),
                    Post("guard", "duelist", 0, quickGuard ? 1 : 8, quickGuard ? 0 : 2),
                    Post("snare", "trap", 0, 0, 0)
                },
                enemies = Array.Empty<object>()
            });
            string digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
            var catalog = UnitCatalog.Load(new[] { new PackText("reef", text, digest) }, out var issues);
            Assert.That(issues, Is.Empty);
            var map = JObject.Parse(@"{
                'formatVersion':11,'draftType':'sketch','id':'test:reef','title':'Reef','width':9,'height':5,
                'health':3,'entrances':['west'],'core':'east',
                'points':[{'id':'west','x':50,'y':250},{'id':'east','x':850,'y':250},
                    {'id':'north','x':450,'y':100},{'id':'south','x':450,'y':400}],
                'roads':[{'id':'pass','from':'west','to':'east'}],
                'sites':[{'id':'gate','kind':'ground','road':'pass','along':5000},
                    {'id':'near','kind':'platform','point':'north'},{'id':'far','kind':'platform','point':'south'}],
                'rules':{'initialBalance':400,'defenders':['reef:burst','reef:bolt','reef:pin','reef:guard','reef:snare']},
                'triggers':[],'routes':[{'id':'cross','name':'Cross','roads':['pass']},
                    {'id':'fly','name':'Fly','air':{'entry':'west','controls':[]}}],
                'waves':[{'delay':0,'groups':[]}]
            }");
            map["travelTicks"] = travel;
            map["requires"] = JArray.FromObject(new[] { new { id = "reef", version = 1, sha256 = digest } });
            map["waves"][0]["groups"] = JArray.FromObject(delays.Select((delay, i) => new
            {
                route = i == air ? "fly" : "cross",
                enemy = i == air ? "base:glider" : slowFirst && i == 0 ? "base:brute" : "base:raider",
                count = 1, interval = 1, delay, pattern = "single"
            }));
            return new Battle(Stage.Parse(map.ToString(), catalog));
        }

        private static Deployment Place(Battle b, int slot, string name)
        {
            var unit = b.AllowedDefenders(b.Map.Network.Sites[slot].Kind).Single(d => d.Id == "reef:" + name);
            Assert.That(b.Deploy(slot, unit));
            return b.DeploymentAt(slot);
        }

        private static void Until(Battle b, int completed)
        {
            while (b.Tick < completed && b.State == Phase.Running && !b.IsPaused) b.Step();
            Assert.That(b.Tick, Is.EqualTo(completed));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ImpactReselectsByCurrentCentreInSpawnOrderEvenWhenAnObserverFails(bool fail)
        {
            var b = Create(new[] { 0, 2, 3, 4 }, air: 3);
            var post = Place(b, 1, "burst");
            var facts = new List<BattleFact>();
            b.FactCommitted += facts.Add;
            var order = new List<string>();
            var victims = new List<Runner>();
            var error = new InvalidOperationException("shot");
            b.Shot += (slot, victim) =>
            {
                victims.Add(victim);
                order.Add($"shot{victim.Id}");
                if (fail && order.Count == 1) throw error;
            };
            b.Hit += (_, victim, _) => order.Add($"hit{((Runner)victim).Id}");
            b.Start();
            b.Step();
            var first = b.Runners.Single();
            var point = post.AimPoint.Value;
            Assert.That(point, Is.EqualTo(new MapPosition(50, 250)));
            Assert.That(post.Target, Is.SameAs(first));
            Until(b, post.ImpactTick);
            // The first two centres have moved out, even though the second body overlaps.
            Assert.That(post.AimPoint, Is.EqualTo(point));
            Assert.That(b.Runners.Select(r => r.Position.X), Is.EqualTo(new[] { 90, 70, 60 }));
            if (fail) Assert.That(Assert.Throws<InvalidOperationException>(b.Step), Is.SameAs(error));
            else b.Step();
            Assert.That(order, Is.EqualTo(new[] { "shot3", "hit3", "shot4", "hit4" }));
            Assert.That(victims.Select(r => r.Airborne), Is.EqualTo(new[] { false, true }));
            Assert.That(b.Runners.Select(r => r.Id), Is.EqualTo(new[] { 1, 2 }));
            Assert.That(b.Runners.All(r => r.Life == r.Stats.MaxHealth));
            var hits = facts.Where(f => f.Kind == BattleFactKind.Hit).ToArray();
            Assert.That(hits.Select(f => f.TargetId), Is.EqualTo(facts.Where(f => f.Kind == BattleFactKind.Spawned)
                .Skip(2).Select(f => f.SourceId)));
            Assert.That(hits.All(f => f.SourceId == post.InstanceId && f.Tick == b.Tick));
            Assert.That(hits.Select(f => f.Amount), Is.EqualTo(victims.Select(r => r.Stats.MaxHealth - r.Life)));
            Assert.That(b.Defeated, Is.EqualTo(2));
            Assert.That(post.AimPoint, Is.Null);
            Assert.That(post.Target, Is.Null);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SingleAndAreaCanAimAtTheSameRunnerAndAreaSurvivesItsDeath(bool areaFirst)
        {
            var b = Create(new[] { 0, 4 });
            var first = Place(b, 1, areaFirst ? "burst" : "bolt");
            var second = Place(b, 2, areaFirst ? "bolt" : "burst");
            var area = areaFirst ? first : second;
            var hits = new List<(long source, int id)>();
            b.Hit += (source, victim, _) => hits.Add((source.InstanceId, ((Runner)victim).Id));
            b.Start();
            b.Step();
            Assert.That(first.Target, Is.SameAs(b.Runners.Single()));
            Assert.That(second.Target, Is.SameAs(first.Target));
            Until(b, 3);
            Assert.That(b.Runners, Is.Empty);
            Assert.That(area.Attack, Is.EqualTo(AttackPhase.Windup));
            Assert.That(area.AimPoint, Is.EqualTo(new MapPosition(50, 250)));
            Until(b, 5);
            Assert.That(hits, Is.EqualTo(new[] { ((areaFirst ? second : first).InstanceId, 1), (area.InstanceId, 2) }));
            Assert.That(b.State, Is.EqualTo(Phase.Victory));
        }

        [Test]
        public void ALeakBeforeImpactDoesNotCancelThePoint()
        {
            var b = Create(new[] { 0, 9 }, windup: 9, travel: 1);
            var post = Place(b, 1, "burst");
            b.Start();
            Until(b, 8);
            Assert.That(b.Health, Is.EqualTo(b.Map.Health - 1));
            Assert.That(b.Runners, Is.Empty);
            Assert.That(post.AimPoint, Is.Not.Null);
            int hit = 0;
            b.Shot += (_, r) => hit = r.Id;
            Until(b, 10);
            Assert.That(hit, Is.EqualTo(2));
            Assert.That(post.AimPoint, Is.Null);
        }

        [Test]
        public void EmptyAreaConsumesTheNormalIntervalWithoutInventingAHit()
        {
            var b = Create(new[] { 0 });
            var area = Place(b, 1, "burst");
            int shots = 0, hits = 0, records = 0;
            b.Shot += (_, _) => shots++;
            b.Hit += (_, _, _) => hits++;
            b.FactCommitted += f => { if (f.Kind == BattleFactKind.Hit) records++; };
            b.Start();
            b.Step();
            int next = area.ReadyTick;
            Until(b, area.ImpactTick + 1);
            Assert.That((shots, hits, records), Is.EqualTo((0, 0, 0)));
            Assert.That(area.Attack, Is.EqualTo(AttackPhase.Cooldown));
            Assert.That(area.AimPoint, Is.Null);
            Assert.That(area.ReadyTick, Is.EqualTo(next));
            Until(b, next);
            Assert.That(area.Attack, Is.EqualTo(AttackPhase.Ready));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ResetOrWithdrawalCancelsAnAreaEvenWhenTheOriginalTargetHasDied(bool reset)
        {
            var b = Create(new[] { 0, 4 });
            var area = Place(b, 1, "burst");
            Place(b, 2, "bolt");
            b.Start();
            Until(b, 3);
            Assert.That(area.AimPoint, Is.Not.Null);
            if (reset) { b.Reset(); b.Start(); }
            else { Assert.That(b.Withdraw(1)); Place(b, 1, "bolt"); }
            Assert.That(area.AimPoint, Is.Null);
            Assert.That(area.Target, Is.Null);
            Until(b, 5);
            Assert.That(b.Runners.Last().Life, Is.EqualTo(b.Runners.Last().Stats.MaxHealth));
        }

        [TestCase(0)]
        [TestCase(2)]
        public void OverlappingBurstsDoNotDoubleCountDeaths(int windup)
        {
            var b = Create(new[] { 0, 0 }, windup: windup, radius: 50);
            var first = Place(b, 1, "burst");
            var second = Place(b, 2, "burst");
            var hits = new List<BattleFact>();
            b.FactCommitted += f => { if (f.Kind == BattleFactKind.Hit) hits.Add(f); };
            b.Start();
            Until(b, windup + 1);
            Assert.That(b.State, Is.EqualTo(Phase.Victory));
            Assert.That(b.Defeated, Is.EqualTo(2));
            Assert.That(hits.Select(f => f.SourceId), Is.EqualTo(new[] { first.InstanceId, first.InstanceId }));
            Assert.That(first.AimPoint, Is.Null);
            Assert.That(second.Attack, Is.EqualTo(windup == 0 ? AttackPhase.Ready : AttackPhase.Cooldown));
        }

        [Test]
        public void SingleTargetTowersStillAvoidReservedKills()
        {
            var b = Create(new[] { 0, 1 });
            var first = Place(b, 1, "bolt");
            var second = Place(b, 2, "bolt");
            b.Start();
            b.Step();
            Assert.That(first.Target, Is.SameAs(b.Runners[0]));
            Assert.That(second.Target, Is.Null);
            b.Step();
            Assert.That(second.Target, Is.SameAs(b.Runners[1]));
            Assert.That(second.AimPoint, Is.Null);
        }

        [Test]
        public void RadiusOnlyAppliesAfterAcquisitionAndIsIndependentOfTowerReach()
        {
            var b = Create(new[] { 0, 44 }, radius: 800, range: 150);
            var area = Place(b, 1, "burst");
            b.Start();
            Until(b, 40);
            Assert.That(area.Attack, Is.EqualTo(AttackPhase.Ready));
            b.Step();
            Assert.That(area.AimPoint, Is.EqualTo(new MapPosition(450, 250)));
            Until(b, 45);
            Assert.That(b.Defeated, Is.EqualTo(2));
        }

        [Test]
        public void BothHeldEnemiesCanAttackAndTheSecondRemainsAfterTheFirstDies()
        {
            var b = Create(new[] { 0, 0 });
            var guard = Place(b, 0, "guard");
            b.Start();
            Until(b, 40);
            var pair = guard.Occupants.ToArray();
            Assert.That(pair.Length, Is.EqualTo(2));
            b.Step();
            Assert.That(pair.All(r => r.Target == guard));
            Until(b, 48);
            Assert.That(pair[0].Life, Is.Zero);
            Assert.That(pair[0].HeldAt, Is.EqualTo(-1));
            Assert.That(pair[1].HeldAt, Is.EqualTo(guard.Slot));
            Assert.That(guard.Occupants.Single(), Is.SameAs(pair[1]));
            Assert.That(guard.BlockUsed, Is.EqualTo(1));
            Until(b, 56);
            Assert.That(guard.BlockUsed, Is.Zero);
            Assert.That(b.State, Is.EqualTo(Phase.Victory));
        }

        [TestCase(1)]
        [TestCase(6)]
        public void ANewOccupantCannotStealASeatPriorityOrRestartTheOpeningClock(int lead)
        {
            // The slower first departure reaches the stop before or during the guard's windup.
            int Arrival(int speed) => (400 * 10 + speed - 1) / speed;
            int slow = Arrival(EnemyCatalog.Brute.Stats.MoveSpeed);
            int fast = slow - lead;
            var b = Create(new[] { 0, fast - Arrival(EnemyCatalog.Raider.Stats.MoveSpeed) }, slowFirst: true);
            var guard = Place(b, 0, "guard");
            b.Start();
            Until(b, slow);
            Assert.That(guard.Occupants.Select(r => r.Id), Is.EqualTo(new[] { 2, 1 }));
            Until(b, fast + guard.Stats.AttackIntervalTicks);
            Assert.That(guard.Occupants.Single().Id, Is.EqualTo(1));
            Assert.That(guard.Occupant.Target, Is.SameAs(guard));
            Assert.That(guard.Occupant.HeldAt, Is.EqualTo(guard.Slot));
        }

        [Test]
        public void ADeadFirstOccupantDoesNotHideTheNextLivingTargetDuringTheSameStep()
        {
            var b = Create(new[] { 0, 0 }, quickGuard: true);
            var pin = Place(b, 1, "pin");
            var guard = Place(b, 0, "guard");
            var hits = new List<(long source, int id)>();
            b.Hit += (source, victim, _) => hits.Add((source.InstanceId, ((Runner)victim).Id));
            b.Start();
            Until(b, 40);
            Assert.That(guard.Occupants.Count, Is.EqualTo(2));
            b.Step();
            Assert.That(hits, Is.EqualTo(new[] { (pin.InstanceId, 1), (guard.InstanceId, 2) }));
            Assert.That(guard.Occupants, Is.Empty);
            Assert.That(guard.BlockUsed, Is.Zero);
        }

        [Test]
        public void TrapUsesEachOccupantsOwnExpiry()
        {
            var b = Create(new[] { 0, 2 });
            var trap = Place(b, 0, "snare");
            b.Start();
            Until(b, 42);
            var pair = trap.Occupants.ToArray();
            Assert.That(pair.Length, Is.EqualTo(2));
            Until(b, 40 + trap.Unit.HoldTicks + 1);
            Assert.That(pair[0].LastAdvance, Is.GreaterThan(0));
            Assert.That(pair[1].LastAdvance, Is.Zero);
            Assert.That(trap.Occupants.Single(), Is.SameAs(pair[1]));
            Until(b, 42 + trap.Unit.HoldTicks + 1);
            Assert.That(trap.Occupants, Is.Empty);
            Assert.That(pair[1].LastAdvance, Is.GreaterThan(0));
        }
    }
}
