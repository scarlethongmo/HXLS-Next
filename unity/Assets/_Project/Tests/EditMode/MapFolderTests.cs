using System;
using System.IO;
using System.Linq;
using Hxls.Content;
using Hxls.Player;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed class MapFolderTests
    {
        private string root;
        private DraftLibrary library;
        private MapFolders tree;

        [SetUp]
        public void Setup()
        {
            root = Path.Combine(Path.GetTempPath(), "hx-folders-" + Guid.NewGuid().ToString("N"));
            library = new DraftLibrary(root, Path.Combine(root, "game"));
            tree = new MapFolders(library);
        }

        [TearDown]
        public void Cleanup()
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }

        [Test]
        public void MoveWholeChapterWithoutTouchingFiles()
        {
            var map = library.Save(StageDraft.BlankRoads(DraftLibrary.NewId(), "湾", 11, 7), null);
            var a = tree.Create("", "一");
            var b = tree.Create("", "二");
            var c = tree.Create(a, "海");
            tree.Assign(map.Name, c);
            tree.Move(a, b, "序");
            tree = new MapFolders(library);
            Assert.AreEqual("二 / 序 / 海", tree.Breadcrumb(tree.Location(map.Name)));
            Assert.IsTrue(tree.Within(c, b));
            Assert.AreEqual(map.Source, library.Read(map.Name).Source);
            Assert.AreEqual(map.Name, library.Files().Single().Name);
            Assert.Throws<InvalidDataException>(() => tree.Remove(c));
            Assert.Throws<InvalidDataException>(() => tree.Remove(b));
            tree.Assign(map.Name, "");
            tree.Remove(c);
            Assert.AreEqual("", new MapFolders(library).Location(map.Name));
        }

        [Test]
        public void EdgeDropsRespectSiblingsAndPersist()
        {
            var a = tree.Create("", "A");
            var b = tree.Create("", "B");
            var c = tree.Create(b, "C");
            tree.Move(c, "", "C", a);
            CollectionAssert.AreEqual(new[] { c, a, b }, tree.Children("").Select(n => n.Id));
            tree.Move(c, "", "C", b, true);
            CollectionAssert.AreEqual(new[] { a, b, c }, new MapFolders(library).Children("").Select(n => n.Id));
        }

        [Test]
        public void InvalidMovesRollBack()
        {
            var a = tree.Create("", "A");
            var b = tree.Create(a, "B");
            Assert.Throws<InvalidDataException>(() => tree.Move(a, b, "A"));
            Assert.Throws<InvalidDataException>(() => tree.Move(b, b, "B"));
            Assert.Throws<InvalidDataException>(() => tree.Create(a, " b "));
            Assert.Throws<InvalidDataException>(() => tree.Create("", "../B"));
            Assert.Throws<InvalidDataException>(() => tree.Create("", "  "));
            Assert.Throws<InvalidDataException>(() => tree.Move(a, "", "A", b));
            Assert.AreEqual("A / B", tree.Breadcrumb(b));
            Assert.AreEqual("A / B", new MapFolders(library).Breadcrumb(b));
        }

        [Test]
        public void TimestampIsAnOrdinaryFolderName()
        {
            const string name = "2026-01-02T12:23:45Z";
            var id = tree.Create("", name);
            Assert.AreEqual(name, new MapFolders(library).Find(id).Name);
        }

        [Test]
        public void ChangedOrCorruptIndexIsPreserved()
        {
            var stale = new MapFolders(library);
            var id = tree.Create("", "First");
            Assert.Throws<DraftConflictException>(() => stale.Create("", "Old"));
            Assert.AreEqual("First", new MapFolders(library).Breadcrumb(id));
            string index = Path.Combine(library.Folder, MapFolders.IndexName);
            File.WriteAllText(index, "{broken");
            Assert.Throws<InvalidDataException>(() => new MapFolders(library));
            Assert.Throws<DraftConflictException>(() => tree.Remove(id));
            Assert.AreEqual("{broken", File.ReadAllText(index));
        }
    }
}
