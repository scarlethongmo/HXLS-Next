using System.Collections.Generic;
using System.Linq;
using Hxls.Content;
using Hxls.Simulation;
using NUnit.Framework;
using static Hxls.Tests.Pre34Pier;

namespace Hxls.Tests
{
    public class Pre34HistoryTests
    {
        // Shot ticks and gate arrivals from public S0 (189298a) replays.
        // Ticks here label the step about to execute. The final counter is one higher.
        [TestCase("skyreach", 37, 983, 64, 6, 5)]
        [TestCase("bellport", 141, 800, 43, 8, 3)]
        [TestCase("breakwater", 20, 1069, 96, 10, 5)]
        [TestCase("prism-bay", 145, 333, 22, 5, 2)]
        [TestCase("tidegate", 36, 159, 8, 2, 2)]
        [TestCase("tidegate", 9, 159, 8, 2, 2, true)]
        public void WindupAccumulatesAcrossClearedWaves(string name, int first, int last,
            int shots, int blocks, int health, bool duel = false)
        {
            var b = new Battle(Stage.Parse(Example(name)));
            Assert.That(b.Deploy(Gate, duel ? Roster.Guard : Roster.Snare));
            for (int i = 1; i < b.Map.Network.Sites.Count; i++)
                Assert.That(b.Deploy(i, duel ? Roster.Watch : Roster.Beacon));

            var log = new List<(int tick, int slot, int id)>();
            var held = new List<(int tick, int id)>();
            int air = 0;
            b.Shot += (slot, r) =>
            {
                log.Add((b.Tick, slot, r.Id));
                if (r.Airborne) air++;
            };
            b.Start();
            while (b.State == Phase.Running && b.Tick < 1500)
            {
                int count = b.Blocks;
                b.Step();
                if (b.Blocks != count)
                    held.Add((b.Tick - 1, b.DeploymentAt(Gate).Occupant.Id));
            }
            int windup = duel ? 4 : 2;
            int shift = b.Map.Network.Waves.Count * windup;
            Assert.That((b.State, b.Health, b.Tick), Is.EqualTo((Phase.Victory, health, last + shift + 1)));
            Assert.That(log.Count, Is.EqualTo(shots));
            Assert.That(log.First().tick, Is.EqualTo(first + windup));
            Assert.That(log.Last().tick, Is.EqualTo(last + shift));
            // S0 killed these runners in the attack pass of their gate arrival tick.
            // With a pending shot they occupy the gate until impact.
            var extra = new List<(int tick, int id)>();
            if (name == "bellport") extra.AddRange(new[] { (182, 1), (800 + windup, 11) });
            if (name == "breakwater") extra.Add((852, 20));
            Assert.That(held.Count, Is.EqualTo(blocks + extra.Count));
            foreach (var arrival in extra)
            {
                Assert.That(held, Does.Contain(arrival));
                Assert.That(log.Last(h => h.id == arrival.id).tick, Is.EqualTo(arrival.tick + windup));
            }
            if (name == "skyreach")
            {
                Assert.That(air, Is.EqualTo(7 * 4));
                Assert.That(log[28], Is.EqualTo((477 + shift, 1, 9)));
            }
            if (duel)
                Assert.That(log.Where(h => h.slot == Gate).Select(h => h.tick), Is.EqualTo(new[] { 87, 159 }));
        }

        [TestCase("tideway", 21, 24, 151, 2, 32, 154, 393)]
        [TestCase("tideway", 21, 24, 270, 5, 32, 291, 393)]
        [TestCase("lantern-bay", 18, 29, 331, 7, 2, 435, 551)]
        public void GridRunnerLeavesEightNeighboursBeforeImpact(string name, int first, int second,
            int oldShot, int id, int cell, int finisher, int oldEnd)
        {
            var b = new Battle(Stage.Parse(Example(name)));
            Assert.That(b.ToggleTower(first) && b.ToggleTower(second));
            var hits = new List<(int, int)>();
            b.Shot += (slot, victim) => { if (victim.Id == id) hits.Add((b.Tick, slot)); };
            b.Start();
            Until(b, oldShot + 1);
            var tower = b.DeploymentAt(first);
            var runner = b.Runners.Single(r => r.Id == id);
            Assert.That(tower.Target, Is.SameAs(runner));
            Assert.That(tower.ImpactTick, Is.EqualTo(oldShot + 2));
            Until(b, oldShot + 2);
            Assert.That(b.Map.Route[runner.Progress / b.Map.TravelTicks], Is.EqualTo(cell));
            b.Step();
            Assert.That(tower.Target, Is.Null);
            Assert.That(hits, Does.Not.Contain((oldShot + 2, first)));
            Until(b, oldEnd + 2);
            Assert.That(hits.Last(), Is.EqualTo((finisher, second)));
            Assert.That((b.State, b.Defeated), Is.EqualTo((Phase.Victory, b.Map.WaveSize)));
        }

        [Test]
        public void TwinwakeLastRunnerCrossesWhileGateStillOccupied()
        {
            var b = new Battle(Stage.Parse(Example("twinwake")));
            Assert.That(b.Deploy(Gate, Roster.Snare));
            Assert.That(b.Deploy(West, Roster.Beacon) && b.Deploy(Mid, Roster.Beacon));
            var arrivals = new List<int>();
            var hits = new List<(int tick, int id)>();
            b.Shot += (_, r) => hits.Add((b.Tick, r.Id));
            b.Start();
            while (b.Tick < 561 && b.State == Phase.Running)
            {
                int before = b.Blocks;
                b.Step();
                if (before != b.Blocks) arrivals.Add(b.DeploymentAt(Gate).Occupant.Id);
            }
            Assert.That(b.WaveStartTick, Is.EqualTo(248 + 2));
            // S0 intercepted 5..11. Four earlier kills now occur just after arrival.
            Assert.That(arrivals, Is.EqualTo(Enumerable.Range(1, 10)));
            var gate = b.DeploymentAt(Gate);
            var last = b.Runners.Single(r => r.Id == 11);
            int threshold = b.Map.Network.StopsOn(1).Single().Distance * b.Map.TravelTicks;
            Assert.That(last.RoadProgress, Is.LessThan(threshold));
            b.Step();
            Assert.That(last.RoadProgress, Is.GreaterThan(threshold));
            Assert.That(last.HeldAt, Is.EqualTo(-1));
            Assert.That((gate.Occupant.Id, gate.Occupant.Life), Is.EqualTo((10, 1)));
            Until(b, 564);
            Assert.That(gate.Occupant, Is.Null);
            Assert.That(hits.Last(), Is.EqualTo((559 + 2 + 2, 10)));
            Until(b, 665);
            Assert.That(hits.Where(h => h.id == 11).Select(h => h.tick), Is.EqualTo(new[] { 580, 597 }));
            Assert.That((hits.Count, b.Blocks, b.Defeated, b.Health, b.State),
                Is.EqualTo((44 - 2, 10, 10, 2, Phase.Victory)));
        }
    }
}
