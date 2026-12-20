using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Hxls.Content;
using Hxls.Editor;
using Hxls.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hxls.Tests
{
    public sealed class Step46WorkbenchTests
    {
        private static readonly FieldInfo Chinese = typeof(PlayerText).GetField("chinese",
            BindingFlags.Static | BindingFlags.NonPublic);
        private bool original;
        private GameObject host;
        private PanelSettings panel;
        private RenderTexture texture;
        private VisualElement root;
        private readonly List<IReadOnlyList<TriggerRow>> batches = new List<IReadOnlyList<TriggerRow>>();
        private string rejection;
        private int cancels;

        [SetUp]
        public void Setup()
        {
            original = (bool)Chinese.GetValue(null);
            rejection = null;
            cancels = 0;
            batches.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            Chinese.SetValue(null, original);
            Object.DestroyImmediate(host);
            Object.DestroyImmediate(panel);
            Object.DestroyImmediate(texture);
        }

        private void Open(TriggerRow[] rows, int width = 960, bool chinese = false, StageDraft draft = null)
        {
            Chinese.SetValue(null, chinese);
            host = new GameObject("Triggers") { hideFlags = HideFlags.HideAndDontSave };
            panel = Object.Instantiate(AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/_Project/UI/Panel.asset"));
            texture = new RenderTexture(width, width * 5 / 8, 24);
            panel.targetTexture = texture;
            var document = host.AddComponent<UIDocument>();
            document.panelSettings = panel;
            document.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/_Project/UI/Hud.uxml");
            root = document.rootVisualElement;
            root.Clear();
            draft ??= StageDraft.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(ProjectBuild.QuayDrillAsset).text);
            new TriggerWorkbench(root, draft, rows, batch =>
            {
                batches.Add(batch);
                return rejection;
            }, () => cancels++);
            Layout();
            Assert.AreEqual(width, root.worldBound.width, 1);
            Assert.AreEqual(texture.height, root.worldBound.height, 1);
        }

        private void Layout()
        {
            root.panel.Pick(Vector2.zero);
            root.panel.Pick(Vector2.zero);
        }

        private T Find<T>(string name) where T : VisualElement => root.Q<T>("tw46-" + name);
        private Button Button(string name) => Find<Button>(name);
        private TextField Id => Find<TextField>("id");
        private TextField Note => Find<TextField>("text");
        private Toggle Highlight => Find<Toggle>("highlight");
        private static TriggerRow Rule(int i) => new TriggerRow { Id = "rule-" + i, Event = "Started", Text = "Go " + i };

        private VisualElement Reach(string name)
        {
            Layout();
            var target = Find<VisualElement>(name);
            Assert.IsNotNull(target, name);
            Assert.IsTrue(target.enabledInHierarchy, name);
            var scroll = target.GetFirstAncestorOfType<ScrollView>();
            if (scroll != null)
            {
                scroll.ScrollTo(target);
                Layout();
            }
            var bounds = target.worldBound;
            var viewport = (scroll?.contentViewport ?? root).worldBound;
            string detail = $"{name} {bounds} in {viewport}";
            Assert.Greater(bounds.width, 25, detail);
            Assert.Greater(bounds.height, 20, detail);
            Assert.IsTrue(root.worldBound.Contains(bounds.center), detail);
            Assert.IsTrue(viewport.Contains(bounds.min + Vector2.one), detail);
            Assert.IsTrue(viewport.Contains(bounds.max - Vector2.one), detail);
            var hit = root.panel.Pick(bounds.center);
            Assert.IsTrue(hit == target || target.Contains(hit), detail + " picked " + hit?.name);
            return target;
        }

        private void Tap(string name)
        {
            var target = Reach(name);
            var at = target.worldBound.center;
            Event Mouse(EventType type) => new Event { type = type, mousePosition = at, button = 0, clickCount = 1 };
            using (var move = PointerMoveEvent.GetPooled(Mouse(EventType.MouseMove))) target.SendEvent(move);
            using (var down = PointerDownEvent.GetPooled(Mouse(EventType.MouseDown))) target.SendEvent(down);
            using (var up = PointerUpEvent.GetPooled(Mouse(EventType.MouseUp))) target.SendEvent(up);
        }

        [TestCase(960, true)]
        [TestCase(960, false)]
        [TestCase(1440, true)]
        [TestCase(1440, false)]
        public void ReachAndApplyOrderedRules(int width, bool chinese)
        {
            var first = Rule(1);
            Open(new[] { first }, width, chinese);
            Assert.AreEqual(chinese ? "全部应用" : "Apply all", Button("apply").text);
            Reach("map");
            Reach("cancel");
            Tap("add");
            Reach("id");
            Assert.AreEqual("rule-2", Id.value);
            Id.value = "first-hit";
            foreach (string kind in new[] { "Started", "Income", "Spawned", "Blocked", "Deployed", "Hit" })
                Tap("event-" + kind);
            Tap("site-1");
            StringAssert.Contains("post", Find<Label>("condition").text);
            StringAssert.Contains("5.5", Find<Label>("location").text);
            Tap("any");
            Assert.IsFalse(Highlight.enabledInHierarchy);
            Tap("site-0");
            Reach("text");
            Note.value = " <b>守住</b> ";
            Assert.IsFalse(Find<Label>("preview").enableRichText);
            Reach("pause");
            Find<Toggle>("pause").value = true;
            Reach("highlight");
            Highlight.value = true;
            Tap("up");
            Assert.IsFalse(Button("up").enabledSelf);
            Tap("down");
            Tap("up");
            Tap("rule-1");
            Assert.AreEqual(first.Id, Id.value);
            Tap("rule-0");
            Assert.IsTrue(Highlight.value);
            Reach("delete");
            Tap("apply");
            var submitted = batches.Single();
            CollectionAssert.AreEqual(new[] { "first-hit", "rule-1" }, submitted.Select(row => row.Id));
            var hit = submitted[0];
            Assert.AreEqual("Hit", hit.Event);
            Assert.AreEqual("gate", hit.SiteId);
            Assert.AreEqual(" <b>守住</b> ", hit.Text);
            Assert.IsTrue(hit.Highlight && hit.Pause);
            Assert.AreNotSame(first, submitted[1]);
            Assert.AreEqual(0, cancels);
        }

        [Test]
        public void EventChangeDropsIncompatibleConditionsAndOnlyGroundCanBlock()
        {
            Open(new[] { Rule(1) });
            Assert.IsFalse(Button("site-0").enabledSelf);
            Tap("event-Deployed");
            Tap("site-1");
            Highlight.value = true;
            Tap("event-Blocked");
            Assert.IsFalse(Button("site-1").enabledSelf);
            Assert.IsFalse(Highlight.value);
            Tap("site-0");
            Highlight.value = true;
            Tap("apply");
            Assert.AreEqual("gate", batches.Single().Single().SiteId);
            Tap("event-Income");
            Tap("apply");
            Assert.IsNull(batches.Last().Single().SiteId);
            Assert.IsFalse(batches.Last().Single().Highlight);
        }

        [Test]
        public void CancelAfterEditsAndDeletionDoesNotTouchInput()
        {
            var first = Rule(1);
            Open(new[] { first });
            Note.value = "new";
            Id.value = "other";
            Tap("event-Hit");
            Tap("site-1");
            Highlight.value = true;
            Tap("add");
            Tap("up");
            Tap("delete");
            Tap("cancel");
            Assert.AreEqual(1, cancels);
            Assert.IsEmpty(batches);
            Assert.AreEqual("rule-1", first.Id);
            Assert.AreEqual("Go 1", first.Text);
            Assert.AreEqual("Started", first.Event);
            Assert.IsNull(first.SiteId);
            Assert.IsFalse(first.Highlight);
        }

        [Test]
        public void HostErrorRetainsBatchAndLocatesFieldUntilRetry()
        {
            Open(new[] { Rule(1), Rule(2) });
            Note.value = "keep";
            rejection = "triggers[1].text <b>rejected</b>";
            Tap("apply");
            var previous = batches.Single();
            Assert.AreEqual("rule-2", Id.value);
            Assert.IsTrue(Note.ClassListContains("tw46-error"));
            var error = Find<Label>("message");
            StringAssert.Contains(rejection, error.text);
            Assert.IsFalse(error.enableRichText);
            Note.value = "fixed";
            rejection = "Storage busy";
            Tap("apply");
            Assert.AreEqual(rejection, error.text);
            Assert.AreEqual("fixed", Note.value);
            Assert.AreEqual("Go 2", previous[1].Text);
            rejection = null;
            Tap("apply");
            Assert.AreEqual(3, batches.Count);
            CollectionAssert.AreEqual(new[] { "keep", "fixed" }, batches.Last().Select(row => row.Text));
            Assert.AreEqual(0, cancels);
        }

        [Test]
        public void ValidateWholeListAndCountUnicodeScalars()
        {
            Open(new[] { Rule(1), Rule(2) });
            Id.value = "rule-2";
            Tap("apply");
            Assert.IsTrue(Id.ClassListContains("tw46-error"));
            Assert.AreEqual("Go 2", Note.value);
            foreach (string invalid in new[] { "", "Bad", "4", "a.b", new string('a', 33) })
            {
                Id.value = invalid;
                Tap("apply");
                Assert.IsTrue(Id.ClassListContains("tw46-error"));
            }
            Id.value = "a_" + new string('b', 30);
            string limit = string.Concat(Enumerable.Repeat("\U0001F331", 64));
            foreach (string invalid in new[] { "", "   ", "a\u0001b", limit + "x" })
            {
                Note.value = invalid;
                Tap("apply");
                Assert.IsTrue(Note.ClassListContains("tw46-error"));
            }
            Assert.IsEmpty(batches);
            Note.value = limit;
            Tap("apply");
            Assert.AreEqual(limit, batches.Single()[1].Text);
        }

        [Test]
        public void OversizedInputRequiresExplicitRemovalBeforeApply()
        {
            Open(Enumerable.Range(1, 17).Select(Rule).ToArray());
            Tap("apply");
            Assert.IsEmpty(batches);
            Assert.AreEqual("rule-17", Id.value);
            StringAssert.Contains("16", Find<Label>("message").text);
            Tap("delete");
            Tap("apply");
            Assert.AreEqual(16, batches.Single().Count);
            Assert.AreEqual("rule-16", batches.Single().Last().Id);
        }

        [Test]
        public void FullListScrollsAndEmptyListCanBeApplied()
        {
            Open(Enumerable.Range(1, 16).Select(Rule).ToArray());
            Assert.IsFalse(Button("add").enabledSelf);
            Tap("rule-15");
            Assert.AreEqual("rule-16", Id.value);
            Tap("delete");
            Assert.IsTrue(Button("add").enabledSelf);
            Tap("rule-0");
            for (int i = 0; i < 15; i++) Tap("delete");
            Assert.IsFalse(Button("delete").enabledSelf);
            Tap("apply");
            Assert.IsEmpty(batches.Single());
            Tap("add");
            Assert.AreEqual("rule-1", Id.value);
        }

        [Test]
        public void MissingSiteRemainsExplicitUntilCleared()
        {
            var row = Rule(1);
            row.Event = "Hit";
            row.SiteId = "lost";
            row.Highlight = true;
            Open(new[] { row }, draft: StageDraft.BlankRoads("test:empty", "Empty", 6, 6));
            StringAssert.Contains("lost", Find<Label>("condition").text);
            Tap("any");
            Tap("apply");
            Assert.IsNull(batches.Single().Single().SiteId);
            Assert.IsFalse(batches.Single().Single().Highlight);
            Assert.AreEqual("lost", row.SiteId);
        }
    }
}
