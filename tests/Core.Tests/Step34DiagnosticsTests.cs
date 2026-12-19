using System.IO;
using System.Linq;
using Hxls.Content;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed class Step34DiagnosticsTests
    {
        private static string Example(string name) =>
            File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, name + ".json"));

        [Test]
        public void PrismBayReportsBothBrokenBranchesAcrossUndoAndRedo()
        {
            var editor = new DraftEditor(StageDraft.Parse(Example("prism-bay")));
            foreach (string id in new[] { "r3", "r7" })
            {
                int road = editor.Current.Sketch.Roads.ToList().FindIndex(r => r.Id == id);
                Assert.That(editor.DeleteRoad(road), Is.EqualTo(RouteIssue.None));
            }
            void Check(params string[] ids)
            {
                var draft = editor.Current;
                var problems = DraftDiagnostics.Inspect(draft);
                Assert.That(problems.Select(p => p.Code), Is.All.EqualTo(DraftProblemCode.DeadEnd));
                Assert.That(problems.Select(p => p.PointId), Is.EqualTo(ids));
                Assert.That(draft.Sketch.Issue, Is.EqualTo(SketchIssue.DeadEnd));
                Assert.That(draft.Sketch.Points[draft.Sketch.ProblemPoint].Id, Is.EqualTo(ids[0]));
                Assert.That(draft.IsPlayable, Is.False);
            }
            Check("ebb", "flow");
            editor.Undo();
            Check("ebb");
            editor.Redo();
            Check("ebb", "flow");
        }

        [Test]
        public void BellportBridgeHasTwoUsesAcrossWavesAndDoesNotBlockPlay()
        {
            var draft = StageDraft.Parse(Example("bellport"));
            Assert.That(DraftDiagnostics.RouteUses(draft, "bridge").Select(u => (u.WaveIndex, u.GroupIndex)),
                Is.EqualTo(new[] { (0, 2), (1, 0) }));
            Assert.That(DraftDiagnostics.RouteUses(draft, "Bridge"), Is.Empty);
            Assert.That(DraftDiagnostics.Inspect(draft), Is.Empty);
            Assert.That(draft.IsPlayable);
        }

        [Test]
        public void MissingBridgeIsRejectedAtTheExactGroupWithoutChangingBellport()
        {
            string original = Example("bellport");
            var obj = JObject.Parse(original);
            obj["waves"][1]["groups"][0]["route"] = "missing-route";
            string json = obj.ToString();
            Assert.That(StageDraft.TryParse(json, out var draft, out int version, out var problem), Is.False);
            Assert.That(draft, Is.Null);
            Assert.That(version, Is.Zero);
            Assert.That(problem.Code, Is.EqualTo(DraftProblemCode.UnknownReference));
            Assert.That(problem.FieldPath, Is.EqualTo("waves[1].groups[0].route"));
            Assert.That(problem.ReferenceId, Is.EqualTo("missing-route"));
            Assert.That(problem.RouteId, Is.Null);
            Assert.That((problem.WaveIndex, problem.GroupIndex), Is.EqualTo((1, 0)));
            Assert.That(StageDraft.TryParse(json, out _), Is.False);
            Assert.That(StageDraft.TryParse(json, out _, out _), Is.False);
            Assert.Throws<InvalidDataException>(() => StageDraft.Parse(json));
            Assert.That(Example("bellport"), Is.EqualTo(original));
            Assert.That(StageDraft.TryParse(original, out draft, out version, out problem));
            Assert.That(version, Is.EqualTo(4));
            Assert.That(problem, Is.Null);
            Assert.That(draft.IsPlayable);
        }
    }
}
