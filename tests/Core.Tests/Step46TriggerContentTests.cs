using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Hxls.Content;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed class Step46TriggerContentTests
    {
        private static JObject Bridge() => JObject.Parse(File.ReadAllText(Path.Combine(
            TestContext.CurrentContext.TestDirectory, "../../../../../examples/trigger-bridge.json")));

        private static TriggerRule Rule(string id = "bell", TriggerEvent kind = TriggerEvent.Started,
            string site = null, string text = "钟声", bool highlight = false) =>
            new TriggerRule(id, kind, site, text, true, highlight);

        private static void Reject(string json, string path, DraftProblemCode code = DraftProblemCode.InvalidData)
        {
            Assert.That(StageDraft.TryParse(json, out var draft, out int version, out var error), Is.False, path);
            Assert.That(draft, Is.Null);
            Assert.That(version, Is.Zero);
            Assert.That((error.Code, error.FieldPath), Is.EqualTo((code, path)));
        }

        [Test]
        public void BridgeRoundTripsBothWaysAndKeepsOrderedLiteralActions()
        {
            var doc = Bridge();
            Assert.That(StageDraft.TryParse(doc.ToString(), out var draft, out int version, out var problem),
                Is.True, problem?.FieldPath);
            Assert.That(version, Is.EqualTo(10));
            Assert.That(draft.IsPlayable);
            Assert.That(JToken.DeepEquals(doc, JObject.Parse(draft.ToJson())));
            var stage = Stage.Parse(draft.ToJson());
            Assert.That(stage.Tutorial, Is.Null);
            Assert.That(stage.Triggers.Select(t => t.Id), Is.EqualTo(new[] { "fog", "hold" }));
            var hold = stage.Triggers[1];
            Assert.That((hold.Event, hold.SiteId, hold.Pause, hold.Highlight),
                Is.EqualTo((TriggerEvent.Blocked, "ground1", false, true)));
            Assert.That(stage.Triggers[0].SiteId, Is.Null);

            var editor = new DraftEditor(draft);
            var events = (TriggerEvent[])Enum.GetValues(typeof(TriggerEvent));
            var rules = events.Select(kind => Rule("r" + (int)kind, kind)).ToList();
            rules.Add(Rule("lamp", TriggerEvent.Hit, "platform1", " <b>{0}</b> \"\\ ", true));
            rules.Add(Rule("date", TriggerEvent.Deployed, "ground1", "2026-12-20T08:00:00Z"));
            Assert.That(editor.SetTriggers(rules, out var field));
            Assert.That(field, Is.Null);
            string encoded = editor.Current.ToJson();
            rules.Clear();
            Assert.That(editor.Current.ToJson(), Is.EqualTo(encoded));
            Assert.Throws<NotSupportedException>(() => ((IList<TriggerRule>)editor.Current.Triggers).Clear());
            var reopened = StageDraft.Parse(encoded);
            Assert.That(reopened.ToJson(), Is.EqualTo(encoded));
            Assert.That(new Stage(reopened).Triggers.Take(6).Select(r => r.Event), Is.EqualTo(events));
            Assert.That(reopened.Triggers[6].Text, Is.EqualTo(" <b>{0}</b> \"\\ "));
            Assert.That(reopened.Triggers[7].Text, Is.EqualTo("2026-12-20T08:00:00Z"));
            Assert.That(stage.Triggers.Count, Is.EqualTo(2));
        }

        [TestCase("lantern-bay", 1)]
        [TestCase("twinwake", 2)]
        [TestCase("twinwake", 3)]
        [TestCase("prism-bay", 3)]
        [TestCase("bellport", 4)]
        [TestCase("breakwater", 5)]
        [TestCase("skyreach", 6)]
        [TestCase("crosswind", 7)]
        [TestCase("quay-drill", 8)]
        [TestCase("forkwatch", 9)]
        public void OldMapsRecoverTheirEntireDocumentAfterClearing(string name, int version)
        {
            var doc = Step44C2Maps.Sample(name);
            var original = doc.DeepClone();
            if (version == 2)
            {
                doc["formatVersion"] = 2;
                doc["sites"][0]["kind"] = "block";
                doc["sites"][0]["holdTicks"] = 60;
                doc["sites"][1]["range"] = doc["sites"][2]["range"] = 205;
            }
            var draft = Step44C2Maps.Read(doc, version);
            Assert.That(new Stage(draft).Triggers, Is.Empty);
            Step44C2Maps.SameJson(original, JObject.Parse(draft.ToJson()));
            doc["triggers"] = new JArray();
            Reject(doc.ToString(), "triggers");
            var editor = new DraftEditor(draft);
            Assert.That(editor.SetTriggers(new[] { Rule() }, out _), Is.EqualTo(version != 1));
            if (version == 1)
            {
                Assert.That(editor.CanUndo || editor.Dirty, Is.False);
                return;
            }
            var upgraded = JObject.Parse(editor.Current.ToJson());
            var reopened = Step44C2Maps.Read(upgraded, 10);
            Assert.That(new Stage(reopened).Triggers.Single().Id, Is.EqualTo("bell"));
            Assert.That(reopened.Tutorial != null, Is.EqualTo(version == 9));
            editor = new DraftEditor(reopened);
            Assert.That(editor.SetTriggers(Array.Empty<TriggerRule>(), out _));
            Step44C2Maps.SameJson(original, JObject.Parse(editor.Current.ToJson()));
        }

        [Test]
        public void NoOpsAndInvalidEditsKeepRedoAndReorderingIsOneEdit()
        {
            var before = StageDraft.Parse(Bridge().ToString());
            var editor = new DraftEditor(before);
            Assert.That(editor.SetTriggers(before.Triggers.Reverse(), out _));
            var after = editor.Current;
            Assert.That(after.Triggers[0].Id, Is.EqualTo("hold"));
            editor.Undo();
            Assert.That(editor.Current, Is.SameAs(before));
            Assert.That(editor.SetTriggers(Stage.Parse(before.ToJson()).Triggers, out var field));
            Assert.That(field, Is.Null);
            Assert.That(editor.SetTriggers(null, out field), Is.False);
            Assert.That(field, Is.EqualTo("triggers"));
            Assert.That(editor.SetTriggers(new[] { Rule(), null }, out field), Is.False);
            Assert.That(field, Is.EqualTo("triggers[1]"));
            Assert.That(editor.SetTriggers(new[] { Rule(), Rule(kind: TriggerEvent.Income) }, out field), Is.False);
            Assert.That(field, Is.EqualTo("triggers[1].id"));
            Assert.That(editor.CanUndo || editor.Dirty, Is.False);
            editor.Redo();
            Assert.That(editor.Current, Is.SameAs(after));
        }

        [Test]
        public void InvalidIdsAndScalarsAreRejectedByBothEntrances()
        {
            var doc = Bridge();
            var editor = new DraftEditor(StageDraft.Parse(doc.ToString()));
            void Invalid(string key, string value, TriggerRule rule)
            {
                var row = (JObject)doc["triggers"][1];
                var old = row[key];
                row[key] = value;
                Reject(doc.ToString(), "triggers[1]." + key);
                row[key] = old;
                Assert.That(editor.SetTriggers(new[] { Rule(), rule }, out var field), Is.False);
                Assert.That(field, Is.EqualTo("triggers[1]." + key));
            }
            foreach (var id in new[] { "", "Upper", "a\n", "a.b", "1a", "桥", new string('a', 33) })
            {
                Invalid("id", id, Rule(id));
                Invalid("site", id, Rule("other", TriggerEvent.Hit, id));
            }
            Invalid("id", null, Rule(null));
            string limit = string.Concat(Enumerable.Repeat("🌊", 64));
            foreach (var text in new[] { null, "", "\u3000 ", "a\n", "a\0", "\u0085", "\ud800", "\udfff", limit + "a" })
                Invalid("text", text, Rule("other", text: text));
            Reject(doc.ToString().Replace((string)doc["triggers"][1]["text"], @"\ud800"), "triggers[1].text");
            Assert.That(editor.Dirty, Is.False);
            string valid = "z_9-" + new string('b', 28);
            Assert.That(editor.SetTriggers(new[] { Rule(valid, text: limit) }, out _));
            var saved = Stage.Parse(editor.Current.ToJson()).Triggers.Single();
            Assert.That((saved.Id, saved.Text), Is.EqualTo((valid, limit)));
        }

        [Test]
        public void CountBoundsEmptyArrayAndVersionGate()
        {
            var doc = Bridge();
            var editor = new DraftEditor(StageDraft.Parse(doc.ToString()));
            var rules = Enumerable.Range(0, 17).Select(i => Rule("r" + i));
            Assert.That(editor.SetTriggers(rules.Take(16), out _));
            Assert.That(Stage.Parse(editor.Current.ToJson()).Triggers.Count, Is.EqualTo(16));
            Assert.That(editor.SetTriggers(rules, out var field), Is.False);
            Assert.That(field, Is.EqualTo("triggers"));
            doc = JObject.Parse(editor.Current.ToJson());
            ((JArray)doc["triggers"]).Add(doc["triggers"][0].DeepClone());
            Reject(doc.ToString(), "triggers");
            doc["triggers"] = new JArray();
            var empty = Step44C2Maps.Read(doc, 10);
            Assert.That(new Stage(empty).Triggers, Is.Empty);
            Assert.That((int)JObject.Parse(empty.ToJson())["formatVersion"], Is.EqualTo(3));
            doc.Remove("triggers");
            Reject(doc.ToString(), "formatVersion", DraftProblemCode.UnsupportedVersion);
        }

        [TestCase("id", "fog")]
        [TestCase("event", "Blocked")]
        [TestCase("event", "0")]
        [TestCase("event", 3)]
        [TestCase("event", "income", "site")]
        [TestCase("site", null, "highlight")]
        [TestCase("site", false)]
        [TestCase("pause", 1)]
        [TestCase("highlight", "true")]
        [TestCase("text", 1)]
        [TestCase("script", "run")]
        public void BadFieldsIdentifyTheRow(string key, object value, string invalid = null)
        {
            var doc = Bridge();
            doc["triggers"][1][key] = value == null ? JValue.CreateNull() : JToken.FromObject(value);
            Reject(doc.ToString(), "triggers[1]." + (invalid ?? key));
        }

        [Test]
        public void StrictObjectsRequiredKeysAndDuplicatePaths()
        {
            var doc = Bridge();
            var row = (JObject)doc["triggers"][0];
            row.Remove("site");
            Assert.That(Stage.Parse(doc.ToString()).Triggers[0].SiteId, Is.Null);
            string json = doc.ToString(Formatting.None);
            Reject("{\"triggers\":[]," + json.Substring(1), "triggers");
            foreach (string key in new[] { "id", "event", "text", "pause", "highlight" })
            {
                string start = row.ToString(Formatting.None);
                Reject(json.Replace(start, "{\"" + key + "\":null," + start.Substring(1)), "triggers[0]." + key);
                var clone = (JObject)doc.DeepClone();
                ((JObject)clone["triggers"][0]).Remove(key);
                Reject(clone.ToString(), "triggers[0]." + key);
            }
            doc["triggers"][1] = null;
            Reject(doc.ToString(), "triggers[1]");
            doc["triggers"] = new JObject();
            Reject(doc.ToString(), "triggers");
            doc["triggers"] = null;
            Reject(doc.ToString(), "triggers");
        }

        [Test]
        public void InvalidEventCombinationsCannotEnterHistory()
        {
            // All six events are valid without a site or highlight, including income.
            var unrestricted = Bridge();
            unrestricted["triggers"][0]["event"] = "income";
            Assert.That(Stage.Parse(unrestricted.ToString()).Triggers[0].Event, Is.EqualTo(TriggerEvent.Income));
            var editor = new DraftEditor(StageDraft.BlankRoads("test:blank", "Blank", 6, 5));
            foreach (var kind in new[] { TriggerEvent.Started, TriggerEvent.Income, TriggerEvent.Spawned })
            {
                Assert.That(editor.SetTriggers(new[] { Rule(kind: kind, site: "stand") }, out var field), Is.False);
                Assert.That(field, Is.EqualTo("triggers[0].site"));
            }
            Assert.That(editor.SetTriggers(new[] { Rule(kind: (TriggerEvent)99) }, out var bad), Is.False);
            Assert.That(bad, Is.EqualTo("triggers[0].event"));
            Assert.That(editor.SetTriggers(new[] { Rule(kind: TriggerEvent.Hit, highlight: true) }, out bad), Is.False);
            Assert.That(bad, Is.EqualTo("triggers[0].highlight"));
            Assert.That(editor.CanUndo, Is.False);
            Assert.That(editor.SetTriggers(new[] { Rule(kind: TriggerEvent.Hit, site: "lost") }, out _));
            var draft = StageDraft.Parse(editor.Current.ToJson());
            Assert.That(DraftDiagnostics.Inspect(draft).Select(p => p.Code),
                Does.Contain(DraftProblemCode.MissingEntrance).And.Contain(DraftProblemCode.TriggerSite));
        }

        [TestCase("missing", false)]
        [TestCase("platform1", true)]
        public void MissingOrWrongTerrainCanBeSavedButNeverPlayed(string id, bool exists)
        {
            var doc = Bridge();
            doc["triggers"][1]["site"] = id;
            var draft = StageDraft.Parse(doc.ToString());
            var issue = DraftDiagnostics.Inspect(draft).Single();
            Assert.That((issue.Code, issue.FieldPath), Is.EqualTo((DraftProblemCode.TriggerSite, "triggers[1].site")));
            Assert.That(issue.ReferenceId, Is.EqualTo(exists ? null : id));
            Assert.That(issue.SiteId, Is.EqualTo(exists ? id : null));
            Assert.That(draft.IsPlayable, Is.False);
            Assert.Throws<InvalidDataException>(() => Stage.Parse(draft.ToJson()));
            Assert.That(StageDraft.Parse(draft.ToJson()).Triggers[1].SiteId, Is.EqualTo(id));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void RemovedGroundIdRemainsReservedUntilExplicitRebind(bool sketch)
        {
            var doc = Step44C2Maps.Sample();
            if (!sketch) doc.Remove("draftType");
            var editor = new DraftEditor(StageDraft.Parse(doc.ToString()));
            Assert.That(editor.SetTriggers(new[] { Rule(kind: TriggerEvent.Blocked, site: "ground1") }, out _));
            var before = editor.Current;
            Assert.That(new Stage(before).Tutorial.GroundSiteId, Is.EqualTo("ground1"));
            Assert.That(editor.RemoveSite(3), Is.EqualTo(RouteIssue.None));
            var removed = editor.Current;
            Assert.That(removed.Tutorial.GroundSiteId, Is.Null);
            Assert.That(removed.Triggers.Single().SiteId, Is.EqualTo("ground1"));
            editor.Undo();
            Assert.That(editor.Current, Is.SameAs(before));
            editor.Redo();
            Assert.That(editor.Current, Is.SameAs(removed));
            editor = new DraftEditor(StageDraft.Parse(removed.ToJson()).CopyAs("test:copy"));
            editor.ClearTutorial();
            Assert.That(editor.PlaceGroundOnRoad(2, 620, 270, false), Is.EqualTo(RouteIssue.None));
            Assert.That(editor.Current.Sites.Last().Id, Is.EqualTo("ground2"));
            Assert.That(editor.Current.IsPlayable, Is.False);
            Assert.That(editor.SetTriggers(new[] { Rule(kind: TriggerEvent.Blocked, site: "ground2") }, out _));
            Assert.That(Stage.Parse(editor.Current.ToJson()).Triggers.Single().SiteId, Is.EqualTo("ground2"));
        }

        [Test]
        public void ReindexSplitAndOtherPanelsPreserveRules()
        {
            var editor = new DraftEditor(StageDraft.Parse(Bridge().ToString()));
            var original = editor.Current.Triggers;
            Assert.That(editor.RemoveSite(0), Is.EqualTo(RouteIssue.None));
            Assert.That(editor.PlacePoint(PointKind.Waypoint, 500, 250, false, out int joint,
                split: new[] { 0 }), Is.EqualTo(RouteIssue.None));
            Assert.That(editor.Current.Sites[0].Point, Is.EqualTo(joint));
            Assert.That(editor.PlacePlatform(550, 400, false), Is.EqualTo(RouteIssue.None));
            Assert.That(editor.SetTutorial("bank", "wharf", "platform1", "ground1", "", "", "", "", "",
                out _), Is.EqualTo(TutorialEditIssue.None));
            Assert.That(editor.SetRules(300, new[] { "base:guard", "base:beacon" }), Is.EqualTo(StageRuleIssue.None));
            Assert.That(editor.AdoptPlan(), Is.EqualTo(PlanIssue.None));
            editor.SketchSettings("Another crossing", 18, 5);
            Assert.That(editor.Current.Triggers, Is.SameAs(original));
            var stage = Stage.Parse(editor.Current.ToJson());
            Assert.That(stage.Tutorial.GroundSiteId, Is.EqualTo(stage.Triggers[1].SiteId));
            Assert.That(stage.Network.Sites[0].Id, Is.EqualTo(stage.Triggers[1].SiteId));
        }

        [Test]
        public void CascadeDeletionKeepsTheFilterAndUndoRestoresTheBinding()
        {
            var draft = StageDraft.Parse(Bridge().ToString());
            var editor = new DraftEditor(draft);
            Assert.That(editor.DeleteRoad(0), Is.EqualTo(RouteIssue.None));
            var broken = StageDraft.Parse(editor.Current.ToJson());
            Assert.That(broken.Triggers[1].SiteId, Is.EqualTo("ground1"));
            Assert.That(DraftDiagnostics.Inspect(broken).Single(p => p.Code == DraftProblemCode.TriggerSite)
                .ReferenceId, Is.EqualTo("ground1"));
            editor.Undo();
            Assert.That(editor.Current, Is.SameAs(draft));
            Assert.That(editor.Current.IsPlayable);
            editor.Redo();
            Assert.That(editor.Current.ToJson(), Is.EqualTo(broken.ToJson()));
        }

        [Test]
        public void NeitherManualCreationNorRecommendationsCaptureDanglingIds()
        {
            var editor = new DraftEditor(StageDraft.Parse(Bridge().ToString()));
            Assert.That(editor.SetTriggers(new[] { Rule("a", TriggerEvent.Deployed, "platform1"),
                Rule("b", TriggerEvent.Blocked, "gate"), Rule("c", TriggerEvent.Hit, "tower1") }, out _));
            editor.UseAutomaticSites();
            var automatic = StageDraft.Parse(editor.Current.ToJson());
            Assert.That(automatic.Sketch.Preview.Sites.Select(s => s.Id), Does.Contain("gate").And.Contain("tower1"));
            Assert.That(DraftDiagnostics.Inspect(automatic).Count, Is.EqualTo(3));
            editor = new DraftEditor(automatic);
            Assert.That(editor.StartManualSites(true), Is.EqualTo(RouteIssue.None));
            Assert.That(editor.Current.Sites.Select(s => s.Id).Intersect(automatic.Triggers.Select(t => t.SiteId)), Is.Empty);
            Assert.That(editor.Current.Sites[0].OnRoad);
            Assert.That(editor.Current.IsPlayable, Is.False);
            editor.Undo();
            Assert.That(editor.Current, Is.SameAs(automatic));
            Assert.That(editor.PlacePlatform(550, 400, false), Is.EqualTo(RouteIssue.None));
            Assert.That(editor.Current.Sites.Single().Id, Is.EqualTo("platform2"));
            Assert.That(editor.Current.IsPlayable, Is.False);
        }
    }
}
