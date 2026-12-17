using System;
using System.IO;
using System.Linq;
using Hxls.Content;
using Hxls.Player;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed class DraftLibraryTests
    {
        private string root;
        private DraftLibrary library;
        private StageDraft draft;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), "hx-test-" + Guid.NewGuid().ToString("N"));
            library = new DraftLibrary(root, Path.Combine(root, "game"));
            draft = new StageDraft(DraftLibrary.NewId(), "河畔 / A:1", 9, 6);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }

        [Test]
        public void RoadDraftLoadsItsIndependentWaypointsAndGroups()
        {
            var json = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.TextAsset>(Hxls.Editor.ProjectBuild.TwinwakeAsset).text;
            var template = StageDraft.Parse(json);
            var editor = new DraftEditor(template.CopyAs(DraftLibrary.NewId()));
            editor.BeginMove(editor.Current.Network.Sites[0].Point);
            Assert.AreEqual(RouteIssue.None, editor.MoveTo(706, 474, false));
            editor.EndStroke();
            var file = library.Save(editor.Current, null);
            editor.GroupSettings("Edited", 1, 1, 2, 28, 19, 10, 3);
            library.Save(editor.Current, file);
            var reopened = library.Read(file.Name).Draft;
            Assert.AreEqual(editor.Current.ToJson(), reopened.ToJson());
            Assert.AreEqual(706, reopened.Network.Points[reopened.Network.Sites[0].Point].Position.X);
            Assert.AreEqual(675, template.Network.Points[template.Network.Sites[0].Point].Position.X);
            Assert.AreEqual(9, reopened.UnitCount);
        }

        [Test]
        public void SaveReopenAndReplaceAnIncompleteMap()
        {
            var first = library.Save(draft, null);
            Assert.IsTrue(first.Owned);
            var name = library.Files().Single().Name;
            Assert.AreEqual(first.Name, name);
            var reopened = library.Read(name);
            Assert.AreEqual(draft.Title, reopened.Draft.Title);
            Assert.IsFalse(reopened.Draft.IsPlayable);
            var next = library.Save(draft.WithRoute(new[] { 0, 1, 10 }), reopened);
            Assert.AreEqual(next.Source, library.Read(name).Source);
            Assert.IsTrue(Stage.Parse(next.Source).Route.SequenceEqual(new[] { 0, 1, 10 }));
            Assert.AreEqual(1, Directory.GetFiles(library.Folder).Length);
        }

        [Test]
        public void RefuseStaleWritesAndKeepImportsAndOriginalsSafe()
        {
            var file = library.Save(draft, null);
            var changed = library.Save(draft.WithRoute(new[] { 1, 2 }), file);
            Assert.Throws<DraftConflictException>(() => library.Save(draft, file));
            Assert.Throws<DraftConflictException>(() => library.Save(draft, null));
            Assert.AreEqual(changed.Source, library.Read(file.Name).Source);
            File.WriteAllText(Path.Combine(library.Folder, "import.json"), file.Source);
            var imported = library.Read("import.json");
            Assert.IsFalse(imported.Owned);
            Assert.Throws<InvalidDataException>(() => library.Save(draft, imported));
            Assert.Throws<InvalidDataException>(() => library.Save(draft.CopyAs("base:tideway"), null));
            Assert.AreEqual(2, Directory.GetFiles(library.Folder).Length);
        }

        [Test]
        public void RejectInvalidLocationAndBrokenFiles()
        {
            var bad = new DraftLibrary(Path.Combine(root, "game", "saves"), Path.Combine(root, "game"));
            Assert.Throws<UnauthorizedAccessException>(() => bad.Save(draft, null));
            Assert.IsFalse(Directory.Exists(bad.Folder));
            Assert.Throws<InvalidDataException>(() => library.Read("../other.json"));
            library.EnsureFolder();
            var path = Path.Combine(library.Folder, "broken.json");
            File.WriteAllText(path, "{");
            Assert.Throws<InvalidDataException>(() => library.Read("broken.json"));
            File.WriteAllBytes(path, new byte[65537]);
            Assert.Throws<InvalidDataException>(() => library.Read("broken.json"));
        }
    }
}
