using System;
using System.IO;
using System.Linq;
using Hxls.Content;
using Hxls.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hxls.Tests
{
    public sealed class Step47PackHostTests
    {
        private string profile;
        private string Samples => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "content", "step47"));
        private DraftLibrary Restart() => new DraftLibrary(profile, Path.Combine(profile, "game"));

        [SetUp]
        public void SetUp()
        {
            profile = Path.Combine(Application.temporaryCachePath, "hx-packs-" + Guid.NewGuid().ToString("N"));
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(profile)) Directory.Delete(profile, true);
        }

        private string Install(string pack, string directory)
        {
            string target = Path.Combine(profile, "Packs", directory);
            Directory.CreateDirectory(target);
            foreach (string file in new[] { "pack.json", "pack.sha256" })
                File.Copy(Path.Combine(Samples, "packs", pack, file), Path.Combine(target, file));
            return target;
        }

        [Test]
        public void MissingProviderBlocksPlayAndOverwriteUntilAnExactRestart()
        {
            var empty = Restart();
            Assert.IsFalse(Directory.Exists(empty.PackFolder));
            empty.EnsurePackFolder();
            string a = Install("jetty", "A");
            Install("shoal", "B");
            Assert.AreSame(UnitCatalog.BuiltIn, empty.Packs.Catalog);
            var active = Restart();
            var map = StageDraft.Parse(File.ReadAllText(Path.Combine(Samples, "maps", "jetty-shoal.json")), active.Packs.Catalog);
            var saved = active.Save(map.CopyAs(DraftLibrary.NewId()), null);
            var path = Path.Combine(active.Folder, saved.Name);
            var bytes = File.ReadAllBytes(path);
            var edit = new DraftEditor(saved.Draft.CopyAs(DraftLibrary.NewId()));
            Assert.AreEqual(StageRuleIssue.None, edit.SetRules(400, StageRules.Default.DefenderIds));
            var other = active.Save(edit.Current, null);

            string offline = Path.Combine(profile, "off");
            Directory.Move(a, offline);
            Assert.AreSame(active.Packs.Catalog, active.Read(saved.Name).Draft.Catalog);
            var partial = Restart();
            Assert.IsFalse(partial.TryRead(saved.Name, out var invalid, out var error));
            Assert.IsNull(invalid);
            Assert.AreEqual(DraftProblemCode.MissingPack, error.Code);
            string message = ProblemText.FileMessage(saved.Name, error);
            foreach (string key in new[] { "requires[0]", "jetty", "v1" }) StringAssert.Contains(key, message);
            StringAssert.DoesNotContain(profile, message);
            Assert.Throws<InvalidDataException>(() => partial.Save(saved.Draft, saved));
            var independent = new Stage(partial.Read(other.Name).Draft);
            Assert.AreEqual("shoal", independent.RequiredPackages.Single().Id);

            Directory.Move(offline, Path.Combine(profile, "Packs", "restored"));
            Assert.IsFalse(partial.TryRead(saved.Name, out _, out _));
            var restored = Restart().Read(saved.Name);
            Assert.AreEqual(saved.Draft.Id, restored.Draft.Id);
            Assert.AreEqual(saved.Draft.ToJson(), restored.Draft.ToJson());
            Assert.AreEqual(2, new Stage(restored.Draft).RequiredPackages.Count);
            CollectionAssert.AreEqual(bytes, File.ReadAllBytes(path));
        }

        [Test]
        public void PackStatusListsUsableVersionsAndIsolatedFoldersAsPlainText()
        {
            Install("jetty", "dock");
            string damaged = Install("shoal", "boat");
            File.AppendAllText(Path.Combine(damaged, "pack.json"), " ");
            var library = Restart();
            var root = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/_Project/UI/Hud.uxml").CloneTree().Q("studio");
            var dialogs = new StudioDialogs(root, library);
            dialogs.ShowPacks();
            var label = root.Q<Label>("pack-jetty");
            StringAssert.Contains("v1", label.text);
            StringAssert.Contains(library.Packs.Catalog.Packages.Single().Sha256.Substring(0, 12), label.text);
            var error = root.Q("pack-list").Q<Label>(className: "file-error");
            Assert.IsFalse(error.enableRichText);
            Assert.IsFalse(error.parseEscapeSequences);
            StringAssert.Contains("boat", error.text);
            StringAssert.Contains("digest-mismatch", error.text);
            StringAssert.DoesNotContain(profile, error.text);
            Assert.IsNotNull(root.Q<Button>("packs-folder"));
            dialogs.Close();
            Assert.IsFalse(dialogs.Visible);
        }
    }
}
