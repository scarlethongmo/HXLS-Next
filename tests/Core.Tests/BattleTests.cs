using System;
using System.IO;
using Hxls.Content;
using Hxls.Simulation;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed class BattleTests
    {
        private static string Json => File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, "tideway.json"));

        [Test]
        public void PlanningAllowsRefundsButNotPathCellsOrOverbooking()
        {
            var game = new Battle(Stage.Parse(Json));
            game.Step();
            Assert.That(game.Tick, Is.Zero);
            Assert.That(game.ToggleTower(-1), Is.False);
            Assert.That(game.ToggleTower(game.Map.Width * game.Map.Height), Is.False);
            Assert.That(game.ToggleTower(game.Map.Route[0]), Is.False);
            Assert.That(game.ToggleTower(21));
            Assert.That(game.ToggleTower(24));
            Assert.That(game.ToggleTower(0), Is.False);
            Assert.That(game.ToggleTower(21));
            Assert.That(game.Towers, Is.EqualTo(new[] { 24 }));
            game.Start();
            Assert.That(game.QuoteToggleTower(24).Trade.Value.Refund, Is.EqualTo(60));
            Assert.That(game.ToggleTower(24));
            Assert.That(game.Balance, Is.EqualTo(340));
            Assert.That(game.Towers, Is.Empty);
            Assert.That(game.ToggleTower(game.Map.Route[0]), Is.False);
        }

        [TestCase(true, Phase.Victory, 393, 8, 3)]
        [TestCase(false, Phase.Defeat, 304, 0, 0)]
        public void HistoricalSampleReplay(bool deploy, Phase outcome, int ticks, int stopped, int health)
        {
            var game = HistoricalBattle.Create(Stage.Parse(Json));
            int shots = 0;
            game.Shot += (_, _) => shots++;
            if (deploy)
            {
                game.ToggleTower(21);
                game.ToggleTower(24);
            }
            game.Start();
            for (int i = 0; i < ticks - 1; i++) game.Step();
            Assert.That(game.State, Is.EqualTo(Phase.Running));
            game.Step();
            game.Start();
            game.Step();
            Assert.That(game.State, Is.EqualTo(outcome));
            Assert.That(game.Tick, Is.EqualTo(ticks));
            Assert.That(game.Defeated, Is.EqualTo(stopped));
            Assert.That(game.Health, Is.EqualTo(health));
            Assert.That(shots, Is.EqualTo(stopped * 4));
        }

        [TestCase("formatVersion", "2")]
        [TestCase("id", "'no_namespace'")]
        [TestCase("width", "1")]
        [TestCase("health", "1.5")]
        [TestCase("waveSize", "0")]
        [TestCase("spawnInterval", "0")]
        [TestCase("travelTicks", "-1")]
        [TestCase("extra", "true")]
        [TestCase("route", "[8,9]")]
        [TestCase("route", "[0,1,0]")]
        [TestCase("route", "[53,54]")]
        [TestCase("route", "[1]")]
        public void RejectsInvalidMaps(string key, string input)
        {
            var obj = JObject.Parse(Json);
            obj[key] = JToken.Parse(input);
            Assert.Throws<InvalidDataException>(() => Stage.Parse(obj.ToString()));
        }

        [Test]
        public void RejectsDuplicateKeys()
        {
            Assert.Throws<JsonReaderException>(() => Stage.Parse(Json.Insert(1, "\"health\": 3,")));
        }

        [Test]
        public void LogicAssembliesDoNotReferenceUnity()
        {
            foreach (var assembly in new[] { typeof(Stage).Assembly, typeof(Battle).Assembly })
                foreach (var reference in assembly.GetReferencedAssemblies())
                    Assert.That(reference.Name, Does.Not.StartWith("Unity"));
        }
    }
}
