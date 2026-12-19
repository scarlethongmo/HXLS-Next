using System.IO;
using System.Linq;
using Hxls.Content;
using Hxls.Simulation;
using Hxls.Verification;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed class MoonhookTests
    {
        private static string FileInRun(string file) => Path.Combine(TestContext.CurrentContext.TestDirectory, file);

        [Test]
        public void WorkshopSampleKeepsItsFourGroupsAndFinishesWithEitherLoadout()
        {
            var source = File.ReadAllText(FileInRun("moonhook.json"));
            Assert.That(StageDraft.TryParse(source, out var draft, out int version) && version == 7);
            var map = Stage.Parse(draft.ToJson());
            var wave = map.Network.Waves.Single();
            Assert.That(wave.Departures, Is.EqualTo(Stage.Parse(source).Network.Waves.Single().Departures));
            Assert.That(wave.Groups.Select(g => (g.Enemy.Id, g.Pattern, g.Count)), Is.EqualTo(new[]
            {
                ("base:brute", SpawnPattern.Single, 2), ("base:raider", SpawnPattern.Pairs, 2),
                ("base:glider", SpawnPattern.Alternating, 3), ("base:striker", SpawnPattern.Scatter, 2)
            }));
            Assert.That(wave.Groups[3].Seed, Is.EqualTo(1));
            foreach (bool defend in new[] { false, true })
            {
                var b = new Battle(map);
                if (defend)
                    Assert.That(b.Deploy(0, Roster.Guard) && b.Deploy(1, Roster.Beacon) && b.Deploy(2, Roster.Beacon));
                b.Start();
                while (b.State == Phase.Running && b.Tick < 120 * Battle.TickRate) b.Step();
                AssertFinished(b);
            }
        }

        [Test]
        public void LiveTradesAtExactBoundariesProduceThePlayerReference()
        {
            var b = new Battle(Stage.Parse(File.ReadAllText(FileInRun("moonhook.json"))));
            var trace = new MoonhookTrace(b);
            void Until(int tick)
            {
                while (b.Tick < tick && b.State == Phase.Running && !b.IsPaused)
                {
                    b.Step();
                    trace.Frame();
                }
                Assert.That(b.Tick, Is.EqualTo(tick));
            }
            Assert.That(b.Deploy(0, Roster.Guard));
            b.Start();
            trace.Frame();
            Until(30);
            Assert.That(b.Deploy(1, Roster.Beacon) && b.Balance == 190);
            Until(145);
            var jet = b.Runners.Single(r => r.Id == 7);
            Assert.That(jet.EnemyId, Is.EqualTo("base:striker"));
            Assert.That((jet.ImpactTick, jet.LastAdvance, jet.Target), Is.EqualTo((145, 0, b.DeploymentAt(0))));
            Until(146);
            Assert.That(b.DeploymentAt(0).Life == 8 && jet.LastAdvance > 0);
            Until(158);
            var raider = b.DeploymentAt(0).Occupant;
            Assert.That(raider.Id == 2 && b.Withdraw(0) && b.Balance == 280 && raider.HeldAt == -1);
            Until(159);
            Assert.That(raider.LastAdvance > 0 && b.Deploy(0, Roster.Snare));
            Until(235);
            var tower = b.DeploymentAt(1);
            Assert.That(jet.Target == tower && jet.ImpactTick == 235 && jet.LastAdvance == 0);
            b.SetPaused(true);
            Assert.That(b.Deploy(1, Roster.Watch) && b.DeploymentAt(1) != tower && jet.Target == null);
            b.Step();
            trace.Frame();
            Assert.That((b.Tick, b.Balance), Is.EqualTo((235, 160)));
            b.SetPaused(false);
            Until(236);
            Assert.That(jet.LastAdvance > 0 && b.DeploymentAt(1).Life == 10);
            Until(244);
            var brute = b.DeploymentAt(0).Occupant;
            Until(245);
            Assert.That(brute.Id == 6 && brute.HeldAt == -1 && brute.LastAdvance > 0);
            Assert.That(b.DeploymentAt(0) == null && b.Balance == 170);
            Until(246);
            Assert.That(b.Deploy(2, Roster.Beacon) && b.Balance == 50);
            while (b.State == Phase.Running && b.Tick < 120 * Battle.TickRate)
            {
                b.Step();
                trace.Frame();
            }
            AssertFinished(b);
            trace.Save(FileInRun("moonhook-core.trace"));
        }

        private static void AssertFinished(Battle b)
        {
            Assert.That(b.Tick, Is.Positive);
            Assert.That(b.Spawned, Is.InRange(1, b.Map.UnitCount));
            Assert.That(b.Defeated, Is.InRange(0, b.Spawned));
            Assert.That(b.State, Is.EqualTo(b.Health > 0 ? Phase.Victory : Phase.Defeat));
            if (b.State == Phase.Victory) Assert.That(b.Spawned, Is.EqualTo(b.Map.UnitCount));
            TestContext.WriteLine($"{b.State} step={b.Tick} kills={b.Defeated} life={b.Health} " +
                $"blocks={b.Blocks} funds={b.Balance}");
        }
    }
}
