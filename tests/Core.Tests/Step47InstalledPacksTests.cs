using System;
using System.IO;
using System.Linq;
using Hxls.Content;
using Hxls.Packs;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed class Step47InstalledPacksTests
    {
        [Test]
        public void RealPackagesAreIndependentAndEachStartupOwnsItsSnapshot()
        {
            var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
            while (root != null && !File.Exists(Path.Combine(root.FullName, "HxlsNext.sln")))
                root = root.Parent;
            Assert.That(root, Is.Not.Null);
            var folder = Path.Combine(TestContext.CurrentContext.WorkDirectory, "packs-" + Guid.NewGuid().ToString("N"));
            string Install(string id, string name)
            {
                string to = Path.Combine(folder, name);
                Directory.CreateDirectory(to);
                foreach (var file in new[] { "pack.json", "pack.sha256" })
                    File.Copy(Path.Combine(root.FullName, "content", "step47", "packs", id, file), Path.Combine(to, file));
                return to;
            }

            UnitCatalog Open(params string[] ids)
            {
                var installed = new InstalledPacks(folder);
                Assert.That(installed.Issues, Is.Empty);
                Assert.That(installed.Catalog.Packages.Select(p => p.Id), Is.EqualTo(ids));
                return installed.Catalog;
            }

            Assert.That(Open(), Is.SameAs(UnitCatalog.BuiltIn));
            Directory.CreateDirectory(folder);
            try
            {
                var a = Install("jetty", "second");
                var first = Open("jetty");
                Assert.That(first.TryGetEnemy("shoal:guard", out _), Is.False);
                var b = Install("shoal", "first");
                var both = Open("jetty", "shoal");
                Assert.That(both.TryGetDefender("jetty:guard", out var guard), Is.True);
                Assert.That(both.TryGetDefender("base:guard", out var original), Is.True);
                Assert.That(guard, Is.Not.SameAs(original));
                Assert.That(StageRules.Default.DefenderIds, Is.EqualTo(UnitCatalog.BuiltIn.Defenders.Select(u => u.Id)));
                Assert.That(both.TryGetEnemy("shoal:guard", out var light), Is.True);
                Assert.That(both.TryGetEnemy("shoal:iron", out var heavy), Is.True);
                Assert.That(heavy.GroupId, Is.EqualTo(light.GroupId));
                Assert.That(heavy.Stats.MaxHealth, Is.GreaterThan(light.Stats.MaxHealth));

                var offline = Path.Combine(folder, ".offline");
                Directory.Move(a, offline);
                Assert.That(Open("shoal").TryGetDefender(guard.Id, out _), Is.False);
                Assert.That(both.TryGetDefender(guard.Id, out var cached), Is.True);
                Assert.That(cached, Is.SameAs(guard));
                Directory.Move(offline, Path.Combine(folder, "restored"));
                var restored = Open("jetty", "shoal");
                Assert.That(restored.Packages.Select(p => p.Sha256), Is.EqualTo(both.Packages.Select(p => p.Sha256)));

                File.AppendAllText(Path.Combine(b, "pack.json"), " ");
                var broken = new InstalledPacks(folder);
                Assert.That(broken.Issues.Single().Code, Is.EqualTo("digest-mismatch"));
                Assert.That(broken.Catalog.Packages.Single().Id, Is.EqualTo("jetty"));
                Install("jetty", "duplicate");
                var conflicts = new InstalledPacks(folder);
                Assert.That(conflicts.Issues.Count(i => i.Code == "DuplicatePackage" && i.FieldPath == "id"), Is.EqualTo(2));
                Assert.That(conflicts.Catalog, Is.SameAs(UnitCatalog.BuiltIn));
            }
            finally { Directory.Delete(folder, true); }
        }
    }
}
