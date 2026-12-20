using System.IO;
using System.Linq;
using Hxls.Content;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using static Hxls.Tests.Step44C2Maps;

namespace Hxls.Tests
{
    internal static class Step44C2Maps
    {
        internal static JObject Sample(string name = "forkwatch") =>
            JObject.Parse(File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, name + ".json")));

        internal static StageDraft Read(JObject doc, int expected = 9)
        {
            Assert.That(StageDraft.TryParse(doc.ToString(), out var draft, out int version, out var error),
                Is.True, $"{error?.Code} {error?.FieldPath}");
            Assert.That(version, Is.EqualTo(expected));
            Assert.That(error, Is.Null);
            return draft;
        }

        internal static void SameJson(JToken expected, JToken actual) =>
            Assert.That(JToken.DeepEquals(expected, actual), Is.True, $"Expected {expected}\nActual {actual}");
    }

    public sealed class Step44C2FormatTests
    {
        private static void Reject(string text, string path, DraftProblemCode code = DraftProblemCode.InvalidData)
        {
            Assert.That(StageDraft.TryParse(text, out var draft, out int version, out var error), Is.False, path);
            Assert.That(draft, Is.Null);
            Assert.That(version, Is.Zero);
            Assert.That((error.Code, error.FieldPath, error.WaveIndex, error.GroupIndex),
                Is.EqualTo((code, path, -1, -1)), text);
        }

        [Test]
        public void GridNeverAcquiresTutorialOrHistory()
        {
            var doc = Sample("lantern-bay");
            var editor = new DraftEditor(Read(doc, 1));
            SameJson(doc, JObject.Parse(editor.Current.ToJson()));
            Assert.That(editor.SetTutorial(null, null, null, null, "", "", "", "", "", out var field),
                Is.EqualTo(TutorialEditIssue.Unavailable));
            Assert.That(field, Is.Null);
            Assert.That(editor.ClearTutorial(), Is.EqualTo(TutorialEditIssue.Unavailable));
            Assert.That(editor.Dirty || editor.CanUndo || editor.CanRedo, Is.False);
            doc["tutorial"] = Sample()["tutorial"];
            Reject(doc.ToString(), "tutorial");
        }

        [TestCase("twinwake", 2, "north", "west")]
        [TestCase("twinwake", 3, "north", "east")]
        [TestCase("tidegate", 3, "west", "tower")]
        [TestCase("bellport", 4, "south", "north")]
        [TestCase("breakwater", 5, "start", "west")]
        [TestCase("skyreach", 6, "inlet", "east")]
        [TestCase("crosswind", 7, "ferry", "tower")]
        [TestCase("quay-drill", 8, "ferry", "post")]
        public void EnablingAndClearingPreservesTheEntireLegacyMap(string name, int version, string entry, string tower)
        {
            var original = Sample(name);
            var input = (JObject)original.DeepClone();
            if (version == 2)
            {
                input["formatVersion"] = 2;
                input["sites"][0]["kind"] = "block";
                input["sites"][0]["holdTicks"] = 60;
                input["sites"][1]["range"] = input["sites"][2]["range"] = 205;
            }
            var draft = Read(input, version);
            Assert.That(new Stage(draft).Tutorial, Is.Null);
            SameJson(original, JObject.Parse(draft.ToJson()));
            input["tutorial"] = Sample()["tutorial"];
            Reject(input.ToString(), "tutorial");

            var editor = new DraftEditor(draft);
            Assert.That(editor.SetTutorial(entry, (string)original["core"], tower, "gate", "", "", "", "", "",
                out var field), Is.EqualTo(TutorialEditIssue.None));
            Assert.That(field, Is.Null);
            var upgraded = JObject.Parse(editor.Current.ToJson());
            var reopened = Read(upgraded);
            Assert.That(new Stage(reopened).Tutorial.EntryId, Is.EqualTo(entry));
            Assert.That(reopened.Rules.IsDefault, Is.EqualTo(version < 8));
            Assert.That(reopened.ToJson(), Is.EqualTo(editor.Current.ToJson()));

            // Derive only the newly required v9 fields. Keep every seed, delay and route from the file.
            var expected = (JObject)original.DeepClone();
            expected["formatVersion"] = 9;
            if (version < 8)
                expected["rules"] = new JObject { ["initialBalance"] = 400,
                    ["defenders"] = new JArray("base:snare", "base:guard", "base:beacon", "base:watch") };
            if (version >= 4 && version < 7)
                foreach (var group in expected.SelectTokens("waves[*].groups[*]"))
                {
                    if (version == 4) group["pattern"] = "single";
                    group["enemy"] = (string)group["route"] == "glide" ? "base:glider" : "base:raider";
                }
            upgraded.Remove("tutorial");
            SameJson(expected, upgraded);
            editor = new DraftEditor(reopened);
            Assert.That(editor.ClearTutorial(), Is.EqualTo(TutorialEditIssue.None));
            SameJson(original, JObject.Parse(editor.Current.ToJson()));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ExplicitMixedPlanSurvivesDefaultAndCustomRules(bool sketch)
        {
            var doc = Sample("crosswind");
            if (!sketch) doc.Remove("draftType");
            var editor = new DraftEditor(Read(doc, 7));
            Assert.That(editor.SetRules(210, new[] { "base:guard", "base:beacon" }), Is.EqualTo(StageRuleIssue.None));
            Assert.That(editor.SetTutorial("ferry", "quay", "tower", "gate", "", "", "", "", "", out _),
                Is.EqualTo(TutorialEditIssue.None));
            var encoded = JObject.Parse(editor.Current.ToJson());
            var draft = Read(encoded);
            var net = new Stage(draft).Network;
            Assert.That(net.Routes[1].IsAir);
            Assert.That(net.Waves[0].Groups.Select(g => g.EnemyId),
                Is.EqualTo(new[] { "base:raider", "base:glider", "base:brute", "base:striker" }));
            Assert.That(net.Waves[0].Groups[3].Seed, Is.EqualTo(7));
            SameJson(doc["waves"], encoded["waves"]);
            SameJson(doc["routes"], encoded["routes"]);
            editor = new DraftEditor(draft);
            editor.ClearTutorial();
            Read(JObject.Parse(editor.Current.ToJson()), 8);
            Assert.That(editor.SetRules(400, StageRules.Default.DefenderIds), Is.EqualTo(StageRuleIssue.None));
            SameJson(doc, JObject.Parse(editor.Current.ToJson()));
        }

        [TestCase("twinwake", "north", "harbor", "west")]
        [TestCase("tidegate", "west", "east", "tower")]
        public void NonDefaultRulesDoNotTurnImplicitPlansIntoCustomOnes(string name, string entry, string core, string tower)
        {
            var old = Sample(name);
            old["formatVersion"] = 8;
            old["rules"] = Sample()["rules"];
            var editor = new DraftEditor(Read(old, 8));
            Assert.That(editor.SetTutorial(entry, core, tower, "gate", "", "", "", "", "", out _),
                Is.EqualTo(TutorialEditIssue.None));
            var doc = JObject.Parse(editor.Current.ToJson());
            var draft = Read(doc);
            Assert.That(draft.Plan.IsCustom, Is.False);
            Assert.That(new Stage(draft).Tutorial.CoreId, Is.EqualTo(core));
            doc.Remove("tutorial");
            doc["formatVersion"] = 8;
            SameJson(old, doc);
            editor = new DraftEditor(draft);
            editor.ClearTutorial();
            SameJson(old, JObject.Parse(editor.Current.ToJson()));
        }

        [TestCase("entry")]
        [TestCase("core")]
        [TestCase("platform")]
        [TestCase("ground")]
        [TestCase("briefing")]
        [TestCase("beacon")]
        [TestCase("guard")]
        [TestCase("block")]
        [TestCase("summary")]
        public void EveryKeyIsRequiredUniqueAndTyped(string key)
        {
            var doc = Sample();
            var row = (JObject)doc["tutorial"];
            string path = "tutorial." + key;
            var old = row.ToString(Formatting.None);
            Reject(doc.ToString(Formatting.None).Replace(old, "{\"" + key + "\":null," + old.Substring(1)), path);
            row[key] = 0;
            Reject(doc.ToString(), path);
            row.Remove(key);
            Reject(doc.ToString(), path);
        }

        [TestCase("tutorial")]
        [TestCase("rules")]
        public void BothRootObjectsMustOccurExactlyOnce(string key)
        {
            var doc = Sample();
            Reject("{\"" + key + "\":{}," + doc.ToString().Substring(1), key);
            doc[key] = null;
            Reject(doc.ToString(), key);
            doc.Remove(key);
            Reject(doc.ToString(), key);
        }

        [Test]
        public void UnknownFieldsFutureAndMalformedJsonHaveDifferentFailurePaths()
        {
            var doc = Sample();
            doc["tutorial"]["script"] = "skip";
            Reject(doc.ToString(), "tutorial.script");
            doc = Sample();
            doc["extra"] = true;
            Reject(doc.ToString(), "extra");
            doc = Sample();
            doc["formatVersion"] = 10;
            Reject(doc.ToString(), "formatVersion", DraftProblemCode.UnsupportedVersion);
            Reject("{\"tutorial\":{\"entry\":!}}", "tutorial.entry", DraftProblemCode.InvalidJson);
            Reject("{\"rules\":{\"defenders\":[],\"defenders\":[]}}", "rules.defenders");
        }

        [Test]
        public void IdGrammarIsOrdinalAndBounded()
        {
            var doc = Sample();
            foreach (var id in new[] { "", "X", "jetty\n", "a/b", "0a", "a.b", new string('a', 33) })
            {
                doc["tutorial"]["entry"] = id;
                Reject(doc.ToString(), "tutorial.entry");
            }
            string valid = "z_9-" + new string('b', 28);
            doc["tutorial"]["entry"] = valid;
            Assert.That(Read(doc).Tutorial.EntryId, Is.EqualTo(valid));
        }

        [Test]
        public void ScalarLimitsAndLiteralNotesSurviveFileAndEditor()
        {
            var doc = Sample();
            string limit = string.Concat(Enumerable.Repeat("🌊", 32));
            string[] notes = { "", limit, "2026-12-20T08:00:00Z", " <b>{0}</b> \"\\ ", "中 English" };
            var editor = new DraftEditor(Read(doc));
            Assert.That(editor.SetTutorial("jetty", "vault", "platform1", "ground1", notes[0], notes[1],
                notes[2], notes[3], notes[4], out _), Is.EqualTo(TutorialEditIssue.None));
            var plan = Stage.Parse(editor.Current.ToJson()).Tutorial;
            Assert.That(new[] { plan.Briefing, plan.Beacon, plan.Guard, plan.Block, plan.Summary }, Is.EqualTo(notes));
            editor.MarkSaved();
            foreach (var note in new[] { null, limit + "a", "\0", "\n", "\t", "\u0085", "\u2028", "\u2029",
                "\ufffd", "\ud800", "\udfff" })
            {
                doc["tutorial"]["guard"] = note;
                Reject(doc.ToString(), "tutorial.guard");
                Assert.That(editor.SetTutorial("jetty", "vault", "platform1", "ground1", "", "", note, "", "",
                    out var field), Is.EqualTo(TutorialEditIssue.InvalidNote));
                Assert.That(field, Is.EqualTo("tutorial.guard"));
                Assert.That(editor.Dirty, Is.False);
            }
            doc = Sample();
            doc["tutorial"]["summary"] = "escape-here";
            foreach (string escape in new[] { @"\uD800", @"\uDFFF" })
                Reject(doc.ToString().Replace("escape-here", escape), "tutorial.summary");
        }
    }
}
