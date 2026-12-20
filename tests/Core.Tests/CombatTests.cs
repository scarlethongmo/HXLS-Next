using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Hxls.Content;
using Hxls.Simulation;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed class CombatTests
    {
        private static DraftEditor Gate(string id, int travel = 16, int count = 1)
        {
            var e = new DraftEditor(StageDraft.Parse(File.ReadAllText(
                Path.Combine(TestContext.CurrentContext.TestDirectory, "tidegate.json"))));
            e.SketchSettings("Combat", travel, 10);
            Assert.That(EnemyCatalog.TryGet(id, out var enemy));
            if (enemy.Stats.IsAir)
                Assert.That(e.AddAirRoute("Flight", 0, Array.Empty<MapPosition>()), Is.EqualTo(PlanIssue.None));
            Assert.That(e.SetGroup(0, 0, enemy.Stats.IsAir ? 1 : 0, count, 1, 0), Is.EqualTo(PlanIssue.None));
            Assert.That(e.SetGroupEnemy(0, 0, id), Is.EqualTo(PlanIssue.None));
            return e;
        }

        private static Battle Start(DraftEditor e, Defender defender)
        {
            var b = new Battle(new Stage(e.Current));
            Assert.That(b.Deploy(0, defender));
            b.Start();
            return b;
        }

        private static void Until(Battle b, int tick)
        {
            while (b.Tick < tick && b.State == Phase.Running && !b.IsPaused) b.Step();
            Assert.That(b.Tick, Is.EqualTo(tick));
        }

        [TestCase("base:raider", 4, 100, 64)]
        [TestCase("base:brute", 10, 60, 107)]
        [TestCase("base:glider", 4, 100, 64)]
        public void DepartureSuppliesStatsAndMovementKeepsTheFraction(string id, int hp, int speed, int arrival)
        {
            var b = Start(Gate(id), Roster.Snare);
            var departure = b.Map.Network.Waves[0].Departures.Single();
            for (int step = 1; step <= arrival; step++)
            {
                b.Step();
                var runner = b.Runners.Single();
                Assert.That(runner.Enemy, Is.SameAs(departure.Enemy));
                Assert.That(runner.Stats, Is.SameAs(runner.Enemy.Stats));
                Assert.That((runner.EnemyId, runner.Life, runner.RoadProgress),
                    Is.EqualTo((id, hp, Math.Min(6400, step * speed))));
                Assert.That(runner.Position.X, Is.EqualTo(50 + runner.RoadProgress / 16));
                Assert.That(runner.HeldAt, Is.EqualTo(!runner.Airborne && step == arrival ? 0 : -1));
            }
            if (id == "base:glider")
            {
                Assert.That(b.Runners[0].Attack, Is.EqualTo(AttackPhase.Disabled));
                Until(b, 128);
                Assert.That((b.Blocks, b.Health), Is.EqualTo((0, 9)));
            }
        }

        [Test]
        public void RaiderAndGuardWindUpIndependentlyAndDeadRaiderCannotReturnFire()
        {
            var b = Start(Gate("base:raider"), Roster.Guard);
            var guard = b.DeploymentAt(0);
            var shots = new List<int>();
            var counters = new List<int>();
            b.Hit += (a, t, damage) =>
            {
                Assert.That(a.Target, Is.Null);
                Assert.That(damage, Is.EqualTo(1));
                (a == guard ? shots : counters).Add(b.Tick);
            };
            Until(b, 64);
            var raider = b.Runners.Single();
            Assert.That(guard.Occupant, Is.SameAs(raider));
            Until(b, 65);
            Assert.That(raider.TargetInstanceId, Is.EqualTo(guard.InstanceId));
            Assert.That((raider.ImpactTick, raider.ReadyTick), Is.EqualTo((70, 94)));
            Until(b, 70);
            Assert.That(guard.Life, Is.EqualTo(10));
            b.Step();
            Assert.That((guard.Life, raider.Attack), Is.EqualTo((9, AttackPhase.Cooldown)));
            Until(b, 87);
            Assert.That(guard.Target, Is.SameAs(raider));
            Assert.That(guard.ImpactTick, Is.EqualTo(87));
            Until(b, 160);
            Assert.That(shots, Is.EqualTo(new[] { 87, 111, 135, 159 }));
            Assert.That(counters, Is.EqualTo(new[] { 70, 100, 130 }));
            Assert.That((guard.Life, raider.Life, b.Defeated, b.State), Is.EqualTo((7, 0, 1, Phase.Victory)));
            Assert.That(guard.Occupant, Is.Null);
            Assert.That(raider.Target, Is.Null);
        }

        [Test]
        public void BruteBreaksGuardOnceOverkillIsClampedAndNoRefundOrRecaptureOccurs()
        {
            var b = Start(Gate("base:brute"), Roster.Guard);
            var guard = b.DeploymentAt(0);
            var hits = new List<(int, int)>();
            int deaths = 0;
            b.Hit += (a, t, amount) => { if (t == guard) hits.Add((b.Tick, amount)); };
            b.DeploymentChanged += (reason, previous, current) =>
            {
                if (reason != DeploymentChange.Destroyed) return;
                Assert.That(previous, Is.SameAs(guard));
                Assert.That(current, Is.Null);
                deaths++;
            };
            Until(b, 254);
            var brute = b.Runners.Single();
            Assert.That((guard.Life, brute.HeldAt, brute.RoadProgress), Is.EqualTo((1, 0, 6400)));
            Assert.That(guard.HealthRatio, Is.EqualTo(0.1f));
            b.Step();
            Assert.That(hits, Is.EqualTo(new[] { (119, 3), (164, 3), (209, 3), (254, 1) }));
            Assert.That((guard.Life, guard.HealthRatio, b.Balance), Is.EqualTo((0, 0f, 380)));
            Assert.That(guard.Occupant, Is.Null);
            Assert.That(b.Withdraw(0), Is.False);
            Assert.That(b.DeploymentOrder, Is.Empty);
            Assert.That((brute.HeldAt, brute.RoadProgress), Is.EqualTo((-1, 6460)));
            Assert.That(b.Deploy(0, Roster.Guard));
            Until(b, 361);
            Assert.That((deaths, b.Blocks, b.Defeated, b.Health), Is.EqualTo((1, 1, 0, 9)));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ReleasingDuringGroundWindupNeverRewindsOrReusesAnArrival(bool replace)
        {
            var b = Start(Gate("base:raider"), Roster.Guard);
            Until(b, 70);
            var runner = b.Runners.Single();
            var old = b.DeploymentAt(0);
            Assert.That(runner.Target, Is.SameAs(old));
            if (!replace) Assert.That(b.Withdraw(0));
            Assert.That(b.Deploy(0, Roster.Snare));
            Assert.That(old.Occupant, Is.Null);
            Assert.That((runner.HeldAt, runner.RoadProgress), Is.EqualTo((-1, 6400)));
            Assert.That(runner.Target, Is.Null);
            b.Step();
            Assert.That(runner.RoadProgress, Is.EqualTo(6500));
            Until(b, 134);
            Assert.That((b.Blocks, old.Life, b.DeploymentAt(0).Life), Is.EqualTo((1, 10, 12)));
        }

        [Test]
        public void StrikerOnlyStopsDuringTwoNineTickWindupsAndHitsExactlyOncePerInterval()
        {
            var b = Start(Gate("base:striker", 20), Roster.Snare);
            var gate = b.DeploymentAt(0);
            var hits = new List<int>();
            b.Hit += (actor, victim, amount) =>
            {
                Assert.That(actor, Is.SameAs(b.Runners.Single()));
                Assert.That(victim, Is.SameAs(gate));
                Assert.That(amount, Is.EqualTo(2));
                hits.Add(b.Tick);
            };
            int progress = 0;
            for (int tick = 0; tick < 130; tick++)
            {
                b.Step();
                var flyer = b.Runners.Single();
                bool winding = (tick >= 40 && tick < 49) || (tick >= 85 && tick < 94);
                int advance = winding ? 0 : 100;
                progress += advance;
                Assert.That(flyer.Attack == AttackPhase.Windup, Is.EqualTo(winding), $"tick {tick}");
                Assert.That(flyer.Target, winding ? Is.SameAs(gate) : Is.Null);
                Assert.That((flyer.RoadProgress, flyer.LastAdvance, flyer.HeldAt), Is.EqualTo((progress, advance, -1)));
                Assert.That(flyer.Position.X - flyer.PreviousPosition.X, Is.EqualTo(advance / 20));
                Assert.That(gate.Life, Is.EqualTo(tick < 49 ? 12 : tick < 94 ? 10 : 8));
            }
            Assert.That(hits, Is.EqualTo(new[] { 49, 94 }));
            Assert.That(b.Blocks, Is.Zero);
            Assert.That(gate.Occupant, Is.Null);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void StrikerLosesItsInstanceOnTheImpactBoundaryAndMustFlyUntilReady(bool replace)
        {
            var b = Start(Gate("base:striker", 20), Roster.Snare);
            Until(b, 49);
            var flyer = b.Runners.Single();
            var old = b.DeploymentAt(0);
            Assert.That(flyer.Target, Is.SameAs(old));
            if (!replace) Assert.That(b.Withdraw(0));
            Assert.That(b.Deploy(0, replace ? Roster.Guard : Roster.Snare));
            var current = b.DeploymentAt(0);
            Assert.That(current.InstanceId, Is.Not.EqualTo(old.InstanceId));
            Assert.That(flyer.TargetInstanceId, Is.Null);
            Assert.That(flyer.Attack, Is.EqualTo(AttackPhase.Cooldown));
            Until(b, 85);
            Assert.That((flyer.RoadProgress, flyer.HeldAt, current.HealthRatio), Is.EqualTo((7600, -1, 1f)));
            b.Step();
            Assert.That(flyer.Target, Is.SameAs(current));
            Until(b, 95);
            Assert.That(current.Life, Is.EqualTo(current.Stats.MaxHealth - 2));
            Assert.That(old.HealthRatio, Is.EqualTo(1f));
        }

        [Test]
        public void DeathCancelsOtherStrikersAlreadyInWindupBeforeMovement()
        {
            var b = Start(Gate("base:striker", 20, 4), Roster.Snare);
            Until(b, 95);
            var gate = b.DeploymentAt(0);
            Assert.That(gate.Life, Is.EqualTo(2));
            Assert.That(b.Runners.Count(r => r.Target == gate), Is.EqualTo(3));
            b.Step();
            Assert.That(b.UnitAt(0), Is.Null);
            Assert.That(b.Runners.All(r => r.Target == null && r.LastAdvance == 100 && r.HeldAt < 0));
            Assert.That(b.Deploy(0, Roster.Guard));
            Until(b, 99);
            Assert.That(b.DeploymentAt(0).HealthRatio, Is.EqualTo(1f));
        }

        [Test]
        public void StrikerBreaksEqualDistanceTiesByInstanceEvenWhenReplacementKeepsOrder()
        {
            var e = Gate("base:striker", 20);
            Assert.That(e.PlacePlatform(450, 350, false), Is.EqualTo(RouteIssue.None));
            var b = new Battle(new Stage(e.Current));
            Assert.That(b.Deploy(2, Roster.Watch) && b.Deploy(1, Roster.Beacon));
            Assert.That(b.Deploy(2, Roster.Beacon));
            Assert.That(b.DeploymentOrder, Is.EqualTo(new[] { 2, 1 }));
            b.Start();
            Until(b, 47);
            var flyer = b.Runners.Single();
            Assert.That(flyer.Target, Is.SameAs(b.DeploymentAt(1)));
            Assert.That(flyer.Position.DistanceSquared(b.DeploymentAt(1).Position),
                Is.EqualTo(flyer.Position.DistanceSquared(b.DeploymentAt(2).Position)));
        }
    }
}
