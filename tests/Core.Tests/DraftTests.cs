using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Hxls.Content;
using Hxls.Simulation;
using Newtonsoft.Json;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed class DraftTests
    {
        private static StageDraft Blank(int w = 9, int h = 6) => new StageDraft("local:demo", "河口", w, h);
        private static StageDraft Example() =>
            StageDraft.Parse(File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, "tideway.json")));

        [Test]
        public void DraftRoundTripAndTrialUseTheSameBytes()
        {
            var original = Example();
            var copy = original.CopyAs("local:trial").WithSettings("夜航 <1>", 13, 22, 12, 8);
            var json = copy.ToJson();
            var stage = Stage.Parse(json);
            Assert.That(StageDraft.Parse(json).ToJson(), Is.EqualTo(json));
            Assert.That(stage.Id, Is.EqualTo("local:trial"));
            Assert.That(stage.Title, Is.EqualTo("夜航 <1>"));
            Assert.That(stage.Route, Is.EqualTo(original.Route));
            Assert.That((stage.WaveSize, stage.SpawnInterval, stage.TravelTicks, stage.Health), Is.EqualTo((13,22,12,8)));
            Assert.That(original.Id, Is.EqualTo("base:tideway"));
            Assert.That(original.Health, Is.EqualTo(3));
        }

        [TestCase(0)]
        [TestCase(1)]
        public void IncompleteRouteSavesButCannotRun(int cells)
        {
            var draft = Blank().WithRoute(Enumerable.Range(0, cells));
            var restored = StageDraft.Parse(draft.ToJson());
            Assert.That(restored.IsPlayable, Is.False);
            Assert.That(restored.Route.Count, Is.EqualTo(cells));
            Assert.Throws<InvalidDataException>(() => new Stage(restored));
            Assert.Throws<InvalidDataException>(() => Stage.Parse(draft.ToJson()));
        }

        [Test]
        public void OnlyMinimumLengthIsRelaxed()
        {
            var doc = Blank();
            var json = doc.ToJson();
            Assert.Throws<JsonReaderException>(() => StageDraft.Parse(json.Insert(1, "\"width\":3,")));
            Assert.Throws<InvalidDataException>(() => StageDraft.Parse(json.Replace("\"health\"", "\"typo\"")));
            Assert.Throws<InvalidDataException>(() => doc.WithRoute(new[] { 8, 9 }));
            Assert.Throws<InvalidDataException>(() => doc.WithRoute(new[] { 2, 1, 2 }));
            Assert.Throws<InvalidDataException>(() => doc.WithRoute(new[] { -1 }));
            Assert.Throws<InvalidDataException>(() => doc.WithRoute(new[] { 54 }));
            Assert.Throws<InvalidDataException>(() => Blank(2, 2).WithRoute(new[] { 0, 1, 3 }));
            Assert.Throws<InvalidDataException>(() => doc.WithSettings("  ", 1, 1, 1, 1));
            Assert.Throws<InvalidDataException>(() => doc.CopyAs("../demo"));
        }

        [Test]
        public void StrokeFillsSparseStraightSamplesInAllDirections()
        {
            var e = new DraftEditor(Blank(5, 4));
            Assert.That(e.BeginStroke(0), Is.EqualTo(RouteIssue.None));
            foreach (int cell in new[] { 4, 19, 15, 5 })
                Assert.That(e.DragTo(cell), Is.EqualTo(RouteIssue.None));
            e.EndStroke();
            var path = new[] { 0,1,2,3,4,9,14,19,18,17,16,15,10,5 };
            Assert.That(e.Current.Route, Is.EqualTo(path));
            e.Undo();
            Assert.That(e.Current.Route, Is.Empty);
            Assert.That(e.CanUndo, Is.False);
            e.Redo();
            Assert.That(e.Current.Route, Is.EqualTo(path));
        }

        [Test]
        public void CancellingAPartialStrokeRestoresTheExactCheckpointAndTheRedoStack()
        {
            var original = Blank(5, 5);
            var editor = new DraftEditor(original);
            editor.BeginStroke(0);
            editor.DragTo(1);
            editor.EndStroke();
            var committed = editor.Current;
            editor.Undo();
            editor.BeginStroke(5);
            editor.DragTo(9);
            Assert.That(editor.Current, Is.Not.SameAs(original));
            Assert.That(editor.DragTo(5), Is.EqualTo(RouteIssue.Repeated));
            editor.CancelStroke();
            editor.CancelStroke();
            Assert.That(editor.Current, Is.SameAs(original));
            Assert.That(editor.Drawing || editor.Dirty || editor.CanUndo, Is.False);
            Assert.That(editor.RejectedCell, Is.EqualTo(-1));
            editor.Redo();
            Assert.That(editor.Current, Is.SameAs(committed));
        }

        [Test]
        public void InvalidStrokePreservesHistoryAndReportsTheBlockingCell()
        {
            var e = new DraftEditor(Blank(5, 5).WithRoute(new[] { 7, 2, 1, 0, 5 }));
            e.ClearRoute();
            e.Undo();
            Assert.That(e.BeginStroke(5), Is.EqualTo(RouteIssue.None));
            Assert.That(e.DragTo(9), Is.EqualTo(RouteIssue.Repeated));
            Assert.That(e.RejectedCell, Is.EqualTo(7));
            e.EndStroke();
            Assert.That(e.Current.Route, Is.EqualTo(new[] { 7, 2, 1, 0, 5 }));
            Assert.That(e.Dirty, Is.False);
            Assert.That(e.CanRedo, Is.True);
            Assert.That(e.BeginStroke(9), Is.EqualTo(RouteIssue.Gap));
            Assert.That(e.DragTo(11), Is.EqualTo(RouteIssue.Gap));
            Assert.That(e.DragTo(-1), Is.EqualTo(RouteIssue.Outside));
            Assert.That(e.DragTo(10), Is.EqualTo(RouteIssue.None));
            e.EndStroke();
            Assert.That(e.CanRedo, Is.False);
        }

        [Test]
        public void TruncationAndReservedSpaceAreUndoable()
        {
            var e = new DraftEditor(Blank(2, 2));
            e.BeginStroke(0);
            e.DragTo(1);
            Assert.That(e.DragTo(3), Is.EqualTo(RouteIssue.NoSpace));
            e.EndStroke();
            e.MarkSaved();
            e.BeginStroke(1, true);
            e.EndStroke();
            Assert.That(e.Current.Route, Is.EqualTo(new[] { 0 }));
            e.ClearRoute();
            e.Undo();
            e.Undo();
            Assert.That(e.Dirty, Is.False);
            Assert.That(e.Current.Route, Is.EqualTo(new[] { 0, 1 }));
            e.Redo();
            Assert.That(e.Dirty, Is.True);
        }

        [Test]
        public void SettingsAndTrialsCannotMutateTheSnapshot()
        {
            var source = new List<int> { 0, 1, 2 };
            var editor = new DraftEditor(Blank().WithRoute(source));
            source[0] = 5;
            var trial = new Battle(new Stage(editor.Current));
            trial.Start();
            editor.Settings("Short", 1, 2, 3, 1);
            editor.MarkSaved();
            editor.ClearRoute();
            editor.Undo();
            Assert.That(editor.Dirty, Is.False);
            Assert.That(trial.Map.Route, Is.EqualTo(new[] { 0, 1, 2 }));
            Assert.That(trial.Map.Health, Is.EqualTo(3));
            Assert.That(trial.Map.WaveSize, Is.EqualTo(8));
            Assert.That(editor.Current.Health, Is.EqualTo(1));
            Assert.Throws<NotSupportedException>(() => ((IList<int>)trial.Map.Route)[0] = 3);
            editor.Undo();
            Assert.That(editor.Current.Title, Is.EqualTo("河口"));
            editor.Redo();
            Assert.That(editor.Dirty, Is.False);
            Assert.Throws<InvalidDataException>(() => editor.Settings("Bad", 101, 2, 3, 1));
            Assert.That(editor.Dirty, Is.False);
        }

        [Test]
        public void RandomEditsAlwaysRoundTrip()
        {
            var random = new Random(164);
            var editor = new DraftEditor(Blank(6, 5));
            for (int i = 0; i < 1000; i++)
            {
                switch (random.Next(10))
                {
                    case 0: editor.Undo(); break;
                    case 1: editor.Redo(); break;
                    case 2: editor.ClearRoute(); break;
                    default:
                        editor.BeginStroke(random.Next(-1, 31), random.Next(5) == 0);
                        for (int j = 0; j < 6; j++) editor.DragTo(random.Next(-1, 31));
                        editor.EndStroke();
                        break;
                }
                var draft = editor.Current;
                Assert.That(StageDraft.Parse(draft.ToJson()).Route, Is.EqualTo(draft.Route));
                if (draft.IsPlayable) Assert.That(Stage.Parse(draft.ToJson()).Route, Is.EqualTo(draft.Route));
            }
        }
    }
}
