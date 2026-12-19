using System.Collections.Generic;
using System.Linq;
using Hxls.Simulation;
using NUnit.Framework;
using static Hxls.Tests.Pre34Pier;

namespace Hxls.Tests
{
    public class Pre34CombatTests
    {
        [Test]
        public void StrikerOnlyStopsForTwoNineTickWindups()
        {
            var b = Run(Striker, Roster.Snare);
            var trap = b.DeploymentAt(Gate);
            var hits = new List<(int, long, int)>();
            b.Hit += (_, target, damage) => hits.Add((b.Tick, target.InstanceId, damage));
            // 200 units to the range boundary, then a 45-tick start-to-start interval.
            int distance = 0;
            for (int t = 0; t < 170; t++)
            {
                b.Step();
                var r = b.Runners.Single();
                bool stopped = t >= 80 && t < 89 || t >= 125 && t < 134;
                int advance = stopped ? 0 : 100;
                Assert.That(r.PreviousPosition.X, Is.EqualTo(100 + distance / 40));
                distance += advance;
                Assert.That((r.LastAdvance, r.RoadProgress, r.Position.X, r.Position.Y),
                    Is.EqualTo((advance, distance, 100 + distance / 40, 300)), $"t={t}");
                Assert.That(r.Attack == AttackPhase.Windup, Is.EqualTo(stopped));
                if (stopped)
                {
                    Assert.That(r.TargetInstanceId, Is.EqualTo(trap.InstanceId));
                    Assert.That((r.ImpactTick, r.ReadyTick), Is.EqualTo(t < 89 ? (89, 125) : (134, 170)));
                }
                Assert.That(trap.Life, Is.EqualTo(t < 89 ? 12 : t < 134 ? 10 : 8));
            }
            Assert.That(hits, Is.EqualTo(new[] { (89, trap.InstanceId, 2), (134, trap.InstanceId, 2) }));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void CancelBeforeImpactNeverTransfersLockToNewOccupant(bool replace)
        {
            var b = Run(Striker, Roster.Snare);
            var old = b.DeploymentAt(Gate);
            var hits = new List<(int, long)>();
            b.Hit += (_, victim, _) => hits.Add((b.Tick, victim.InstanceId));
            Until(b, 89);
            var r = b.Runners.Single();
            Assert.That(r.TargetInstanceId, Is.EqualTo(old.InstanceId));
            Assert.That(r.ImpactTick, Is.EqualTo(b.Tick));
            if (!replace) Assert.That(b.Withdraw(Gate));
            Assert.That(b.Deploy(Gate, replace ? Roster.Guard : Roster.Snare));
            var fresh = b.DeploymentAt(Gate);
            Assert.That(fresh.InstanceId, Is.Not.EqualTo(old.InstanceId));
            Assert.That(r.TargetInstanceId, Is.Null);
            Until(b, 90);
            Assert.That((r.Attack, r.LastAdvance, r.ReadyTick), Is.EqualTo((AttackPhase.Cooldown, 100, 125)));
            Until(b, 125);
            Assert.That(r.RoadProgress, Is.EqualTo((80 + 36) * 100));
            Assert.That(hits, Is.Empty);
            Assert.That(fresh.Life, Is.EqualTo(replace ? 10 : 12));
            Until(b, 126);
            Assert.That(r.TargetInstanceId, Is.EqualTo(fresh.InstanceId));
            Until(b, 135);
            Assert.That(hits, Is.EqualTo(new[] { (134, fresh.InstanceId) }));
            Assert.That(old.Life, Is.EqualTo(12));
        }

        [Test, Combinatorial]
        public void FlightCrossesOccupiedProjectionWithoutTakingMeleeDamage(
            [Values(Glider, Striker)] string enemy, [Values] bool duel)
        {
            var b = Run(enemy, duel ? Roster.Guard : Roster.Snare);
            int outgoing = 0;
            b.Hit += (source, _, _) =>
            {
                Assert.That(source, Is.InstanceOf<Runner>());
                outgoing++;
            };
            var gate = b.DeploymentAt(Gate);
            bool crossed = false;
            while (b.State == Phase.Running && b.Tick < 500)
            {
                b.Step();
                Assert.That(gate.Occupant, Is.Null);
                if (b.Runners.Count == 0) continue;
                var r = b.Runners.Single();
                Assert.That(r.HeldAt, Is.EqualTo(-1));
                if (r.Position.X > gate.Position.X) crossed = true;
                if (enemy == Glider)
                    Assert.That((r.LastAdvance, r.Attack), Is.EqualTo((100, AttackPhase.Disabled)));
            }
            Assert.That(crossed);
            Assert.That(gate.Life, Is.EqualTo((duel ? 10 : 12) - outgoing * 2));
            Assert.That(b.DeploymentAt(Gate) == null, Is.EqualTo(duel && enemy == Striker));
            Assert.That(outgoing, Is.EqualTo(enemy == Glider ? 0 : 5));
            Assert.That((b.Blocks, b.Health, b.State), Is.EqualTo((0, 19, Phase.Victory)));
        }

        [Test, Combinatorial]
        public void BothTowersUseHorizontalDistance([Values(Glider, Striker)] string enemy, [Values] bool watch)
        {
            var b = Run(enemy);
            Assert.That(b.Deploy(Mid, watch ? Roster.Watch : Roster.Beacon));
            var tower = b.DeploymentAt(Mid);
            // y gap 200. Largest horizontal gaps within 205 / 360 are 45 / 299.
            // At tick 40 the gap is 300, at tick 41 it is 298.
            int start = watch ? 41 : 142;
            Until(b, start);
            Assert.That(tower.Target, Is.Null);
            b.Step();
            var r = b.Runners.Single();
            Assert.That(tower.Target, Is.SameAs(r));
            int impact = start + (watch ? 4 : 2);
            var hits = new List<int>();
            b.Hit += (source, victim, _) =>
            {
                Assert.That(source, Is.SameAs(tower));
                Assert.That(victim, Is.SameAs(r));
                hits.Add(b.Tick);
            };
            Until(b, impact + 1);
            Assert.That(hits, Is.EqualTo(new[] { impact }));
            Assert.That(r.Life, Is.EqualTo(enemy == Glider ? 3 : 4));
        }

        [TestCase(Raider, 100, 4, 160, 6, 1)]
        [TestCase(Brute, 60, 10, 267, 12, 3)]
        public void GroundSpeedAndFirstBlow(string enemy, int speed, int life, int arrival, int windup, int power)
        {
            var b = Run(enemy, Roster.Guard);
            Until(b, 100);
            var r = b.Runners.Single();
            Assert.That((r.Life, r.RoadProgress, r.Position.X), Is.EqualTo((life, speed * 100, 100 + speed * 100 / 40)));
            Until(b, arrival - 1);
            Assert.That(b.Blocks, Is.Zero);
            b.Step();
            Assert.That(b.DeploymentAt(Gate).Occupant, Is.SameAs(r));
            Until(b, arrival + windup);
            Assert.That(b.DeploymentAt(Gate).Life, Is.EqualTo(10));
            b.Step();
            Assert.That(b.DeploymentAt(Gate).Life, Is.EqualTo(10 - power));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void BreakingOrWithdrawingGuardConsumesStopExactlyOnce(bool death)
        {
            var b = Run(Brute, Roster.Guard);
            var guard = b.DeploymentAt(Gate);
            // 267 steps to the gate. The fourth blow at 267 + 12 + 3*45 is lethal.
            int release = death ? 414 : 279;
            Until(b, release);
            var r = b.Runners.Single();
            Assert.That(guard.Occupant, Is.SameAs(r));
            Assert.That(r.RoadProgress, Is.EqualTo(16000));
            if (!death) Assert.That(b.Withdraw(Gate));
            b.Step();
            Assert.That(guard.Occupant, Is.Null);
            Assert.That(guard.Life, Is.EqualTo(death ? 0 : 10));
            Assert.That(b.DeploymentAt(Gate), Is.Null);
            Assert.That(b.Balance, Is.EqualTo(300 + b.Tick / 30 * 10 + (death ? 0 : 50)));
            Assert.That((r.HeldAt, r.LastAdvance, r.RoadProgress), Is.EqualTo((-1, 60, 16060)));
            Assert.That(b.Deploy(Gate, Roster.Guard));
            Assert.That(b.DeploymentAt(Gate).InstanceId, Is.Not.EqualTo(guard.InstanceId));
            Until(b, release + 267);
            Assert.That((b.Blocks, b.Health, b.State), Is.EqualTo((1, 19, Phase.Victory)));
        }
    }
}
