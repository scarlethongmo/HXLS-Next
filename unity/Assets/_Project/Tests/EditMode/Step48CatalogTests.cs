using System;
using System.IO;
using System.Linq;
using Hxls.Content;
using Hxls.Editor;
using Hxls.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Hxls.Tests
{
    public sealed class Step48CatalogTests
    {
        private GameObject host;
        private PanelSettings panel;
        private VisualElement root;
        private StageStudio studio;
        private Hxls.Content.Stage trial;
        private string profile;
        private DraftLibrary library;
        private DraftLibrary Restart() => new DraftLibrary(profile, Path.Combine(profile, "game"));
        private static StageDraft Read(string path) => StageDraft.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(path).text);

        [SetUp]
        public void Setup()
        {
            profile = Path.Combine(Application.temporaryCachePath, "catalog-" + Guid.NewGuid().ToString("N"));
            library = Restart();
            library.EnsureFolder();
            trial = null;
        }

        [TearDown]
        public void Cleanup()
        {
            if (host != null) Object.DestroyImmediate(host);
            if (panel != null) Object.DestroyImmediate(panel);
            if (Directory.Exists(profile)) Directory.Delete(profile, true);
        }

        private void Open()
        {
            host = new GameObject("Catalog") { hideFlags = HideFlags.HideAndDontSave };
            host.SetActive(false);
            panel = Object.Instantiate(AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/_Project/UI/Panel.asset"));
            var document = host.AddComponent<UIDocument>();
            document.panelSettings = panel;
            document.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/_Project/UI/Hud.uxml");
            host.SetActive(true);
            root = document.rootVisualElement.Q("studio");
            studio = new StageStudio(root, Read(ProjectBuild.StageAsset), Read(ProjectBuild.TwinwakeAsset),
                Read(ProjectBuild.PrismAsset), library, () => { }, map => trial = map);
            studio.Show();
            Click("dir-all");
        }

        private void Click(string name)
        {
            var button = root.Q<Button>(name);
            Assert.IsNotNull(button, name);
            Assert.IsTrue(button.enabledInHierarchy, name);
            button.Focus();
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }

        private string Title => root.Q<Label>("home-title").text;
        private ScrollView Rows => root.Q<ScrollView>("home-list");
        private Button[] Cards => Rows.Query<Button>(className: "card").ToList().ToArray();

        [TestCase(10)]
        [TestCase(100)]
        [TestCase(300)]
        public void RefreshBuildsTheFirstPageBeforeTheRest(int count)
        {
            Open();
            string sample = AssetDatabase.LoadAssetAtPath<TextAsset>("Packages/com.hxls.examples/forkwatch.json").text;
            for (int i = 0; i < count; i++)
            {
                string key = "map-" + i.ToString("x32");
                File.WriteAllText(Path.Combine(library.Folder, key + ".json"),
                    sample.Replace("examples:forkwatch", "local:" + key));
            }
            // Observe actual control construction, excluding panel layout, paints and frame waits.
            // The assertions protect bounded work and ordering, not machine timing.
            foreach (string pass in new[] { "initial", "refresh" })
            {
                var elapsed = System.Diagnostics.Stopwatch.StartNew();
                Click("home-refresh");
                elapsed.Stop();
                int first = Cards.Length;
                double initial = elapsed.Elapsed.TotalMilliseconds;
                Assert.That(first, Is.InRange(1, count));
                if (count == 10) Assert.AreEqual(count, first);
                else Assert.Less(first, count);
                Assert.IsTrue(root.Q("home-play").enabledSelf);
                elapsed.Start();
                for (int i = 0; i < count; i++) studio.LoadCatalogBatch();
                elapsed.Stop();
                Assert.AreEqual(count, Cards.Length);
                TestContext.WriteLine($"Catalog rows={count} pass={pass} first={first} firstMs={initial:F2} allMs={elapsed.Elapsed.TotalMilliseconds:F2}");
            }
        }

        [Test]
        public void LargeDirectoryKeepsOrderAndSelectionAndCancelsOldRows()
        {
            const int count = 32;
            var sample = Read(ProjectBuild.PrismAsset);
            var start = DateTime.UtcNow.AddDays(-1);
            for (int i = 0; i < count; i++)
            {
                var file = library.Save(sample.CopyAs(DraftLibrary.NewId(), "Map " + i), null);
                File.SetLastWriteTimeUtc(Path.Combine(library.Folder, file.Name), start.AddMinutes(-i));
            }
            Open();
            Assert.AreEqual(count, Rows.contentContainer.childCount);
            Assert.That(Cards.Length, Is.InRange(2, count - 1));
            Assert.AreEqual("Map 0", Title);
            Click("map-card-1");
            for (int i = 0; i < count; i++) studio.LoadCatalogBatch();
            Assert.AreEqual("Map 1", Title);
            CollectionAssert.AreEqual(Enumerable.Range(0, count).Select(i => "map-card-" + i), Cards.Select(b => b.name));
            Click("map-card-31");
            Click("home-refresh");
            Assert.AreEqual("Map 31", Title);
            Assert.IsTrue(root.Q("map-card-31").ClassListContains("chosen"));
            Assert.Less(Cards.Length, count);
            Click("map-card-0");
            studio.LoadCatalogBatch();
            Assert.AreEqual("Map 0", Title);
            Click("dir-samples");
            var samples = Cards;
            studio.LoadCatalogBatch();
            CollectionAssert.AreEqual(samples, Cards);
            Click("dir-all");
            var before = Cards;
            Click("home-exit");
            studio.LoadCatalogBatch();
            CollectionAssert.AreEqual(before, Cards);
            Assert.IsFalse(studio.Visible);
        }

        [Test]
        public void TrialAndEditorCancelPendingRowsAndReturnToTheOffscreenSelection()
        {
            const int count = 18;
            var sample = Read(ProjectBuild.PrismAsset);
            var start = DateTime.UtcNow.AddDays(-1);
            for (int i = 0; i < count; i++)
            {
                var file = library.Save(sample.CopyAs(DraftLibrary.NewId(), "Map " + i), null);
                File.SetLastWriteTimeUtc(Path.Combine(library.Folder, file.Name), start.AddMinutes(-i));
            }
            Open();
            for (int i = 0; i < count; i++) studio.LoadCatalogBatch();
            Click("map-card-17");
            Click("home-refresh");
            var beforeTrial = Cards;
            Assert.Less(beforeTrial.Length, count);
            Click("home-play");
            Assert.IsNotNull(trial);
            Assert.AreEqual("Map 17", trial.Title);
            Assert.IsTrue(studio.InCatalog);
            Assert.IsFalse(studio.Visible);
            studio.LoadCatalogBatch();
            CollectionAssert.AreEqual(beforeTrial, Cards);

            studio.Show();
            Assert.AreEqual("Map 17", Title);
            Assert.IsTrue(root.Q("map-card-17").ClassListContains("chosen"));
            var beforeEditor = Cards;
            Assert.Less(beforeEditor.Length, count);
            Click("home-edit");
            Assert.IsFalse(studio.InCatalog);
            Assert.AreEqual("Map 17", studio.Editor.Current.Title);
            studio.LoadCatalogBatch();
            CollectionAssert.AreEqual(beforeEditor, Cards);
            Click("exit");
            Assert.IsTrue(studio.InCatalog);
            Assert.AreEqual("Map 17", Title);
            Assert.IsTrue(root.Q("map-card-17").ClassListContains("chosen"));
        }

        [Test]
        public void ACardFromBeforeRefreshCannotReplaceTheCurrentExample()
        {
            Open();
            Click("dir-samples");
            var stale = root.Q<Button>("map-card-1");
            Click("home-refresh");
            Click("map-card-0");
            var title = Title;

            // Reattach the old control so a real navigation event can exercise its old callback.
            bool clicked = false;
            stale.clicked += () => clicked = true;
            stale.name = "stale-card";
            root.Add(stale);
            Click("stale-card");
            Assert.IsTrue(clicked);
            Assert.AreEqual(title, Title);
            Assert.IsTrue(root.Q("map-card-0").ClassListContains("chosen"));
            Click("home-play");
            Assert.IsNotNull(trial);
            Assert.AreEqual(Read(ProjectBuild.PrismAsset).Id, trial.Id);
        }

        [Test]
        public void UnreadableFirstPageFindsTheFirstGoodFileWithoutReordering()
        {
            var good = library.Save(Read(ProjectBuild.PrismAsset).CopyAs(DraftLibrary.NewId(), "Valid"), null);
            File.SetLastWriteTimeUtc(Path.Combine(library.Folder, good.Name), DateTime.UtcNow.AddDays(-1));
            for (int i = 0; i < 16; i++) File.WriteAllText(Path.Combine(library.Folder, i + ".json"), "{");
            Open();
            Assert.IsEmpty(Cards);
            for (int i = 0; i < 16; i++) studio.LoadCatalogBatch();
            Assert.AreEqual("Valid", Title);
            Assert.AreEqual("map-card-16", Cards.Single().name);
            Assert.AreEqual(16, Rows.Query<Label>(className: "file-error").ToList().Count);
            Click("home-play");
            Assert.IsNotNull(trial);
        }

        [Test]
        public void SameSizeAndTimestampDoesNotHideAChangeFromPlayEditOrSave()
        {
            var saved = library.Save(Read(ProjectBuild.PrismAsset).CopyAs(DraftLibrary.NewId(), "AAAA"), null);
            string path = Path.Combine(library.Folder, saved.Name);
            var stamp = File.GetLastWriteTimeUtc(path);
            void Replace(string title)
            {
                File.WriteAllText(path, saved.Source.Replace("AAAA", title));
                File.SetLastWriteTimeUtc(path, stamp);
            }
            Open();
            Assert.AreEqual("AAAA", Title);
            Replace("BBBB");
            Click("home-play");
            Assert.IsNull(trial);
            Assert.AreEqual("BBBB", Title);
            Replace("CCCC");
            Click("home-edit");
            Assert.AreEqual("CCCC", studio.Editor.Current.Title);
            Assert.Throws<DraftConflictException>(() => library.Save(saved.Draft, saved));
            Assert.AreEqual("CCCC", library.Read(saved.Name).Draft.Title);
        }

        [Test]
        public void CacheReusesOnlyMatchingTextAndPackSnapshot()
        {
            var cache = new CatalogCache();
            string samples = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "content", "step47"));
            const string name = "map.json";
            string path = Path.Combine(library.Folder, name);
            File.Copy(Path.Combine(samples, "maps", "jetty-shoal.json"), path);
            foreach (string pack in new[] { "jetty", "shoal" })
            {
                string destination = Path.Combine(library.PackFolder, pack);
                Directory.CreateDirectory(destination);
                foreach (string part in new[] { "pack.json", "pack.sha256" })
                    File.Copy(Path.Combine(samples, "packs", pack, part), Path.Combine(destination, part));
            }
            var active = Restart();
            Assert.IsTrue(cache.TryRead(active, name, out var first, out _));
            Assert.IsTrue(cache.TryRead(active, name, out var second, out _));
            Assert.AreSame(first, second);
            Assert.IsFalse(cache.TryRead(library, name, out _, out var issue));
            Assert.AreEqual(DraftProblemCode.MissingPack, issue.Code);
            Assert.IsTrue(cache.TryRead(active, name, out _, out _));
            File.WriteAllText(path, "{");
            Assert.IsFalse(cache.TryRead(active, name, out _, out _));
            File.WriteAllText(path, first.Source);
            Assert.IsTrue(cache.TryRead(active, name, out var repaired, out _));
            Assert.AreNotSame(first, repaired);
        }
    }
}
