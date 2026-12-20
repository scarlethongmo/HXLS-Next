using System;
using System.IO;
using Hxls.Content;
using Hxls.Player;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed class Step49DocumentTests
    {
        private string folder;
        private DraftLibrary library;
        private StudioDocument document;

        [SetUp]
        public void SetUp()
        {
            folder = Path.Combine(Path.GetTempPath(), "hx-document-" + Guid.NewGuid().ToString("N"));
            library = new DraftLibrary(folder, Path.Combine(folder, "game"));
            document = new StudioDocument(new StageDraft(DraftLibrary.NewId(), "Original", 9, 6));
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }

        private void Rename(string title)
        {
            var d = document.Current;
            document.Editor.Settings(title, d.WaveSize, d.SpawnInterval, d.TravelTicks, d.Health);
        }

        [Test]
        public void NewMapShowsPendingButOnlyEditsRequireConfirmation()
        {
            var start = document.Current;
            Assert.That(document.Pending, Is.True);
            Assert.That(document.Dirty, Is.False);
            Rename("Scratch");
            Assert.That(document.Dirty, Is.True);
            var restored = document.Discard();
            Assert.That(restored.Current, Is.SameAs(start));
            Assert.That(restored.FileName, Is.Null);
            Assert.That(restored.Dirty || restored.CanUndo || restored.CanRedo, Is.False);
        }

        [Test]
        public void SaveKeepsHistoryAndMovesTheCheckpointButReopenStartsClean()
        {
            Rename("First");
            Assert.That(document.Save(library), Is.SameAs(document));
            Assert.That(document.Pending, Is.False);
            var first = document.Current;
            document.Editor.Undo();
            Assert.That(document.Dirty, Is.True);
            document.Editor.Redo();
            Assert.That(document.Current, Is.SameAs(first));
            Assert.That(document.Dirty, Is.False);

            Rename("Second");
            document.Save(library);
            var second = document.Current;
            Rename("Temporary");
            document = document.Discard();
            Assert.That(document.Current, Is.SameAs(second));
            Assert.That(document.CanUndo || document.CanRedo || document.Pending, Is.False);
            Rename("Third");
            document.Save(library);
            var reopened = StudioDocument.Open(library.Read(document.FileName));
            Assert.That(reopened.Current.Title, Is.EqualTo("Third"));
            Assert.That(reopened.CanUndo || reopened.CanRedo || reopened.Pending, Is.False);
        }

        [Test]
        public void ExternalEditPreservesHistoryAndSaveAsStartsAnIndependentDocument()
        {
            document.Save(library);
            string path = Path.Combine(library.Folder, document.FileName);
            File.AppendAllText(path, " ");
            byte[] external = File.ReadAllBytes(path);
            Rename("Copy");
            var unsaved = document.Current;
            Assert.Throws<DraftConflictException>(() => document.Save(library));
            Assert.That(document.Current, Is.SameAs(unsaved));
            Assert.That(document.Dirty && document.CanUndo, Is.True);
            var copy = document.Save(library, copy: true);
            Assert.That(copy.Current.Id, Is.Not.EqualTo(unsaved.Id));
            Assert.That(copy.FileName, Is.Not.EqualTo(document.FileName));
            Assert.That(library.Read(copy.FileName).Draft.Title, Is.EqualTo("Copy"));
            Assert.That(copy.Pending || copy.CanUndo || copy.CanRedo, Is.False);
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(external));
            Assert.That(document.Current, Is.SameAs(unsaved));
            Assert.That(document.Dirty && document.CanUndo, Is.True);
        }

        [Test]
        public void ACompletedSiteDragIsOneUndoAndReturningToItsOriginAddsNone()
        {
            var draft = StageDraft.BlankRoads(DraftLibrary.NewId(), "Platform", 9, 6);
            var setup = new DraftEditor(draft);
            Assert.That(setup.PlacePlatform(150, 150, false), Is.EqualTo(RouteIssue.None));
            document = StudioDocument.Open(library.Save(setup.Current, null));
            var original = document.Current;
            var editor = document.Editor;
            editor.BeginSiteMove(0);
            Assert.That(editor.MoveTo(250, 150, false), Is.EqualTo(RouteIssue.None));
            Assert.That(editor.MoveTo(150, 150, false), Is.EqualTo(RouteIssue.None));
            editor.EndStroke();
            Assert.That(document.Current, Is.SameAs(original));
            Assert.That(document.CanUndo || document.Dirty, Is.False);

            editor.BeginSiteMove(0);
            Assert.That(editor.MoveTo(250, 150, false), Is.EqualTo(RouteIssue.None));
            Assert.That(editor.MoveTo(350, 150, false), Is.EqualTo(RouteIssue.None));
            editor.EndStroke();
            Assert.That(document.Current.SitePosition(0), Is.EqualTo(new MapPosition(350, 150)));
            editor.Undo();
            Assert.That(document.Current, Is.SameAs(original));
            Assert.That(document.CanUndo || document.Dirty, Is.False);
            Assert.That(document.CanRedo, Is.True);
        }

        [Test]
        public void ImportedFileOpensAsUnsavedCopyEvenIfItsMapIdIsLocallyValid()
        {
            library.EnsureFolder();
            string path = Path.Combine(library.Folder, "import.json");
            File.WriteAllText(path, document.Current.ToJson());
            var imported = StudioDocument.Open(library.Read("import.json"));
            Assert.That(imported.Current.Id, Is.Not.EqualTo(document.Current.Id));
            Assert.That(imported.FileName, Is.Null);
            Assert.That(imported.Pending, Is.True);
            imported.Save(library);
            Assert.That(imported.FileName, Is.Not.EqualTo("import.json"));
            Assert.That(File.ReadAllText(path), Is.EqualTo(document.Current.ToJson()));
        }
    }
}
