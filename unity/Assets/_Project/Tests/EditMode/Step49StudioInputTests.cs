using Hxls.Content;
using Hxls.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hxls.Tests
{
    public sealed class Step49StudioInputTests
    {
        private GameObject host;
        private PanelSettings settings;
        private VisualElement root;
        private StudioDocument document;
        private StudioDialogs dialogs;

        [SetUp]
        public void SetUp()
        {
            host = new GameObject("Studio input") { hideFlags = HideFlags.HideAndDontSave };
            host.SetActive(false);
            settings = Object.Instantiate(AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/_Project/UI/Panel.asset"));
            var ui = host.AddComponent<UIDocument>();
            ui.panelSettings = settings;
            ui.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/_Project/UI/Hud.uxml");
            host.SetActive(true);
            root = ui.rootVisualElement.Q("studio");
            root.style.display = DisplayStyle.Flex;
            root.Q("workspace").style.display = DisplayStyle.Flex;
            document = new StudioDocument(StageDraft.BlankRoads(DraftLibrary.NewId(), "Map", 9, 6));
            dialogs = new StudioDialogs(root, null);
            dialogs.Bind(document);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(host);
            Object.DestroyImmediate(settings);
        }

        private static void Submit(Button button)
        {
            Assert.That(button.panel, Is.Not.Null);
            Assert.That(button.enabledInHierarchy, Is.True);
            button.Focus();
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }

        [Test]
        public void OldFormCannotMutateEitherSessionOrCloseItsReplacement()
        {
            int refreshed = 0;
            dialogs.EditRules(document.Editor, () => refreshed++);
            root.Q<TextField>("initial-balance").value = "120";
            var stale = root.Q<Button>("rules-apply");
            var next = new StudioDocument(document.Current);
            dialogs.Bind(next);
            dialogs.EditRules(next.Editor, () => refreshed++);
            var active = root.Q<Button>("rules-apply");
            root.Q<TextField>("initial-balance").value = "230";

            // Dispatch the original callback on a real panel even though its dialog was detached.
            root.Add(stale);
            Submit(stale);
            Assert.That(refreshed, Is.Zero);
            Assert.That(document.Dirty || next.Dirty, Is.False);
            Assert.That(dialogs.Visible, Is.True);
            Submit(active);
            Assert.That(refreshed, Is.EqualTo(1));
            Assert.That(next.Current.Rules.InitialBalance, Is.EqualTo(230));
            Assert.That(document.Dirty, Is.False);
            Assert.That(dialogs.Visible, Is.False);
        }

        [Test]
        public void StaleConfirmationRejectsBothActionsButCanStillCancel()
        {
            int accepted = 0;
            dialogs.ConfirmChanges(() => accepted++, () => accepted++);
            var d = document.Current;
            document.Editor.SketchSettings("Changed", d.TravelTicks, d.Health);
            var revised = document.Current;
            Submit(root.Q<Button>("discard"));
            Submit(root.Q<Button>("keep"));
            Assert.That(accepted, Is.Zero);
            Assert.That(dialogs.Visible, Is.True);
            Submit(root.Q<Button>("cancel"));
            Assert.That(dialogs.Visible, Is.False);
            Assert.That(document.Current, Is.SameAs(revised));
        }

        [Test]
        public void TracingStepBackAndCancelLeaveTheDocumentsUndoStackAlone()
        {
            var editor = document.Editor;
            Assert.That(editor.PlacePoint(PointKind.Entrance, 100, 450, false, out var entry), Is.EqualTo(RouteIssue.None));
            Assert.That(editor.PlacePoint(PointKind.Core, 800, 450, false, out _), Is.EqualTo(RouteIssue.None));
            var beforeRoute = document.Current;
            Assert.That(editor.AddAirRoute("Arc", entry, new[] { new MapPosition(450, 100) }), Is.EqualTo(PlanIssue.None));
            var withRoute = document.Current;
            var canvas = new RouteCanvas(root.Q("map"), _ => Assert.Fail());
            canvas.Bind(editor);
            canvas.SetPlanMode(true);
            canvas.TraceChanged = valid => Assert.That(valid, Is.True);
            canvas.SetTracing(true, true, withRoute.Plan.Routes[0]);
            canvas.StepBack();
            Assert.That(canvas.FlightTrace.Controls, Is.Empty);
            Assert.That(withRoute.Plan.Routes[0].Air.Controls.Count, Is.EqualTo(1));
            canvas.SetTracing(false);
            Assert.That(document.Current, Is.SameAs(withRoute));
            editor.Undo();
            Assert.That(document.Current, Is.SameAs(beforeRoute));
        }

        [Test]
        public void AnOldNumberEventCannotWriteThroughAReusedField()
        {
            var active = document;
            StudioFields fields = null;
            fields = new StudioFields(root, () => fields.Apply(active, 0, 0));
            fields.Refresh(active);
            var field = root.Q<IntegerField>("health");
            var before = field.value;
            using var pending = ChangeEvent<int>.GetPooled(before, before + 1);
            pending.target = field;
            active = new StudioDocument(StageDraft.BlankRoads(DraftLibrary.NewId(), "Other", 9, 6));
            fields.Refresh(active);
            field.SendEvent(pending);
            Assert.AreEqual(before, field.value);
            Assert.IsFalse(active.Dirty || active.CanUndo);
            field.value = before + 1;
            Assert.AreEqual(before + 1, active.Current.Health);
            Assert.IsTrue(active.CanUndo);
            Assert.IsFalse(document.Dirty);
        }

        [Test]
        public void DelayedFieldsRequireBothTheSameDocumentAndTheDisplayedRevision()
        {
            var fields = new StudioFields(root, () => { });
            fields.Refresh(document);
            var title = root.Q<TextField>("map-title");
            title.SetValueWithoutNotify("Stale");
            var next = new StudioDocument(document.Current);
            fields.Apply(next, 0, 0);
            Assert.That(next.Dirty, Is.False);
            var original = document.Current;
            document.Editor.SketchSettings("Changed", original.TravelTicks, original.Health);
            fields.Apply(document, 0, 0);
            Assert.That(document.Current.Title, Is.EqualTo("Changed"));
            fields.Refresh(document);
            title.SetValueWithoutNotify("  Applied  ");
            fields.Apply(document, 0, 0);
            Assert.That(document.Current.Title, Is.EqualTo("Applied"));
            document.Editor.Undo();
            Assert.That(document.Current.Title, Is.EqualTo("Changed"));
            document.Editor.Undo();
            Assert.That(document.Current, Is.SameAs(original));
            Assert.That(document.CanUndo, Is.False);
        }
    }
}
