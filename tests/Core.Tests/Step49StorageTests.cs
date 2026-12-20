using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Hxls.Content;
using Hxls.Player;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed class Step49StorageTests
    {
        private string profile;

        private DraftLibrary Open(string bundled = null) =>
            new DraftLibrary(profile, Path.Combine(profile, "game"), bundled);

        [SetUp]
        public void SetUp() => profile = Path.Combine(TestContext.CurrentContext.WorkDirectory,
            "profile-" + Guid.NewGuid().ToString("N"));

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(profile)) Directory.Delete(profile, true);
        }

        [Test]
        public void IncompleteDraftAndFolderSurviveRestartAndOnlyAnOpenRevisionCanReplaceIt()
        {
            var library = Open();
            var first = library.Save(new StageDraft(DraftLibrary.NewId(), "Harbor", 9, 6), null);
            var folders = new MapFolders(library);
            var folder = folders.Create("", "Maps");
            folders.Assign(first.Name, folder);

            var reopened = Open();
            Assert.That(new MapFolders(reopened).Location(first.Name), Is.EqualTo(folder));
            var cache = new CatalogCache();
            Assert.That(cache.TryRead(reopened, first.Name, out var preview, out _), Is.True);
            Assert.That(preview.Owned, Is.True);
            Assert.That(preview.Draft.IsPlayable, Is.False);
            Assert.Throws<InvalidDataException>(() => new Stage(preview.Draft));
            var editor = new DraftEditor(preview.Draft);
            editor.BeginStroke(0);
            editor.DragTo(1);
            editor.EndStroke();
            Assert.Throws<InvalidDataException>(() => reopened.Save(editor.Current, preview));
            Assert.That(reopened.Read(first.Name).Source, Is.EqualTo(first.Source));

            var original = reopened.Read(first.Name);
            var ready = reopened.Save(editor.Current, original);
            Assert.That(new Stage(Open().Read(first.Name).Draft).Route, Is.EqualTo(new[] { 0, 1 }));
            Assert.Throws<DraftConflictException>(() => library.Save(first.Draft, first));
            Assert.That(library.Read(first.Name).Source, Is.EqualTo(ready.Source));
            Assert.That(Directory.EnumerateFiles(library.Folder, "*.tmp"), Is.Empty);
        }

        [Test]
        public void IdenticalCopiesInDifferentProfilesCannotExchangeRevisionHandles()
        {
            var a = Open();
            var b = new DraftLibrary(Path.Combine(profile, "another"), Path.Combine(profile, "game"));
            var saved = a.Save(new StageDraft(DraftLibrary.NewId(), "Harbor", 9, 6), null);
            var copy = b.Save(saved.Draft, null);
            Assert.That(copy.Source, Is.EqualTo(saved.Source));
            var editor = new DraftEditor(saved.Draft);
            editor.BeginStroke(0);
            editor.DragTo(1);
            editor.EndStroke();
            Assert.Throws<InvalidDataException>(() => b.Save(editor.Current, saved));
            Assert.Throws<InvalidDataException>(() => b.Save(editor.Current, a.Read(saved.Name)));
            Assert.That(b.Read(copy.Name).Source, Is.EqualTo(copy.Source));
            var updated = Open().Save(editor.Current, saved);
            Assert.That(updated.Draft.IsPlayable, Is.True);
        }

        [Test]
        public void FolderConflictKeepsTheOriginalIndexAndTheLosingView()
        {
            var library = Open();
            var first = new MapFolders(library);
            var stale = new MapFolders(library);
            var kept = first.Create("", "Quay");
            Assert.Throws<DraftConflictException>(() => stale.Create("", "Pier"));
            Assert.That(stale.Ordered(), Is.Empty);
            Assert.That(new MapFolders(Open()).Ordered().Single().Id, Is.EqualTo(kept));
        }

        [Test]
        public void InstalledCopyAndConflictingCopyPreserveTheBundledMapRevision()
        {
            var assets = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory,
                "../../../../../examples/bundled"));
            var pack = File.ReadAllText(Path.Combine(assets, "inlet-pack.json"));
            var initial = Open(pack);
            var draft = StageDraft.Parse(File.ReadAllText(Path.Combine(assets, "inlet-map.json")),
                initial.Packs.Catalog);
            var saved = initial.Save(draft.CopyAs(DraftLibrary.NewId()), null);
            var cache = new CatalogCache();
            Assert.That(cache.TryRead(initial, saved.Name, out var first, out _), Is.True);
            Assert.That(cache.TryRead(Open(), saved.Name, out var missing, out var issue), Is.False);
            Assert.That((missing, issue.Code), Is.EqualTo(((DraftFile)null, DraftProblemCode.MissingPack)));

            string installed = Path.Combine(initial.PackFolder, "manual");
            Directory.CreateDirectory(installed);
            void Install(string json)
            {
                var bytes = Encoding.UTF8.GetBytes(json);
                File.WriteAllBytes(Path.Combine(installed, "pack.json"), bytes);
                File.WriteAllText(Path.Combine(installed, "pack.sha256"),
                    Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant());
            }

            Install(pack);
            var same = Open(pack);
            Assert.That(same.Packs.Issues, Is.Empty);
            Assert.That(same.Packs.Catalog.Packages.Single(), Is.SameAs(same.Packs.Bundled));
            Assert.That(cache.TryRead(same, saved.Name, out var second, out _), Is.True);
            Assert.That(second.Draft.Catalog, Is.SameAs(same.Packs.Catalog));
            Assert.That(second, Is.Not.SameAs(first));

            Install(pack + " ");
            var conflict = Open(pack);
            Assert.That(conflict.Packs.Issues.Single().Code, Is.EqualTo("BundledPackageConflict"));
            Assert.That(conflict.Packs.Catalog.Packages.Single().Sha256, Is.EqualTo(initial.Packs.Bundled.Sha256));
            var restored = conflict.Read(saved.Name);
            Assert.That(restored.Source, Is.EqualTo(saved.Source));
            Assert.That(new Stage(restored.Draft).RequiredPackages.Single().Sha256,
                Is.EqualTo(initial.Packs.Bundled.Sha256));
        }
    }
}
