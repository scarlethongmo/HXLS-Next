using System.IO;
using Hxls.Content;
using Hxls.Simulation;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Hxls.Tests
{
    // One straight 800-unit road with a coincident flight path. At 40 ticks/tile
    // a speed-100 runner reaches the gate in 160 steps. Platforms are 200 away.
    internal static class Pre34Pier
    {
        public const int Gate = 0, West = 1, Mid = 2, East = 3;
        public const string Raider = "base:raider", Brute = "base:brute",
            Glider = "base:glider", Striker = "base:striker";

        public static string Example(string name) =>
            File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, name + ".json"));

        public static JObject Group(string enemy, string pattern = "single", int count = 1, int delay = 0)
        {
            var g = JObject.FromObject(new
            {
                route = enemy == Glider || enemy == Striker ? "sky" : "land",
                enemy, count, interval = 12, delay, pattern
            });
            if (pattern == "scatter") g["seed"] = 73;
            return g;
        }

        public static JObject Pier(params JObject[] groups) => JObject.FromObject(new
        {
            formatVersion = 7, draftType = "sketch", id = "qa:pier", title = "Pier",
            width = 10, height = 5, health = 20, travelTicks = 40,
            entrances = new[] { "in" }, core = "out",
            points = new[]
            {
                new { id = "in", x = 100, y = 300 }, new { id = "out", x = 900, y = 300 },
                new { id = "a", x = 100, y = 100 }, new { id = "b", x = 500, y = 100 },
                new { id = "c", x = 800, y = 100 }
            },
            roads = new[] { new { id = "pier", from = "in", to = "out" } },
            sites = new object[]
            {
                new { id = "gate", kind = "ground", road = "pier", along = 5000 },
                new { id = "west", kind = "platform", point = "a" },
                new { id = "mid", kind = "platform", point = "b" },
                new { id = "east", kind = "platform", point = "c" }
            },
            routes = new object[]
            {
                new { id = "land", name = "Land", roads = new[] { "pier" } },
                new { id = "sky", name = "Sky", air = new { entry = "in", controls = new object[0] } }
            },
            waves = new[] { new { delay = 0, groups } }
        });

        public static Battle Run(string enemy, Defender gate = null)
        {
            var battle = new Battle(Stage.Parse(Pier(Group(enemy)).ToString()));
            if (gate != null) Assert.That(battle.Deploy(Gate, gate));
            battle.Start();
            return battle;
        }

        public static void Until(Battle b, int tick)
        {
            while (b.Tick < tick && b.State == Phase.Running && !b.IsPaused)
            {
                int before = b.Tick;
                b.Step();
                Assert.That(b.Tick, Is.EqualTo(before + 1));
            }
            Assert.That(b.Tick, Is.EqualTo(tick));
        }
    }
}
