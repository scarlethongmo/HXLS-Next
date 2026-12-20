using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Hxls.Content;
using Hxls.Simulation;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed class Step41RulesTests
    {
        private static string Json(string name = "quay-drill") =>
            File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, name + ".json"));

        private static void RestoreDefaults(DraftEditor editor) =>
            Assert.That(editor.SetRules(StageRules.Default.InitialBalance, StageRules.Default.DefenderIds),
                Is.EqualTo(StageRuleIssue.None));

        [Test]
        public void OneAtomicEditCanonicalizesAndRejectsWithoutLosingRedo()
        {
            var grid = new DraftEditor(StageDraft.Parse(Json("tideway")));
            Assert.That(grid.Current.Rules.IsDefault);
            Assert.That(grid.SetRules(0, new[] { "base:guard" }), Is.EqualTo(StageRuleIssue.Unavailable));
            Assert.That(grid.Dirty || grid.CanUndo, Is.False);

            var e = new DraftEditor(StageDraft.BlankRoads("test:dock", "Dock", 10, 6));
            var ids = new[] { "base:beacon", "base:guard" };
            Assert.That(e.SetRules(210, ids), Is.EqualTo(StageRuleIssue.None));
            ids[0] = "base:watch";
            var saved = e.Current;
            var rules = saved.Rules;
            Assert.That(rules.DefenderIds, Is.EqualTo(new[] { "base:guard", "base:beacon" }));
            Assert.That(rules.Allows(null) || rules.Allows("base:Guard"), Is.False);
            Assert.Throws<NotSupportedException>(() => ((IList<string>)rules.DefenderIds).Clear());
            e.MarkSaved();
            e.SketchSettings("Renamed", 20, 4);
            e.Undo();
            Assert.That(e.SetRules(210, rules.DefenderIds.Reverse()), Is.EqualTo(StageRuleIssue.None));
            Assert.That(e.SetRules(-1, ids), Is.EqualTo(StageRuleIssue.InvalidBalance));
            Assert.That(e.SetRules(2401, ids), Is.EqualTo(StageRuleIssue.InvalidBalance));
            Assert.That(e.SetRules(0, null), Is.EqualTo(StageRuleIssue.EmptyRoster));
            Assert.That(e.SetRules(0, Array.Empty<string>()), Is.EqualTo(StageRuleIssue.EmptyRoster));
            Assert.That(e.SetRules(0, new string[] { null }), Is.EqualTo(StageRuleIssue.UnknownDefender));
            Assert.That(e.SetRules(0, new[] { "base:Guard" }), Is.EqualTo(StageRuleIssue.UnknownDefender));
            Assert.That(e.SetRules(0, new[] { ids[0], ids[0] }), Is.EqualTo(StageRuleIssue.DuplicateDefender));
            Assert.That(e.Current, Is.SameAs(saved));
            Assert.That(!e.Dirty && e.CanRedo);
            e.Redo();
            Assert.That(e.Current.Title, Is.EqualTo("Renamed"));
            Assert.That(e.Current.Rules, Is.SameAs(rules));
            e.Undo();
            e.Undo();
            Assert.That(e.Current.Rules.IsDefault && !e.CanUndo);
            e.Redo();
            Assert.That(e.Dirty, Is.False);
        }

        [Test]
        public void BlankToPlaytestKeepsAutomaticChoicesAndAnIndependentSnapshot()
        {
            var e = new DraftEditor(StageDraft.BlankRoads("test:dock", "Dock", 10, 6));
            Assert.That(e.SetRules(210, new[] { "base:guard" }), Is.EqualTo(StageRuleIssue.None));
            var blank = StageDraft.Parse(e.Current.ToJson());
            Assert.That(blank.Sketch.AutomaticPlan && blank.Sketch.AutomaticSites && !blank.IsPlayable);
            Assert.That(e.StartManualSites(false), Is.EqualTo(RouteIssue.None));
            var manual = StageDraft.Parse(e.Current.ToJson());
            Assert.That(manual.Sketch.AutomaticPlan && !manual.Sketch.AutomaticSites);
            Assert.That(manual.Sites, Is.Empty);
            e.UseAutomaticSites();
            Assert.That(e.PlacePoint(PointKind.Entrance, 50, 250, false, out int start), Is.EqualTo(RouteIssue.None));
            Assert.That(e.PlacePoint(PointKind.Core, 850, 250, false, out _, start), Is.EqualTo(RouteIssue.None));
            e.SketchSettings("Landing", 18, 5);
            var copy = e.Current.CopyAs("test:copy");
            var reopened = new DraftEditor(StageDraft.Parse(copy.ToJson()));
            var stage = new Stage(reopened.Current);
            var battle = new Battle(stage);
            battle.Start();
            Assert.That(reopened.Current.Sketch.AutomaticPlan && reopened.Current.Sketch.AutomaticSites);
            Assert.That(reopened.AdoptPlan(), Is.EqualTo(PlanIssue.None));
            Assert.That(reopened.SetWaveDelay(0, 15), Is.EqualTo(PlanIssue.None));
            var edited = StageDraft.Parse(reopened.Current.ToJson());
            Assert.That(!edited.Sketch.AutomaticPlan && edited.Sketch.AutomaticSites);
            Assert.That(edited.Rules.InitialBalance, Is.EqualTo(210));
            reopened.Undo();
            reopened.Undo();
            RestoreDefaults(reopened);
            var doc = JObject.Parse(reopened.Current.ToJson());
            Assert.That((int)doc["formatVersion"], Is.EqualTo(3));
            foreach (var key in new[] { "rules", "sites", "waves", "routes" }) Assert.That(doc[key], Is.Null);
            Assert.That(stage.Rules.DefenderIds, Is.EqualTo(new[] { "base:guard" }));
            Assert.That(battle.Balance, Is.EqualTo(210));
            Assert.That(battle.AllowedDefenders(SiteKind.Platform), Is.Empty);
        }

        [TestCase("twinwake")]
        [TestCase("tidegate")]
        [TestCase("bellport")]
        [TestCase("breakwater")]
        [TestCase("skyreach")]
        [TestCase("crosswind")]
        public void RulesRoundTripWithoutChangingPlanOrDepartures(string name)
        {
            var original = StageDraft.Parse(Json(name));
            var e = new DraftEditor(original);
            Assert.That(e.SetRules(2400, StageRules.Default.DefenderIds), Is.EqualTo(StageRuleIssue.None));
            Assert.That(StageDraft.TryParse(e.Current.ToJson(), out var saved, out int version));
            Assert.That(version, Is.EqualTo(8));
            Assert.That(saved.Rules.InitialBalance, Is.EqualTo(2400));
            Assert.That(saved.Plan.Waves.SelectMany(w => w.Departures),
                Is.EqualTo(original.Plan.Waves.SelectMany(w => w.Departures)));
            Assert.That(saved.Sketch?.AutomaticPlan, Is.EqualTo(original.Sketch?.AutomaticPlan));
            var reopened = new DraftEditor(saved);
            RestoreDefaults(reopened);
            Assert.That(reopened.Current.ToJson(), Is.EqualTo(original.ToJson()));

            var doc = JObject.Parse(e.Current.ToJson());
            doc["rules"]["initialBalance"] = 400;
            Assert.That(StageDraft.TryParse(doc.ToString(), out var defaults, out version));
            Assert.That(version, Is.EqualTo(8));
            Assert.That(defaults.Rules.IsDefault);
            Assert.That(defaults.ToJson(), Is.EqualTo(original.ToJson()));
        }

        [Test]
        public void FixedNetworksKeepTheirDistinctPlanShapes()
        {
            var explicitPlan = JObject.Parse(Json());
            explicitPlan.Remove("draftType");
            var e = new DraftEditor(StageDraft.Parse(explicitPlan.ToString()));
            Assert.That(e.Current.Network, Is.Not.Null);
            e.GroupSettings("Dock", 0, 0, 3, 40, 60, 16, 3);
            Assert.That(Stage.Parse(e.Current.ToJson()).Rules.InitialBalance, Is.EqualTo(210));
            explicitPlan.Remove("entrances");
            Assert.That(StageDraft.TryParse(explicitPlan.ToString(), out _), Is.False);

            var fixedMap = new DraftEditor(StageDraft.Parse(Json("twinwake")));
            Assert.That(fixedMap.SetRules(400, new[] { "base:guard" }), Is.EqualTo(StageRuleIssue.None));
            var doc = JObject.Parse(fixedMap.Current.ToJson());
            Assert.That((int)doc["formatVersion"], Is.EqualTo(8));
            Assert.That(doc["entrances"], Is.Null);
            Assert.That(doc["routes"][0]["name"], Is.Null);
            Assert.That(doc["waves"][0]["groups"][0]["pattern"], Is.Null);
            Assert.That(Stage.Parse(doc.ToString()).Rules.DefenderIds, Is.EqualTo(new[] { "base:guard" }));
        }

        private static void Reject(string json, string path, DraftProblemCode code = DraftProblemCode.InvalidData,
            string unknown = null)
        {
            Assert.That(StageDraft.TryParse(json, out var draft, out int version, out var problem), Is.False);
            Assert.That(draft, Is.Null);
            Assert.That(version, Is.Zero);
            Assert.That(problem.Code, Is.EqualTo(code));
            Assert.That(problem.FieldPath, Is.EqualTo(path));
            Assert.That(problem.ReferenceId, Is.EqualTo(unknown));
            Assert.That((problem.WaveIndex, problem.GroupIndex), Is.EqualTo((-1, -1)));
        }

        [TestCase("initialBalance", "xyz", "rules.initialBalance", DraftProblemCode.InvalidJson)]
        [TestCase("initialBalance", null, "rules.initialBalance", DraftProblemCode.InvalidJson)]
        [TestCase("initialBalance", "0, \"initialBalance\": 210", "rules.initialBalance", DraftProblemCode.InvalidData)]
        [TestCase("initialBalance", "2401", "rules.initialBalance", DraftProblemCode.InvalidData)]
        [TestCase("width", "xyz", "width", DraftProblemCode.InvalidJson)]
        [TestCase("rules", "{}, \"rules\": {}", "rules", DraftProblemCode.InvalidData)]
        [TestCase("defenders", "[], \"defenders\": []", "rules.defenders", DraftProblemCode.InvalidData)]
        [TestCase("defenders", "xyz", "rules.defenders", DraftProblemCode.InvalidJson)]
        public void ReaderFailure(string field, string value, string path, DraftProblemCode code)
        {
            var doc = JObject.Parse(Json());
            var target = doc.SelectToken(path);
            string marker = $"\"{field}\":";
            string json = doc.ToString(Newtonsoft.Json.Formatting.None);
            int start = json.IndexOf(marker, StringComparison.Ordinal) + marker.Length;
            string broken = json.Substring(0, start);
            if (value != null)
                broken += value + json.Substring(start + target.ToString(Newtonsoft.Json.Formatting.None).Length);
            Reject(broken, path, code);
        }

        [TestCase("rules")]
        [TestCase("rules.initialBalance")]
        [TestCase("rules.defenders")]
        [TestCase("waves")]
        [TestCase("routes")]
        public void MissingFieldsCannotChangeModes(string path)
        {
            var doc = JObject.Parse(Json());
            doc.SelectToken(path).Parent.Remove();
            Reject(doc.ToString(), path);
        }

        [Test]
        public void MalformedRulesGivePreciseLocations()
        {
            var doc = JObject.Parse(Json());
            var rules = doc["rules"];
            rules["defenders"][1] = "base:Beacon";
            Reject(doc.ToString(), "rules.defenders[1]", DraftProblemCode.UnknownDefender, "base:Beacon");
            rules["defenders"][1] = "base:guard";
            Reject(doc.ToString(), "rules.defenders[1]");
            rules["defenders"][1] = null;
            Reject(doc.ToString(), "rules.defenders[1]");
            var tooMany = new JArray(StageRules.Default.DefenderIds) { "base:watch" };
            foreach (var bad in new JToken[] { null, "base:guard", new JObject(), new JArray(), tooMany })
            {
                rules["defenders"] = bad;
                Reject(doc.ToString(), "rules.defenders");
            }
            rules["defenders"] = new JArray("base:guard");
            rules["extra"] = true;
            Reject(doc.ToString(), "rules.extra");
            rules["extra"].Parent.Remove();
            foreach (var bad in new JToken[] { -1, 2401, long.MaxValue, 1.5, "210", true, null })
            {
                rules["initialBalance"] = bad;
                Reject(doc.ToString(), "rules.initialBalance");
            }
            foreach (var bad in new JToken[] { null, new JArray(), false })
            {
                doc["rules"] = bad;
                Reject(doc.ToString(), "rules");
            }
        }

        [Test]
        public void LegacyBlockMigrationSurvivesRulesAndRestoresV3()
        {
            var doc = JObject.Parse(Json("twinwake"));
            doc["formatVersion"] = 2;
            doc["sites"][0]["kind"] = "block";
            doc["sites"][0]["holdTicks"] = 60;
            doc["sites"][1]["range"] = doc["sites"][2]["range"] = 205;
            Assert.That(StageDraft.TryParse(doc.ToString(), out var legacy, out int source));
            Assert.That(source, Is.EqualTo(2));
            Assert.That(legacy.Rules.IsDefault);
            string migrated = StageDraft.Parse(Json("twinwake")).ToJson();
            Assert.That(legacy.ToJson(), Is.EqualTo(migrated));
            doc["rules"] = JObject.Parse(Json())["rules"];
            Reject(doc.ToString(), "rules");

            var e = new DraftEditor(legacy);
            Assert.That(e.SetRules(120, new[] { "base:beacon" }), Is.EqualTo(StageRuleIssue.None));
            Assert.That(StageDraft.TryParse(e.Current.ToJson(), out var saved, out source));
            Assert.That(source, Is.EqualTo(8));
            Assert.That(saved.Rules.InitialBalance, Is.EqualTo(120));
            Assert.That(saved.Rules.DefenderIds, Is.EqualTo(new[] { "base:beacon" }));
            var reopened = new DraftEditor(saved);
            RestoreDefaults(reopened);
            Assert.That(reopened.Current.ToJson(), Is.EqualTo(migrated));
        }

        [Test]
        public void BrokenRoadCanBeSavedReopenedAndReconnectedWithRules()
        {
            var e = new DraftEditor(StageDraft.Parse(Json("tidegate")));
            Assert.That(e.SetRules(0, new[] { "base:watch" }), Is.EqualTo(StageRuleIssue.None));
            Assert.That(e.DeleteRoad(0), Is.EqualTo(RouteIssue.None));
            var broken = StageDraft.Parse(e.Current.ToJson());
            Assert.That(broken.IsPlayable, Is.False);
            Assert.Throws<InvalidDataException>(() => new Stage(broken));
            Assert.That(broken.Sketch.AutomaticPlan && !broken.Sketch.AutomaticSites);
            Assert.That(broken.Sketch.Roads, Is.Empty);
            Assert.That(broken.Sites.Single().Id, Is.EqualTo("tower"));
            var reopened = new DraftEditor(broken);
            Assert.That(reopened.Connect(broken.Sketch.Entrances.Single(), broken.Sketch.Core), Is.EqualTo(RouteIssue.None));
            var stage = Stage.Parse(reopened.Current.ToJson());
            Assert.That(stage.Rules.InitialBalance, Is.Zero);
            Assert.That(stage.Rules.DefenderIds, Is.EqualTo(new[] { "base:watch" }));
        }

        [TestCase("tideway")]
        [TestCase("twinwake")]
        [TestCase("bellport")]
        [TestCase("breakwater")]
        [TestCase("skyreach")]
        [TestCase("crosswind")]
        public void LegacyFieldsStayClosed(string name)
        {
            var doc = JObject.Parse(Json(name));
            doc["rules"] = JObject.Parse(Json())["rules"];
            Reject(doc.ToString(), "rules");
        }
    }
}
