using System.Collections.Generic;
using System.IO;
using System.Linq;
using Hxls.Content;
using Hxls.Simulation;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed class CombatReplayTests
    {
        private static Stage Load(string name) => Stage.Parse(File.ReadAllText(
            Path.Combine(TestContext.CurrentContext.TestDirectory, name + ".json")));

        // Same map and paid lineup. The G1 shot now locks the same target, then
        // lands after windup. A later kill can change who gets the next seat.
        [TestCase("tideway",     32,  393,  8, 3,  0)]
        [TestCase("twinwake",    58,  594, 11, 3,  7)]
        [TestCase("lantern-bay", 42,  551, 10, 2,  0)]
        [TestCase("prism-bay",  145,  334,  5, 2,  5)]
        [TestCase("bellport",   141,  801, 10, 3,  8)]
        [TestCase("skyreach",    37,  984, 16, 5,  6)]
        [TestCase("breakwater",  20, 1070, 24, 5, 10)]
        [TestCase("tidegate",    36,  160,  2, 2,  2)]
        [TestCase("tidegate",     9,  160,  2, 2,  2, true)]
        public void StandardReplaysKeepG1BaselineAndExplainFirstHit(string name, int firstTick,
            int finish, int kills, int health, int blocks, bool alternate = false)
        {
            var map = Load(name);
            var old = HistoricalBattle.Create(map);
            var current = new Battle(map);
            foreach (var b in new[] { old, current })
            {
                if (map.Network == null)
                {
                    int first = name == "tideway" ? 21 : 18;
                    int second = name == "tideway" ? 24 : 29;
                    Assert.That(b.ToggleTower(first) && b.ToggleTower(second));
                }
                else
                {
                    for (int i = 0; i < map.Network.Sites.Count; i++)
                        Assert.That(b.Deploy(i, Roster.For(map.Network.Sites[i].Kind)[alternate ? 1 : 0]));
                }
                b.Start();
            }

            var legacy = new List<(int tick, int slot, int id)>();
            var live = new List<(int tick, int slot, int id)>();
            old.Shot += (slot, unit) => legacy.Add((old.Tick, slot, unit.Id));
            current.Shot += (slot, unit) => live.Add((current.Tick, slot, unit.Id));
            for (int t = 0; t <= firstTick; t++) { old.Step(); current.Step(); }
            Assert.That(legacy.First().tick, Is.EqualTo(firstTick));
            Assert.That(live, Is.Empty);
            var tower = current.DeploymentAt(legacy[0].slot);
            int impact = firstTick + (alternate ? 4 : 2);
            Assert.That(tower.Attack, Is.EqualTo(AttackPhase.Windup));
            Assert.That(tower.ImpactTick, Is.EqualTo(impact));
            Assert.That(((Runner)tower.Target).Id, Is.EqualTo(legacy[0].id));
            for (int t = firstTick + 1; t <= impact; t++) current.Step();
            Assert.That(live.First(), Is.EqualTo((impact, legacy[0].slot, legacy[0].id)));
            for (int t = firstTick + 1; t < finish; t++) old.Step();
            Assert.That((old.State, old.Tick, old.Defeated, old.Health, old.Blocks),
                Is.EqualTo((Phase.Victory, finish, kills, health, blocks)));
        }

        [TestCase("tideway", 21, 24, 32, 395, 8, 3)]
        [TestCase("tideway", -1, -1, -1, 304, 0, 0)]
        public void CurrentGridReplay(string name, int first, int second, int lockTick, int finish, int kills, int health)
        {
            var b = new Battle(Load(name));
            if (first >= 0) Assert.That(b.ToggleTower(first) && b.ToggleTower(second));
            int shots = 0;
            b.Shot += (slot, unit) =>
            {
                if (shots++ == 0) Assert.That((slot, b.Tick), Is.EqualTo((first, lockTick + 2)));
            };
            b.Start();
            for (int i = 0; i < finish; i++)
            {
                Assert.That(b.State, Is.EqualTo(Phase.Running));
                b.Step();
                if (i == lockTick) Assert.That(b.DeploymentAt(first).Target, Is.SameAs(b.Runners[0]));
            }
            Assert.That((b.State, b.Tick, b.Defeated, b.Health, shots),
                Is.EqualTo((health == 0 ? Phase.Defeat : Phase.Victory, finish, kills, health, kills * 4)));
        }

        [TestCase("tidegate", false, false, 162, 2, 2, 2)]
        [TestCase("tidegate", false, true, 224, 2, 2, 2)]
        [TestCase("tidegate", true, false, 160, 2, 2, 2)]
        [TestCase("tidegate", true, true, 164, 2, 2, 2)]
        [TestCase("twinwake", false, false, 665, 10, 2, 10)]
        [TestCase("prism-bay", false, false, 336, 5, 2, 5)]
        [TestCase("bellport", false, false, 805, 10, 3, 10)]
        [TestCase("skyreach", false, false, 988, 16, 5, 6)]
        [TestCase("skyreach", true, false, 979, 16, 5, 6)]
        [TestCase("breakwater", false, false, 1072, 24, 5, 11)]
        [TestCase("crosswind", true, true, 316, 2, 1, 2)]
        [TestCase("crosswind", false, false, 334, 1, 0, 2)]
        public void CurrentRosterUsesTheAuthoredScheduleAndLocksRealTargets(string name, bool guard, bool watch,
            int finish, int kills, int health, int blocks)
        {
            var b = new Battle(Load(name));
            Assert.That(b.Deploy(0, guard ? Roster.Guard : Roster.Snare));
            for (int i = 1; i < b.Map.Network.Sites.Count; i++)
                Assert.That(b.Deploy(i, watch ? Roster.Watch : Roster.Beacon));

            int airHits = 0;
            b.Shot += (slot, unit) =>
            {
                if (!unit.Airborne) return;
                Assert.That(b.UnitAt(slot).IsRanged);
                airHits++;
            };
            b.Start();
            for (int t = 0; t < finish; t++)
            {
                var wave = b.Map.Network.Waves[b.WaveIndex];
                int relative = t - b.WaveStartTick;
                int spawned = b.Spawned;
                b.Step();
                foreach (var departure in wave.Departures.Where(d => d.Tick == relative))
                {
                    spawned++;
                    var unit = b.Runners.Single(r => r.Id == spawned);
                    Assert.That(unit.Enemy, Is.SameAs(departure.Enemy));
                    Assert.That(unit.Lateral, Is.EqualTo(departure.Lateral));
                }
                Assert.That(b.Spawned, Is.EqualTo(spawned));
                Assert.That(b.Runners.All(r => !r.Airborne || r.HeldAt == -1));
                if (name == "twinwake" && t == 561)
                {
                    // With windup the gate is still occupied when runner 11 crosses.
                    Assert.That(b.DeploymentAt(0).Occupant.Id, Is.EqualTo(10));
                    var last = b.Runners.Single(r => r.Id == 11);
                    Assert.That(last.HeldAt, Is.EqualTo(-1));
                    Assert.That(last.RoadProgress, Is.GreaterThan(702 * b.Map.TravelTicks));
                }
            }

            Assert.That((b.State, b.Tick, b.Defeated, b.Health, b.Blocks),
                Is.EqualTo((health == 0 ? Phase.Defeat : Phase.Victory, finish, kills, health, blocks)));
            if (name == "skyreach") Assert.That(airHits, Is.EqualTo(28));
            if (name == "crosswind")
            {
                Assert.That(b.QuoteDeploy(1, Roster.Beacon).Issue, Is.EqualTo(TradeIssue.BattleEnded));
                Assert.That(b.Deploy(1, Roster.Beacon) || b.Withdraw(0), Is.False);
            }
        }

        [TestCase(10, 1)]
        [TestCase(11, 0)]
        public void LockedTargetCanOnlyDodgeWhenItsEntireDiscLeavesRange(int windup, int hits)
        {
            var b = new Battle(Load("tidegate"), Defender.Tower(Roster.Beacon.Id, 100, 17, windup));
            Assert.That(b.Deploy(1, Roster.Beacon));
            b.Start();
            // The centre is exactly 100 away on acquisition. At 10 ticks the
            // radius-20 disc still overlaps (62,100), at 11 it clears (68,100).
            for (int i = 0; i <= 64; i++) b.Step();
            Assert.That(b.DeploymentAt(1).ImpactTick, Is.EqualTo(64 + windup));
            var runner = b.Runners[0];
            for (int i = 0; i < windup; i++) b.Step();
            Assert.That(runner.Life, Is.EqualTo(4 - hits));
            Assert.That(b.DeploymentAt(1).Target, Is.Null);
        }

        [Test]
        public void SameInputBoundariesGiveIdenticalMovementCombatAndMoneyAtEverySpeed()
        {
            var stage = Load("crosswind");
            var normal = Run(1);
            Assert.That(Run(2), Is.EqualTo(normal));
            Assert.That(Run(4), Is.EqualTo(normal));

            List<string> Run(int speed)
            {
                var trace = new List<string>();
                var b = new Battle(stage);
                b.Hit += (a, v, n) => trace.Add($"hit {b.Tick} {a.InstanceId} {v.InstanceId} {n}");
                b.DeploymentChanged += (reason, old, next) =>
                    trace.Add($"{reason} {b.Tick} {old?.InstanceId} {next?.InstanceId} {b.Balance}");
                Assert.That(b.Deploy(0, Roster.Guard) && b.Deploy(1, Roster.Watch));
                b.Start();
                while (b.State == Phase.Running && b.Tick < 600)
                {
                    for (int i = 0; i < speed && b.State == Phase.Running; i++)
                    {
                        switch (b.Tick)
                        {
                            case 68: Assert.That(b.Deploy(0, Roster.Snare)); break;
                            case 101: Assert.That(b.Deploy(1, Roster.Beacon)); break;
                            case 145: Assert.That(b.Withdraw(1)); break;
                            case 146: Assert.That(b.Deploy(1, Roster.Watch)); break;
                        }
                        b.Step();
                        trace.Add($"{b.Tick} {b.Balance} {b.State} {b.Health} {b.Blocks} {b.Defeated}");
                        foreach (var r in b.Runners) trace.Add($"{r.HeldAt} {r.RoadProgress} {Status(r)}");
                        foreach (int slot in b.DeploymentOrder) trace.Add($"{slot} {Status(b.DeploymentAt(slot))}");
                    }
                }
                Assert.That(b.State, Is.Not.EqualTo(Phase.Running));
                return trace;
            }

            string Status(Combatant a) =>
                $"{a.InstanceId} {a.Life} {a.Attack} {a.TargetInstanceId} {a.ImpactTick} {a.ReadyTick}";
        }
    }
}
