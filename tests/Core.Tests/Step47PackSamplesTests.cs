using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Hxls.Content;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed class Step47PackSamplesTests
    {
        private static string Samples()
        {
            var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
            while (root != null && !File.Exists(Path.Combine(root.FullName, "HxlsNext.sln")))
                root = root.Parent;
            if (root == null) throw new DirectoryNotFoundException("Cannot locate HxlsNext.sln");
            return Path.Combine(root.FullName, "content", "step47");
        }

        private static JsonArray Units(string package, string side) =>
            JsonNode.Parse(File.ReadAllBytes(Path.Combine(Samples(), "packs", package, "pack.json")))[side].AsArray();

        private static UnitStats Stats(JsonNode unit)
        {
            var s = unit["stats"];
            return new UnitStats((int)s["health"], (int)s["power"], (int)s["range"], (int)s["radius"],
                (int)s["speed"], (int)s["interval"], (int)s["windup"], (bool)s["air"]);
        }

        [TestCase("jetty")]
        [TestCase("shoal")]
        public void ManifestAndDigestMatchTheOriginalAuthorInput(string id)
        {
            var directory = Path.Combine(Samples(), "packs", id);
            Assert.That(Directory.EnumerateFileSystemEntries(directory).Select(Path.GetFileName),
                Is.EquivalentTo(new[] { "pack.json", "pack.sha256" }));
            var bytes = File.ReadAllBytes(Path.Combine(directory, "pack.json"));
            Assert.That(bytes.Length, Is.InRange(1, 65536));
            Assert.That(bytes[^1], Is.EqualTo((byte)'\n'));
            Assert.That(bytes.Count(b => b == '\n' || b == '\r'), Is.EqualTo(1));
            string digest = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            Assert.That(File.ReadAllBytes(Path.Combine(directory, "pack.sha256")),
                Is.EqualTo(Encoding.ASCII.GetBytes(digest + "\n")));

            var source = JsonNode.Parse(File.ReadAllBytes(Path.Combine(Samples(), "author", id + ".json"))).AsObject();
            Assert.That((string)source["id"], Is.EqualTo(id));
            Assert.That((int)source["version"], Is.EqualTo(1));
            Assert.That(source["dependencies"].AsArray(), Is.Empty);
            Assert.That((int)source["sourceVersion"], Is.EqualTo(1));
            Assert.That((string)source["origin"], Is.EqualTo("original"));
            Assert.That((int)source["units"]["ticksPerSecond"], Is.EqualTo(UnitStats.TicksPerSecond));
            Assert.That((int)source["units"]["distancePerTile"], Is.EqualTo(MapPosition.Scale));
            Assert.That((int)source["units"]["normalSpeed"], Is.EqualTo(UnitStats.NormalSpeed));
            Assert.That((string)source["units"]["speed"], Is.EqualTo("relativeToTravelTicks"));
            Assert.That((string)source["units"]["interval"], Is.EqualTo("startToStart"));

            // The namespace is added exactly once. Names, stats, prices and order survive unchanged.
            foreach (var field in new[] { "sourceVersion", "origin", "purpose", "units" })
                source.Remove(field);
            source["formatVersion"] = 1;
            foreach (var row in source["defenders"].AsArray().Concat(source["enemies"].AsArray()))
            {
                row["id"] = id + ":" + (string)row["key"];
                row.AsObject().Remove("key");
                if (row["group"] == null) continue;
                row["groupId"] = id + ":" + (string)row["group"];
                row.AsObject().Remove("group");
            }
            Assert.That(JsonNode.DeepEquals(source, JsonNode.Parse(bytes)), Is.True);
        }

        [Test]
        public void JettyOffersOneContactAndOneRangedDefender()
        {
            Assert.That(Units("jetty", "enemies"), Is.Empty);
            var defenders = Units("jetty", "defenders");
            Assert.That(defenders.Select(d => (string)d["id"]), Is.EqualTo(new[] { "jetty:guard", "jetty:lamp" }));
            Assert.That(defenders.Select(d => (string)d["role"]), Is.EqualTo(new[] { "duelist", "tower" }));
            foreach (var row in defenders)
            {
                var stats = Stats(row);
                Assert.That(stats.CanAttack && !stats.IsAir && stats.MoveSpeed == 0, Is.True);
                Assert.That((int)row["price"], Is.InRange(1, StageRules.MaxInitialBalance));
                Assert.That((int)row["holdTicks"], Is.Zero);
            }
            Assert.That(Stats(defenders[0]).AttackRange, Is.Zero);
            Assert.That(Stats(defenders[1]).AttackRange, Is.Positive);
        }

        [Test]
        public void ShoalGroupsTwoDistinctGroundVariants()
        {
            Assert.That(Units("shoal", "defenders"), Is.Empty);
            var enemies = Units("shoal", "enemies");
            Assert.That(enemies.Select(e => (string)e["id"]), Is.EqualTo(new[] { "shoal:guard", "shoal:iron" }));
            Assert.That(enemies.Select(e => (string)e["groupId"]), Is.All.EqualTo("shoal:skiff"));
            var light = Stats(enemies[0]);
            var heavy = Stats(enemies[1]);
            Assert.That(light.IsAir || heavy.IsAir, Is.False);
            Assert.That(heavy.MaxHealth, Is.GreaterThan(light.MaxHealth));
            Assert.That(heavy.MoveSpeed, Is.Positive.And.LessThan(light.MoveSpeed));
        }
    }
}
