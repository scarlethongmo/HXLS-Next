using System;
using System.IO;
using System.Linq;
using System.Text;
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
        public void CurvedFlightsSurviveSaveWithoutChangingTheRunningStage()
        {
            var json = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.TextAsset>(
                Hxls.Editor.ProjectBuild.SkyreachAsset).text;
            var edit = new DraftEditor(StageDraft.Parse(json).CopyAs(DraftLibrary.NewId()));
            var prior = new Stage(edit.Current);
            var file = library.Save(edit.Current, null);
            var bends = new[] { new MapPosition(425, 125), new MapPosition(950, 220) };
            Assert.AreEqual(PlanIssue.None, edit.ReplaceAirRoute(1, "Gull", 0, bends));
            library.Save(edit.Current, file);
            var current = new Stage(library.Read(file.Name).Draft).Network;
            CollectionAssert.AreEqual(bends, current.Routes[1].Air.Controls);
            Assert.AreEqual(1, prior.Network.Routes[1].Air.Controls.Count);
            Assert.AreEqual(0, current.StopsOn(1).Count);
            Assert.AreEqual(SpawnPattern.Pairs, current.Waves[1].Groups[0].Pattern);
        }

        [Test]
        public void ScatterAndPairsSurviveEditingSavingAndReopening()
        {
            var json = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.TextAsset>(
                Hxls.Editor.ProjectBuild.BreakwaterAsset).text;
            var editor = new DraftEditor(StageDraft.Parse(json).CopyAs(DraftLibrary.NewId()));
            var file = library.Save(editor.Current, null);
            Assert.AreEqual(PlanIssue.None, editor.SetScatterSeed(0, 3, 73));
            Assert.AreEqual(PlanIssue.None, editor.SetGroup(0, 3, 0, 25, 30, 620));
            Assert.AreEqual(PlanIssue.None, editor.ApplyPreset(0, 0, SpawnPattern.Pairs));
            library.Save(editor.Current, file);
            var reopened = library.Read(file.Name);
            Assert.IsTrue(reopened.Owned);
            Assert.AreEqual(editor.Current.ToJson(), reopened.Draft.ToJson());
            var wave = new Stage(reopened.Draft).Network.Waves.Single();
            Assert.AreEqual(42, wave.Count);
            Assert.AreEqual(73, wave.Groups[3].Seed);
            Assert.AreEqual(SpawnPattern.Pairs, wave.Groups[0].Pattern);
            CollectionAssert.AreEqual(editor.Current.Plan.Waves[0].Departures, wave.Departures);
        }

        [TestCase(Hxls.Editor.ProjectBuild.BellportAsset)]
        [TestCase(Hxls.Editor.ProjectBuild.PrismAsset)]
        [TestCase(Hxls.Editor.ProjectBuild.TwinwakeAsset)]
        public void PlansSurviveSavingAndReopeningInTheDraftLibrary(string path)
        {
            var json = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.TextAsset>(path).text;
            var original = StageDraft.Parse(json);
            var editor = new DraftEditor(original.CopyAs(DraftLibrary.NewId()));
            var file = library.Save(editor.Current, null);
            Assert.AreEqual(PlanIssue.None, editor.RenameRoute(1, "Named route"));
            Assert.AreEqual(PlanIssue.None, editor.AddWave(1));
            Assert.AreEqual(PlanIssue.None, editor.MoveWave(editor.Current.Plan.Waves.Count - 1, 0));
            Assert.AreEqual(PlanIssue.None, editor.SetGroup(0, 0, 1, 3, 80, 15));
            library.Save(editor.Current, file);
            var reopened = library.Read(file.Name);
            Assert.IsTrue(reopened.Owned);
            Assert.AreEqual(editor.Current.ToJson(), reopened.Draft.ToJson());
            var plan = new Stage(reopened.Draft).Network.Plan;
            var group = plan.Waves[0].Groups.Single();
            Assert.AreEqual("Named route", plan.Routes[group.Route].Name);
            Assert.AreEqual(175, group.LastSpawn);
            Assert.AreEqual(original.Plan.Waves.Count + 1, plan.Waves.Count);
            Assert.AreEqual(original.Sketch?.AutomaticSites, reopened.Draft.Sketch?.AutomaticSites);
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
        public void RoadSketchSavesWithoutCoreAndBuildsAPreviewWhenReopened()
        {
            var source = StageDraft.BlankRoads(DraftLibrary.NewId(), "路网", 8, 6);
            var e = new DraftEditor(source);
            Assert.AreEqual(RouteIssue.None, e.PlacePoint(PointKind.Entrance, 59, 120, false, out int start));
            Assert.AreEqual(RouteIssue.None, e.PlacePoint(PointKind.Waypoint, 415, 246, true, out int mid, start));
            var file = library.Save(e.Current, null);
            var fresh = library.Read(file.Name);
            Assert.AreEqual(SketchIssue.MissingCore, fresh.Draft.Sketch.Issue);
            Assert.Throws<InvalidDataException>(() => Stage.Parse(fresh.Source));
            var edit = new DraftEditor(fresh.Draft);
            Assert.AreEqual(RouteIssue.None, edit.PlacePoint(PointKind.Core, 749, 250, false, out int end, mid));
            var ready = library.Save(edit.Current, fresh);
            var preview = Stage.Parse(ready.Source).Network;
            CollectionAssert.AreEqual(new[] { start, mid, end }, preview.Routes.Single().Nodes);
            Assert.AreEqual(3, library.Read(file.Name).Draft.Sketch.Points.Count);
            Assert.AreEqual(450, preview.Points[mid].Position.X);
            Assert.AreEqual(59, preview.Points[start].Position.X);
            Assert.Throws<DraftConflictException>(() => library.Save(source, fresh));
        }

        [Test]
        public void OpeningVersionTwoIsReadOnlyAndFirstSaveKeepsTheOldBytes()
        {
            string id = DraftLibrary.NewId();
            string old = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.TextAsset>(
                Hxls.Editor.ProjectBuild.TidegateAsset).text.Replace("examples:tidegate", id)
                .Replace("\"formatVersion\": 3", "\"formatVersion\": 2")
                .Replace("\"ground\"", "\"block\", \"holdTicks\": 75")
                .Replace("\"platform\"", "\"platform\", \"range\": 224");
            Directory.CreateDirectory(library.Folder);
            string name = DraftLibrary.FileName(id);
            string path = Path.Combine(library.Folder, name);
            File.WriteAllText(path, old);
            var bytes = File.ReadAllBytes(path);
            var handle = library.Read(name);
            Assert.IsTrue(handle.LegacySites);
            CollectionAssert.AreEqual(bytes, File.ReadAllBytes(path));
            Assert.IsEmpty(Directory.GetFiles(library.Folder, "*.bak"));
            var upgraded = library.Save(handle.Draft, handle);
            Assert.IsFalse(upgraded.LegacySites);
            StringAssert.DoesNotContain("holdTicks", upgraded.Source);
            library.Save(upgraded.Draft, upgraded);
            var backups = Directory.GetFiles(library.Folder, "*.v2.bak");
            Assert.AreEqual(1, backups.Length);
            CollectionAssert.AreEqual(bytes, File.ReadAllBytes(backups[0]));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void LibraryPreservesManualSitesAndAnExplicitEmptyLayout(bool sketch)
        {
            var path = sketch ? Hxls.Editor.ProjectBuild.TidegateAsset : Hxls.Editor.ProjectBuild.TwinwakeAsset;
            var json = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.TextAsset>(path).text;
            var e = new DraftEditor(StageDraft.Parse(json).CopyAs(DraftLibrary.NewId()));
            e.BeginSiteMove(0);
            Assert.AreEqual(RouteIssue.None, e.MoveTo(sketch ? 550 : 805, sketch ? 250 : 450, false));
            e.EndStroke();
            var file = library.Save(e.Current, null);
            var restored = library.Read(file.Name);
            Assert.AreEqual(e.Current.ToJson(), restored.Draft.ToJson());
            var stage = Stage.Parse(restored.Source);
            Assert.AreEqual(e.Current.SitePosition(0), stage.Network.SitePosition(0));
            StringAssert.DoesNotContain("range", restored.Source);
            StringAssert.DoesNotContain("holdTicks", restored.Source);
            while (e.Current.Sites.Count > 0)
                Assert.AreEqual(RouteIssue.None, e.RemoveSite(0));
            library.Save(e.Current, restored);
            var empty = library.Read(file.Name);
            Assert.IsFalse(empty.Draft.IsPlayable);
            Assert.IsEmpty(empty.Draft.Sites);
            if (sketch) Assert.IsFalse(empty.Draft.Sketch.AutomaticSites);
            Assert.Throws<InvalidDataException>(() => Stage.Parse(empty.Source));
            // Both moves end inside a road, including the move off the Twinwake junction.
            var original = stage.Network.Sites[0];
            var position = stage.Network.SitePosition(0);
            Assert.IsTrue(original.OnRoad);
            Assert.AreEqual(RouteIssue.None, e.PlaceGroundOnRoad(original.Road, position.X, position.Y, false));
            Assert.AreEqual(position, e.Current.SitePosition(0));
            Assert.IsTrue(library.Save(e.Current, empty).Draft.IsPlayable);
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
        public void DraftLimitCountsUtf8BytesIncludingBomAndPreservesTheOriginal()
        {
            library.EnsureFolder();
            const string name = "import.json";
            string path = Path.Combine(library.Folder, name);
            var encoding = new UTF8Encoding(true, true);
            string source = draft.ToJson();
            source += new string(' ', 65536 - encoding.GetPreamble().Length - encoding.GetByteCount(source));
            File.WriteAllText(path, source, encoding);
            Assert.AreEqual(65536, new FileInfo(path).Length);
            var file = library.Read(name);
            Assert.AreEqual(source, file.Source);
            Assert.IsFalse(file.Draft.IsPlayable);
            Assert.AreEqual(draft.Title, file.Draft.Title);
            File.AppendAllText(path, " ");
            Assert.Throws<InvalidDataException>(() => library.Read(name));
            Assert.AreEqual(65537, new FileInfo(path).Length);
        }

        [Test]
        public void DraftDecodingRejectsUtf16AndInvalidUtf8BeforeParsing()
        {
            library.EnsureFolder();
            const string name = "bad.json";
            string path = Path.Combine(library.Folder, name);
            File.WriteAllText(path, draft.ToJson(), Encoding.Unicode);
            Assert.Throws<DecoderFallbackException>(() => library.Read(name));
            File.WriteAllBytes(path, new byte[] { 0xC3, 0x28 });
            Assert.Throws<DecoderFallbackException>(() => library.Read(name));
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
