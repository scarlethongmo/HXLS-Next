using System.IO;
using System.Linq;
using Hxls.Content;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using static Hxls.Content.DraftProblemCode;
using static Hxls.Tests.Step44C2Maps;

namespace Hxls.Tests
{
    public sealed class Step44C2DiagnosticsTests
    {
        private static void Blocked(JObject doc, params (DraftProblemCode Code, string Path, string Point,
            string Site, string Reference)[] expected)
        {
            var draft = Read(doc);
            var copy = draft.CopyAs("user:repair", "Repair");
            var saved = JObject.Parse(copy.ToJson());
            SameJson(doc["tutorial"], saved["tutorial"]);
            foreach (var item in new[] { draft, Read(saved) })
            {
                Assert.That(item.IsPlayable, Is.False);
                Assert.That(item.Plan, Is.Not.Null);
                if (item.Sketch != null)
                {
                    Assert.That(item.Sketch.Issue, Is.EqualTo(SketchIssue.None));
                    Assert.That(item.Sketch.Preview, Is.Not.Null);
                }
                var issues = DraftDiagnostics.Inspect(item);
                Assert.That(issues.Select(p => (p.Code, p.FieldPath, p.PointId, p.SiteId, p.ReferenceId)),
                    Is.EqualTo(expected));
                foreach (var p in issues)
                {
                    Assert.That((p.WaveIndex, p.GroupIndex), Is.EqualTo((-1, -1)));
                    Assert.That(p.RouteId, Is.Null);
                    Assert.That(p.RoadId, Is.Null);
                }
                var built = Assert.Throws<InvalidDataException>(() => new Stage(item));
                var parsed = Assert.Throws<InvalidDataException>(() => Stage.Parse(item.ToJson()));
                foreach (var error in new[] { built, parsed })
                {
                    var first = (DraftProblem)error.Data[typeof(DraftProblem)];
                    Assert.That((first.Code, first.FieldPath), Is.EqualTo((expected[0].Code, expected[0].Path)));
                    Assert.That(error.Message, Does.Contain(first.Code.ToString()).And.Contain(first.FieldPath));
                }
            }
        }

        [TestCase("entry", TutorialEntry, "fork")]
        [TestCase("core", TutorialCore, "bluff")]
        [TestCase("platform", TutorialPlatform, "ramp")]
        [TestCase("ground", TutorialGround, "spare")]
        public void MissingDanglingAndWrongRoleHaveDistinctTargets(string key, DraftProblemCode code, string wrong)
        {
            var doc = Sample();
            var path = "tutorial." + key;
            doc["tutorial"][key] = null;
            Blocked(doc, (code, path, null, null, null));
            doc["tutorial"][key] = "gone";
            Blocked(doc, (code, path, null, null, "gone"));
            doc["tutorial"][key] = wrong;
            bool point = key == "entry" || key == "core";
            Blocked(doc, (code, path, point ? wrong : null, point ? null : wrong, null));
        }

        [TestCase("base:guard", TutorialBeaconUnavailable, "base:beacon")]
        [TestCase("base:beacon", TutorialGuardUnavailable, "base:guard")]
        public void MissingCardNamesTheRequiredDefender(string kept, DraftProblemCode code, string missing)
        {
            var doc = Sample();
            doc["rules"]["defenders"] = new JArray(kept);
            Blocked(doc, (code, "rules.defenders", null, null, missing));
        }

