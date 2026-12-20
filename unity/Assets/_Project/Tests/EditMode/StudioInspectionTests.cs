using System.IO;
using System.Linq;
using Hxls.Content;
using Hxls.Editor;
using Hxls.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hxls.Tests
{
    public sealed class StudioInspectionTests
    {
        private VisualElement root;
        private StudioDialogs dialogs;
        private static string Example(string asset) => AssetDatabase.LoadAssetAtPath<TextAsset>(asset).text;

        [SetUp]
        public void Setup()
        {
            root = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/_Project/UI/Hud.uxml").CloneTree();
            dialogs = new StudioDialogs(root, null);
        }

        [Test]
        public void CheckRowsFollowBothBrokenEndsAndHistory()
        {
            var editor = new DraftEditor(StageDraft.Parse(Example(ProjectBuild.PrismAsset)));
            foreach (string id in new[] { "r3", "r7" })
                editor.DeleteRoad(editor.Current.Sketch.Roads.ToList().FindIndex(r => r.Id == id));
            var broken = editor.Current;
            void Check(params string[] cells)
            {
                dialogs.Inspect(editor.Current, _ => Assert.Fail("Unexpected navigation"));
                var labels = root.Query<Label>(className: "jump-title").ToList();
                Assert.AreEqual(cells.Length, labels.Count);
                for (int i = 0; i < cells.Length; i++)
                {
                    StringAssert.Contains(cells[i], labels[i].text);
                    Assert.IsFalse(labels[i].enableRichText);
                }
                dialogs.Close();
            }
            Check("G6", "G2");
            editor.Undo();
            Check("G6");
            editor.Redo();
            Check("G6", "G2");
            Assert.AreSame(broken, editor.Current);
        }

        [Test]
        public void BlankMapKeepsTheSelectedIssueEvenWithoutAPoint()
        {
            var blank = StageDraft.BlankRoads("local:blank", "Blank", 8, 6);
            var studio = new StageStudio(root.Q("studio"), blank, blank, blank, null, null, null);
            var draft = studio.Editor.Current;
            var issues = DraftDiagnostics.Inspect(draft);
            Assert.AreEqual(2, issues.Count);
            void Select(DraftProblemCode code, string tool)
            {
                studio.Locate(issues.Single(p => p.Code == code));
                Assert.IsTrue(root.Q(tool).ClassListContains("selected"));
                Assert.IsNull(studio.LocatedPoint);
                StringAssert.Contains(ProblemText.Advice(code), root.Q<Label>("sketch-check").text);
                Assert.AreSame(draft, studio.Editor.Current);
                Assert.IsFalse(studio.Editor.CanUndo);
            }
            Select(DraftProblemCode.MissingCore, "place-core");
            Select(DraftProblemCode.MissingEntrance, "place-entry");
        }

        [Test]
        public void MixedIssuesSelectTheirOwnPointToolAndPage()
        {
            var edit = new DraftEditor(StageDraft.Parse(Example(ProjectBuild.PrismAsset)));
            Assert.AreEqual(RouteIssue.None, edit.Connect(4, 3));
            Assert.AreEqual(RouteIssue.None, edit.PlacePoint(PointKind.Waypoint, 150, 350, false, out int source));
            Assert.AreEqual(RouteIssue.None, edit.Connect(source, 4));
            Assert.AreEqual(RouteIssue.None, edit.PlacePoint(PointKind.Waypoint, 550, 350, false, out _));
            Assert.AreEqual(RouteIssue.None, edit.StartManualSites(false));
            var map = edit.Current;
            var studio = new StageStudio(root.Q("studio"), map, map, map, null, null, null);
            var issues = DraftDiagnostics.Inspect(studio.Editor.Current);
            Assert.AreEqual(4, issues.Count);
            foreach (var issue in issues)
            {
                studio.Locate(issue);
                bool sites = issue.Code == DraftProblemCode.NoSite;
                string tool = sites ? "edit-sites" : issue.Code == DraftProblemCode.Cycle ? "remove" : "link";
                Assert.IsTrue(root.Q(tool).ClassListContains("selected"), issue.Code.ToString());
                Assert.AreEqual(issue.PointId, studio.LocatedPoint);
                StringAssert.Contains(ProblemText.Advice(issue.Code),
                    root.Q<Label>(sites ? "site-status" : "sketch-check").text);
            }
            Assert.IsFalse(studio.Editor.CanUndo);
        }

        [Test]
        public void ReferenceButtonsFollowWaveReorderAndReassignment()
        {
            var edit = new DraftEditor(StageDraft.Parse(Example(ProjectBuild.BellportAsset)));
            void Check(params string[] ids)
            {
                var draft = edit.Current;
                dialogs.Uses(draft, draft.Plan.Routes.Single(r => r.Id == "bridge"), _ => Assert.Fail());
                CollectionAssert.AreEqual(ids, root.Query<Button>(className: "jump").ToList().Select(b => b.name));
                dialogs.Close();
            }
            Check("use-0-2", "use-1-0");
            edit.MoveWave(1, 0);
            Check("use-0-0", "use-1-2");
            edit.SetGroup(0, 0, 0, 2, 135, 0);
            Check("use-1-2");
            edit.SetGroup(1, 2, 0, 1, 72, 213);
            Check();
            Assert.IsTrue(edit.Current.IsPlayable);
        }

        [Test]
        public void CanvasSamplesEachRouteEvenWithoutSites()
        {
            var edit = new DraftEditor(StageDraft.Parse(Example(ProjectBuild.MoonhookAsset)));
            while (edit.Current.Sites.Count > 0) Assert.AreEqual(RouteIssue.None, edit.RemoveSite(0));
            var draft = edit.Current;
            Assert.IsFalse(draft.IsPlayable);
            var canvas = new RouteCanvas(root.Q("map"), _ => Assert.Fail());
            canvas.Bind(edit);
            canvas.SetPlanMode(true);
            foreach (var route in draft.Plan.Routes)
            {
                canvas.ActiveRoute = draft.Plan.Routes.ToList().IndexOf(route);
                foreach (int d in new[] { 0, route.Length / 2, route.Length })
                {
                    canvas.PreviewDistance = d;
                    Assert.AreEqual(route.PositionAt(d), canvas.PreviewPosition);
                }
            }
            canvas.SetTracing(true);
            Assert.IsNull(canvas.PreviewPosition);
            Assert.AreSame(draft, edit.Current);
        }

        [Test]
        public void FailedReadKeepsTheFileAndShowsOnlyPlainTextContext()
        {
            var folder = Path.Combine(Application.temporaryCachePath, "inspect-" + System.Guid.NewGuid().ToString("N"));
            var library = new DraftLibrary(folder, Path.Combine(folder, "game"));
            library.EnsureFolder();
            var source = Example(ProjectBuild.BellportAsset);
            int index = source.LastIndexOf("bridge", System.StringComparison.Ordinal);
            var broken = source.Remove(index, 6).Insert(index, "missing-route");
            var path = Path.Combine(library.Folder, "broken.json");
            try
            {
                File.WriteAllText(path, broken);
                var dialog = new StudioDialogs(root, library);
                Assert.IsFalse(dialog.TryOpen("broken.json", out var file, out var error));
                Assert.IsNull(file);
                Assert.IsFalse(error.enableRichText);
                StringAssert.Contains("waves[1].groups[0].route", error.text);
                StringAssert.Contains("missing-route", error.text);
                StringAssert.DoesNotContain(folder, error.text);
                StringAssert.DoesNotContain("examples:bellport", error.text);
                Assert.AreEqual(broken, File.ReadAllText(path));
                File.WriteAllText(path, "{");
                Assert.IsFalse(dialog.TryOpen("broken.json", out _, out error));
                StringAssert.Contains("JSON", error.text);
            }
            finally { Directory.Delete(folder, true); }
        }
    }
}