        [Test]
        public void OpeningShortfallIsRepairableAndDoesNotEraseSites()
        {
            var doc = Sample();
            doc["rules"]["initialBalance"] = 119;
            Blocked(doc, (TutorialBalance, "rules.initialBalance", null, null, null));
            var editor = new DraftEditor(Read(doc));
            Assert.That(editor.SetRules(120, editor.Current.Rules.DefenderIds), Is.EqualTo(StageRuleIssue.None));
            Assert.That(new Stage(editor.Current).Tutorial.GroundSiteId, Is.EqualTo("ground1"));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void CombinedProblemsFollowAnchorThenRosterOrder(bool sketch)
        {
            var doc = Sample();
            if (!sketch) doc.Remove("draftType");
            doc["waves"][0]["groups"][0].Remove();
            doc["tutorial"]["core"] = "missing";
            doc["tutorial"]["platform"] = "ground1";
            doc["sites"][3]["road"] = "pier";
            doc["sites"][3]["along"] = 5000;
            doc["rules"]["defenders"] = new JArray("base:watch");
            doc["rules"]["initialBalance"] = 119;
            Blocked(doc,
                (TutorialEntryUnused, "tutorial.entry", "jetty", null, null),
                (TutorialCore, "tutorial.core", null, null, "missing"),
                (TutorialPlatform, "tutorial.platform", null, "ground1", null),
                (TutorialGroundUnused, "tutorial.ground", null, "ground1", null),
                (TutorialBeaconUnavailable, "rules.defenders", null, null, "base:beacon"),
                (TutorialGuardUnavailable, "rules.defenders", null, null, "base:guard"),
                (TutorialBalance, "rules.initialBalance", null, null, null));
        }

        [Test]
        public void LaterGroundUseCountsButLaterEntryDoesNot()
        {
            var doc = Sample();
            doc["sites"][3]["road"] = "pier";
            doc["sites"][3]["along"] = 5000;
            var groups = (JArray)doc["waves"][0]["groups"];
            ((JArray)doc["waves"]).Add(new JObject { ["delay"] = 1, ["groups"] = new JArray(groups[0]) });
            groups.RemoveAt(0);
            Blocked(doc, (TutorialEntryUnused, "tutorial.entry", "jetty", null, null));
            doc["tutorial"]["entry"] = "bluff";
            Assert.That(Read(doc).IsPlayable);
            doc["waves"][1].Remove();
            Blocked(doc, (TutorialGroundUnused, "tutorial.ground", null, "ground1", null));
        }

        [Test]
        public void FlightOverTheSamePositionCannotUseAnIdleGroundRoute()
        {
            var doc = Sample("crosswind");
            doc["formatVersion"] = 9;
            doc["rules"] = Sample()["rules"];
            doc["tutorial"] = new JObject { ["entry"] = "ferry", ["core"] = "quay", ["platform"] = "tower",
                ["ground"] = "gate", ["briefing"] = "", ["beacon"] = "", ["guard"] = "", ["block"] = "", ["summary"] = "" };
            var walk = doc["waves"][0]["groups"][0].DeepClone();
            doc["waves"][0]["groups"] = new JArray(doc["waves"][0]["groups"][1]);
            doc["routes"][1]["air"]["controls"][0]["y"] = 400;
            var net = Read(doc).Sketch.Preview;
            Assert.That(net.Routes[1].PositionAt(net.Routes[1].Length / 2), Is.EqualTo(new MapPosition(500, 400)));
            Assert.That(net.StopsOn(1), Is.Empty);
            Blocked(doc, (TutorialGroundUnused, "tutorial.ground", null, "gate", null));
            var editor = new DraftEditor(Read(doc));
            Assert.That(editor.DeleteRoute(0), Is.EqualTo(PlanIssue.None));
            Assert.That(editor.Current.Plan.Routes.Single().IsAir);
            Blocked(JObject.Parse(editor.Current.ToJson()), (TutorialGroundUnused, "tutorial.ground", null, "gate", null));
            ((JArray)doc["waves"][0]["groups"]).Add(walk);
            Assert.That(new Stage(Read(doc)).Tutorial.GroundSiteId, Is.EqualTo("gate"));
        }

        [TestCase("ramp")]
        [TestCase("ground1")]
        public void EitherBranchServesSharedWaypointAndMidRoadStop(string ground)
        {
            var doc = Sample();
            doc["tutorial"]["ground"] = ground;
            foreach (int keep in new[] { 0, 1 })
            {
                var branch = (JObject)doc.DeepClone();
                branch["waves"][0]["groups"][1 - keep].Remove();
                branch["tutorial"]["entry"] = keep == 0 ? "jetty" : "bluff";
                var draft = Read(branch);
                Assert.That(DraftDiagnostics.Inspect(draft), Is.Empty);
                var net = new Stage(draft).Network;
                int route = net.Waves[0].Groups.Single().Route;
                Assert.That(net.StopsOn(route).Select(s => net.Sites[s.Site].Id),
                    Is.EqualTo(new[] { "ramp", "ground1" }));
            }
        }

        [Test]
        public void BrokenTopologyPrecedesKnownErrorsAndDefersUsageUntilReconnected()
        {
            var editor = new DraftEditor(Read(Sample()));
            Assert.That(editor.UseAutomaticPlan(), Is.EqualTo(PlanIssue.None));
            Assert.That(editor.DeleteRoad(1), Is.EqualTo(RouteIssue.None));
            Assert.That(editor.SetRules(119, editor.Current.Rules.DefenderIds), Is.EqualTo(StageRuleIssue.None));
            Assert.That(editor.SetTutorial("jetty", "vault", "gone", "ground1", "", "", "", "", "", out _),
                Is.EqualTo(TutorialEditIssue.None));
            var incomplete = Read(JObject.Parse(editor.Current.ToJson()));
            Assert.That(incomplete.Sketch.Preview, Is.Null);
            Assert.That(incomplete.IsPlayable, Is.False);
            Assert.Throws<InvalidDataException>(() => new Stage(incomplete));
            var issues = DraftDiagnostics.Inspect(incomplete);
            Assert.That(issues.Select(p => p.Code), Is.EqualTo(new[] { DeadEnd, TutorialPlatform, TutorialBalance }));
            Assert.That(issues[0].PointId, Is.EqualTo("jetty"));
            Assert.That(editor.Connect(1, 2), Is.EqualTo(RouteIssue.None));
            Assert.That(editor.Current.Sketch.Preview, Is.Not.Null);
            Assert.That(DraftDiagnostics.Inspect(editor.Current).Select(p => p.Code),
                Is.EqualTo(new[] { TutorialPlatform, TutorialBalance }));
            Assert.That(editor.SetRules(210, editor.Current.Rules.DefenderIds), Is.EqualTo(StageRuleIssue.None));
            Assert.That(editor.SetTutorial("jetty", "vault", "platform1", "ground1", "", "", "", "", "", out _),
                Is.EqualTo(TutorialEditIssue.None));
            Assert.That(editor.Current.IsPlayable);
            Assert.That(DraftDiagnostics.Inspect(editor.Current), Is.Empty);
        }
    }
}
