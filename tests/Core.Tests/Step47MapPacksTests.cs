using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Hxls.Content;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed class Step47MapPacksTests
    {
        private static readonly string Root = Path.GetFullPath(Path.Combine(
            TestContext.CurrentContext.TestDirectory, "../../../../../"));
        private static readonly string Samples = Path.Combine(Root, "content", "step47");

        private static JObject Map() =>
            JObject.Parse(File.ReadAllText(Path.Combine(Samples, "maps", "jetty-shoal.json")));

        private static JObject Legacy(string name) => JObject.Parse(File.ReadAllText(name == "twinwake"
            ? Path.Combine(Root, "content", "base", "stages", name + ".json")
            : Path.Combine(Root, "examples", name + ".json")));

        private static PackText Pack(string id)
        {
            string path = Path.Combine(Samples, "packs", id);
            return new PackText(id, File.ReadAllText(Path.Combine(path, "pack.json")),
                File.ReadAllText(Path.Combine(path, "pack.sha256")).TrimEnd('\n'));
        }

        private static PackText Repack(JObject data)
        {
            string text = data.ToString(Formatting.None) + "\n";
            string digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
            return new PackText((string)data["id"], text, digest);
        }

        private static UnitCatalog Load(params PackText[] packs)
        {
            var catalog = UnitCatalog.Load(packs, out var issues);
            Assert.That(issues, Is.Empty, string.Join(", ", issues.Select(i => i.FieldPath + " " + i.Message)));
            return catalog;
        }

        private static UnitCatalog Both() => Load(Pack("shoal"), Pack("jetty"));

        private static StageDraft Read(JObject doc, UnitCatalog catalog, int version = 11)
        {
            Assert.That(StageDraft.TryParse(doc.ToString(), catalog, out var draft, out int source, out var issue),
                Is.True, $"{issue?.Code} {issue?.FieldPath}");
            Assert.That(issue, Is.Null);
            Assert.That(source, Is.EqualTo(version));
            Assert.That(draft.Catalog, Is.SameAs(catalog));
            return draft;
        }

        private static DraftProblem Reject(string json, UnitCatalog catalog, string path,
            DraftProblemCode code = DraftProblemCode.InvalidData, string id = null, int version = 0)
        {
            Assert.That(StageDraft.TryParse(json, catalog, out var draft, out int source, out var issue), Is.False, path);
            Assert.That(draft, Is.Null);
            Assert.That(source, Is.Zero);
            Assert.That((issue.Code, issue.FieldPath, issue.ReferenceId, issue.ExpectedPackVersion),
                Is.EqualTo((code, path, id, version)));
            return issue;
        }

        [TestCase(true)]
        [TestCase(false)]
        public void MixedMapKeepsTheExactRosterAndBothSpawnDefinitions(bool sketch)
        {
            var doc = Map();
            if (!sketch) doc.Remove("draftType");
            var catalog = Both();
            var draft = Read(doc, catalog);
            string saved = draft.ToJson();
            Assert.That(JToken.DeepEquals(doc, JObject.Parse(saved)));
            Assert.That(StageDraft.Parse(saved, catalog).ToJson(), Is.EqualTo(saved));
            var stage = Stage.Parse(saved, catalog);
            Assert.That(stage.Catalog, Is.SameAs(catalog));
            Assert.That(stage.RequiredPackages, Is.EqualTo(catalog.Packages));
            Assert.Throws<NotSupportedException>(() => ((IList<PackReference>)stage.RequiredPackages).Clear());
            Assert.That(stage.Rules.IsDefault, Is.False);
            Assert.That(stage.Rules.DefenderIds, Is.EqualTo(new[] { "base:guard", "base:beacon", "jetty:guard", "jetty:lamp" }));
            Assert.That(stage.Rules.InitialBalance, Is.EqualTo(StageRules.Default.InitialBalance));
            Assert.That(catalog.TryGetDefender("jetty:lamp", out var lamp));
            Assert.That(catalog.TryGetDefender("jetty:guard", out var guard));
            Assert.That(lamp.Price + guard.Price, Is.LessThanOrEqualTo(stage.Rules.InitialBalance));
            Assert.That(stage.Network.Sites.Single(s => s.Id == "platform1").Kind, Is.EqualTo(lamp.Terrain));
            Assert.That(stage.Network.Sites.Single(s => s.Id == "ground1").Kind, Is.EqualTo(guard.Terrain));
            Assert.That(catalog.TryGetEnemy("shoal:guard", out var light));
            Assert.That(catalog.TryGetEnemy("shoal:iron", out var heavy));
            Assert.That(stage.Network.Waves.SelectMany(w => w.Departures).Select(d => d.Enemy),
                Is.EqualTo(new[] { light, heavy }));
            Assert.That(stage.Triggers.Single().Event, Is.EqualTo(TriggerEvent.Started));
            Assert.That(stage.Triggers.Single().Pause, Is.False);
        }

        [TestCase("jetty")]
        [TestCase("shoal")]
        public void OnlyTheUsedPackIsNeededAtReopen(string id)
        {
            var catalog = Both();
            var editor = new DraftEditor(Read(Legacy("trigger-bridge"), catalog, 10));
            Assert.That(editor.SetTriggers(Array.Empty<TriggerRule>(), out _));
            string original = editor.Current.ToJson();
            if (id == "jetty")
                Assert.That(editor.SetRules(400, catalog.Defenders.Select(d => d.Id)), Is.EqualTo(StageRuleIssue.None));
            else
            {
                Assert.That(editor.SetGroupEnemy(0, 0, "shoal:guard"), Is.EqualTo(PlanIssue.None));
                Assert.That(editor.AddGroup(0, 0), Is.EqualTo(PlanIssue.None));
            }
            var doc = JObject.Parse(editor.Current.ToJson());
            Assert.That(doc["requires"].Select(p => (string)p["id"]), Is.EqualTo(new[] { id }));
            Assert.That(doc["triggers"], Is.Empty);
            Assert.That(doc["tutorial"], Is.Null);
            var single = Load(Pack(id));
            var reopened = Read(doc, single);
            Assert.That(reopened.ToJson(), Is.EqualTo(editor.Current.ToJson()));
            Assert.That(new Stage(reopened).RequiredPackages.Single(), Is.SameAs(single.Packages.Single()));
            editor = new DraftEditor(reopened);
            if (id == "jetty")
            {
                Assert.That(doc["waves"], Is.Null);
                Assert.That(reopened.Rules.DefenderIds, Is.EqualTo(single.Defenders.Select(d => d.Id)));
                Assert.That(editor.SetRules(400, StageRules.Default.DefenderIds), Is.EqualTo(StageRuleIssue.None));
            }
            else
            {
                Assert.That(reopened.Rules, Is.SameAs(StageRules.Default));
                Assert.That(doc.SelectTokens("waves[*].groups[*].enemy").Values<string>(),
                    Is.EqualTo(new[] { "shoal:guard", "base:raider" }));
                Assert.That(editor.UseAutomaticPlan(), Is.EqualTo(PlanIssue.None));
            }
            Assert.That(editor.Current.ToJson(), Is.EqualTo(original));
        }

        [Test]
        public void CopyUndoRedoAndLastRemovalRestoreTheSmallestFormat()
        {
            var catalog = Both();
            var source = Read(Map(), catalog);
            var copy = source.CopyAs("local:other");
            var stage = new Stage(copy);
            var editor = new DraftEditor(copy);
            Assert.That(editor.SetRules(400, StageRules.Default.DefenderIds), Is.EqualTo(StageRuleIssue.None));
            var onlyB = editor.Current;
            Assert.That(Stage.Parse(onlyB.ToJson(), Load(Pack("shoal"))).RequiredPackages.Single().Id, Is.EqualTo("shoal"));
            Assert.That(editor.SetGroupEnemy(0, 0, "base:brute"), Is.EqualTo(PlanIssue.None));
            var last = editor.Current;
            Assert.That(editor.DeleteWave(1), Is.EqualTo(PlanIssue.None));
            var legacy = editor.Current;
            var doc = JObject.Parse(legacy.ToJson());
            Assert.That(doc["requires"], Is.Null);
            Assert.That((int)doc["formatVersion"], Is.EqualTo(10));
            Assert.That(Stage.Parse(legacy.ToJson()).RequiredPackages, Is.Empty);
            editor.Undo();
            Assert.That(editor.Current, Is.SameAs(last));
            Assert.That(Stage.Parse(last.ToJson(), catalog).RequiredPackages.Single().Id, Is.EqualTo("shoal"));
            editor.Undo();
            editor.Undo();
            Assert.That(editor.Current, Is.SameAs(copy));
            Assert.That(editor.Current.Catalog, Is.SameAs(catalog));
            Assert.That(editor.Current.Id, Is.EqualTo("local:other"));
            Assert.That(stage.RequiredPackages, Is.EqualTo(catalog.Packages));
            Assert.That(stage.Network.Waves[0].Groups[0].EnemyId, Is.EqualTo("shoal:guard"));
            Assert.That(JToken.DeepEquals(Map(), JObject.Parse(source.ToJson())));
            editor.Redo();
            Assert.That(editor.Current, Is.SameAs(onlyB));
            editor.Redo();
            editor.Redo();
            Assert.That(editor.Current, Is.SameAs(legacy));
            Assert.That(editor.SetTriggers(Array.Empty<TriggerRule>(), out _));
            Assert.That((int)JObject.Parse(editor.Current.ToJson())["formatVersion"], Is.EqualTo(7));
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
        [TestCase("trigger-bridge", 10)]
        public void LegacyInputsStayClosedAndRoadCopiesRoundTripThroughV11(string name, int version)
        {
            var catalog = Both();
            var doc = Legacy(name);
            string original = StageDraft.Parse(doc.ToString()).ToJson();
            if (version == 2)
            {
                doc["formatVersion"] = 2;
                doc["sites"][0]["kind"] = "block";
                doc["sites"][0]["holdTicks"] = 60;
                doc["sites"][1]["range"] = doc["sites"][2]["range"] = 205;
            }
            var draft = Read(doc, catalog, version);
            Assert.That(draft.ToJson(), Is.EqualTo(original));
            Assert.That(new Stage(draft).RequiredPackages, Is.Empty);
            doc["requires"] = Map()["requires"];
            Reject(doc.ToString(), catalog, "requires");
            doc.Remove("requires");
            if (version >= 8)
            {
                var previous = doc["rules"]["defenders"][0];
                doc["rules"]["defenders"][0] = "jetty:guard";
                Reject(doc.ToString(), catalog, "rules.defenders[0]", DraftProblemCode.UnknownDefender, "jetty:guard");
                doc["rules"]["defenders"][0] = previous;
            }
            if (version >= 7 && doc["waves"] != null)
            {
                doc["waves"][0]["groups"][0]["enemy"] = "shoal:guard";
                Reject(doc.ToString(), catalog, "waves[0].groups[0].enemy", DraftProblemCode.UnknownEnemy, "shoal:guard");
            }
            var editor = new DraftEditor(draft.CopyAs("local:upgrade"));
            var before = editor.Current;
            var result = editor.SetRules(draft.Rules.InitialBalance, draft.Rules.DefenderIds.Append("jetty:lamp"));
            if (version == 1)
            {
                Assert.That(result, Is.EqualTo(StageRuleIssue.Unavailable));
                Assert.That(editor.Current, Is.SameAs(before));
                return;
            }
            Assert.That(result, Is.EqualTo(StageRuleIssue.None));
            var upgraded = JObject.Parse(editor.Current.ToJson());
            var single = Load(Pack("jetty"));
            var reopened = Read(upgraded, single);
            Assert.That(reopened.IsPlayable);
            Assert.That(reopened.Tutorial != null, Is.EqualTo(version == 9));
            Assert.That(reopened.Plan.Waves.SelectMany(w => w.Departures),
                Is.EqualTo(draft.Plan.Waves.SelectMany(w => w.Departures)));
            Assert.That(reopened.ToJson(), Is.EqualTo(editor.Current.ToJson()));
            editor = new DraftEditor(reopened);
            Assert.That(editor.SetRules(draft.Rules.InitialBalance, draft.Rules.DefenderIds), Is.EqualTo(StageRuleIssue.None));
            Assert.That(editor.Current.ToJson(), Is.EqualTo(before.ToJson()));
        }

        [Test]
        public void IncompleteAutomaticSketchRetainsDependenciesAndStillCannotStart()
        {
            var catalog = Both();
            var editor = new DraftEditor(StageDraft.BlankRoads("test:docks", "Docks", 10, 6).WithCatalog(catalog));
            Assert.That(editor.SetRules(400, new[] { "jetty:guard" }), Is.EqualTo(StageRuleIssue.None));
            var draft = Read(JObject.Parse(editor.Current.ToJson()), Load(Pack("jetty")));
            Assert.That(draft.Sketch.AutomaticPlan && draft.Sketch.AutomaticSites);
            Assert.That(draft.IsPlayable, Is.False);
            Assert.That(draft.ToJson(), Is.EqualTo(editor.Current.ToJson()));
            Assert.Throws<InvalidDataException>(() => Stage.Parse(draft.ToJson(), catalog));
        }

        [TestCase("jetty", 0, DraftProblemCode.MissingPack)]
        [TestCase("shoal", 1, DraftProblemCode.MissingPack)]
        [TestCase("jetty", 0, DraftProblemCode.PackVersionMismatch)]
        [TestCase("shoal", 1, DraftProblemCode.PackVersionMismatch)]
        [TestCase("jetty", 0, DraftProblemCode.PackDigestMismatch)]
        [TestCase("shoal", 1, DraftProblemCode.PackDigestMismatch)]
        public void IncompatibleInstallationRejectsBothEntrancesUntilRestored(string id, int index, DraftProblemCode code)
        {
            var doc = Map();
            string json = doc.ToString();
            var reference = doc["requires"][index];
            int expected = (int)reference["version"];
            var packs = new List<PackText> { Pack(id == "jetty" ? "shoal" : "jetty") };
            if (code != DraftProblemCode.MissingPack)
            {
                var changed = JObject.Parse(Pack(id).Json);
                if (code == DraftProblemCode.PackVersionMismatch) changed["version"] = expected + 1;
                else changed[id == "jetty" ? "defenders" : "enemies"][0]["nameEn"] = "Revised";
                packs.Add(Repack(changed));
            }
            var installed = Load(packs.ToArray());
            Reject(json, installed, reference.Path, code, id, expected);
            foreach (var error in new[]
            {
                Assert.Throws<InvalidDataException>(() => StageDraft.Parse(json, installed)),
                Assert.Throws<InvalidDataException>(() => Stage.Parse(json, installed))
            })
            {
                var issue = (DraftProblem)error.Data[typeof(DraftProblem)];
                Assert.That((issue.Code, issue.FieldPath, issue.ReferenceId, issue.ExpectedPackVersion),
                    Is.EqualTo((code, reference.Path, id, expected)));
            }
            Assert.That(StageDraft.TryParse(json, out _, out _, out var missing), Is.False);
            Assert.That(missing.Code, Is.EqualTo(DraftProblemCode.MissingPack));
            Assert.Throws<InvalidDataException>(() => Stage.Parse(json));
            var restored = Both();
            Assert.That(JToken.DeepEquals(doc, JObject.Parse(StageDraft.Parse(json, restored).ToJson())));
            Assert.That(Stage.Parse(json, restored).RequiredPackages, Is.EqualTo(restored.Packages));
        }

        [Test]
        public void DirectAndTransitiveReferencesDetermineTheWholeSortedClosure()
        {
            PackText DefenderPack(string id, PackText dependency = null)
            {
                var data = JObject.Parse(Pack("jetty").Json.Replace("jetty:", id + ":"));
                data["id"] = id;
                if (dependency != null)
                    ((JArray)data["dependencies"]).Add(new JObject
                    {
                        ["id"] = dependency.Label, ["version"] = 1, ["sha256"] = dependency.Sha256
                    });
                return Repack(data);
            }
            var leaf = DefenderPack("anchor");
            var middle = DefenderPack("pier", leaf);
            var top = DefenderPack("mast", middle);
            var catalog = Load(top, middle, Pack("shoal"), leaf, Pack("jetty"));
            var editor = new DraftEditor(Read(Legacy("trigger-bridge"), catalog, 10));
            Assert.That(editor.SetRules(400, new[] { "mast:lamp", "mast:guard" }), Is.EqualTo(StageRuleIssue.None));
            var doc = JObject.Parse(editor.Current.ToJson());
            var requires = (JArray)doc["requires"];
            Assert.That(requires.Select(p => (string)p["id"]), Is.EqualTo(new[] { "anchor", "mast", "pier" }));
            Assert.That(requires.Select(p => (string)p["sha256"]), Is.EqualTo(new[] { leaf.Sha256, top.Sha256, middle.Sha256 }));
            var minimal = Load(middle, top, leaf);
            Assert.That(Stage.Parse(doc.ToString(), minimal).RequiredPackages, Is.EqualTo(minimal.Packages));
            Assert.That(Read(doc, minimal).ToJson(), Is.EqualTo(editor.Current.ToJson()));
            requires.RemoveAt(0);
            Reject(doc.ToString(), catalog, "rules.defenders[0]", DraftProblemCode.UnknownReference, "anchor");
        }

        [Test]
        public void MissingOrUnusedDeclarationsAreRejectedEvenWithAllUnitsInstalled()
        {
            var catalog = Both();
            var doc = Map();
            doc["requires"][0].Remove();
            Reject(doc.ToString(), catalog, "rules.defenders[2]", DraftProblemCode.UnknownReference, "jetty");
            doc = Map();
            doc["requires"][1].Remove();
            var issue = Reject(doc.ToString(), catalog, "waves[0].groups[0].enemy", DraftProblemCode.UnknownReference, "shoal");
            Assert.That((issue.WaveIndex, issue.GroupIndex), Is.EqualTo((0, 0)));
            doc = Map();
            doc["rules"]["defenders"] = new JArray("base:guard");
            Reject(doc.ToString(), catalog, "requires[0]", id: "jetty");
            doc["requires"][0].Remove();
            foreach (var wave in doc["waves"]) wave["groups"][0]["enemy"] = "base:raider";
            Reject(doc.ToString(), catalog, "requires[0]", id: "shoal");
        }

        [TestCase("requires")]
        [TestCase("rules")]
        [TestCase("triggers")]
        public void RequiredListsAndRulesCannotBeAbsentOrNull(string key)
        {
            var catalog = Both();
            var doc = Map();
            doc[key] = null;
            Reject(doc.ToString(), catalog, key);
            doc.Remove(key);
            Reject(doc.ToString(), catalog, key);
        }

        [Test]
        public void RequirementsAreNonemptyBoundedClosedUniqueAndOrdered()
        {
            var catalog = Both();
            void BadList(JToken value, string path)
            {
                var doc = Map();
                doc["requires"] = value;
                Reject(doc.ToString(), catalog, path);
            }
            var refs = (JArray)Map()["requires"];
            BadList(new JObject(), "requires");
            BadList(new JArray(), "requires");
            BadList(new JArray(Enumerable.Repeat(refs[0], 17)), "requires");
            BadList(new JArray(JValue.CreateNull()), "requires[0]");
            BadList(new JArray(refs.Reverse()), "requires[1].id");
            BadList(new JArray(refs[0], refs[0]), "requires[1].id");
            var bad = Map();
            bad["requires"][0]["path"] = "jetty";
            Reject(bad.ToString(), catalog, "requires[0].path");
            var json = Map().ToString(Formatting.None);
            Reject("{\"requires\":[]," + json.Substring(1), catalog, "requires");
            foreach (string key in new[] { "id", "version", "sha256" })
            {
                var row = refs[0].ToString(Formatting.None);
                Reject(json.Replace(row, "{\"" + key + "\":null," + row.Substring(1)), catalog, "requires[0]." + key);
                var missing = Map();
                ((JObject)missing["requires"][1]).Remove(key);
                Reject(missing.ToString(), catalog, "requires[1]." + key);
            }
        }

        [Test]
        public void RequirementTokensKeepStrictTypesAndExactBounds()
        {
            var catalog = Both();
            void Invalid(string key, params JToken[] values)
            {
                foreach (var value in values)
                {
                    var doc = Map();
                    doc["requires"][0][key] = value;
                    Reject(doc.ToString(), catalog, "requires[0]." + key);
                }
            }
            Invalid("id", false, "", "base", "local", "examples", "Jetty", "jetty\n", "a.b", new string('a', 25));
            Invalid("version", null, -1, 0, 1.5, "1", true, (long)int.MaxValue + 1);
            Invalid("sha256", 0, null, new string('0', 63), new string('A', 64), new string('0', 64) + "\n");
            var max = Map();
            max["requires"][0]["version"] = int.MaxValue;
            Reject(max.ToString(), catalog, "requires[0]", DraftProblemCode.PackVersionMismatch, "jetty", int.MaxValue);
            Reject("{\"requires\":[{\"id\":!", catalog, "requires[0].id", DraftProblemCode.InvalidJson);
        }

        [Test]
        public void WrongSideUnknownEnemyAndDisplayGroupCannotReplaceDefinitions()
        {
            var catalog = Both();
            var doc = Map();
            doc["rules"]["defenders"][2] = "shoal:guard";
            Reject(doc.ToString(), catalog, "rules.defenders[2]", DraftProblemCode.UnknownDefender, "shoal:guard");
            doc = Map();
            foreach (string id in new[] { "jetty:guard", "shoal:skiff", "shoal:missing", "guard", "Shoal:iron" })
            {
                doc["waves"][1]["groups"][0]["enemy"] = id;
                var issue = Reject(doc.ToString(), catalog, "waves[1].groups[0].enemy", DraftProblemCode.UnknownEnemy, id);
                Assert.That((issue.WaveIndex, issue.GroupIndex, issue.RouteId), Is.EqualTo((1, 0, "crossing")));
            }
            ((JObject)doc["waves"][1]["groups"][0]).Remove("enemy");
            Reject(doc.ToString(), catalog, "waves[1].groups[0].enemy", DraftProblemCode.InvalidGroup);
        }

        [Test]
        public void EnemyTerrainIsCheckedInTheEditorAndAtLoad()
        {
            var catalog = Both();
            var editor = new DraftEditor(Read(Legacy("crosswind"), catalog, 7));
            Assert.That(editor.SetGroupEnemy(0, 1, "shoal:iron"), Is.EqualTo(PlanIssue.EnemyRouteMismatch));
            Assert.That(editor.CanUndo, Is.False);
            Assert.That(editor.SetGroupEnemy(0, 0, "shoal:iron"), Is.EqualTo(PlanIssue.None));
            var doc = JObject.Parse(editor.Current.ToJson());
            Assert.That(new Stage(Read(doc, catalog)).Network.Waves[0].Groups[1].Enemy, Is.SameAs(EnemyCatalog.Glider));
            doc["waves"][0]["groups"][1]["enemy"] = "shoal:guard";
            var issue = Reject(doc.ToString(), catalog, "waves[0].groups[1].enemy", DraftProblemCode.EnemyRouteMismatch);
            Assert.That((issue.WaveIndex, issue.GroupIndex, issue.RouteId), Is.EqualTo((0, 1, "arc")));
            doc = Map();
            doc["waves"][0]["groups"][0]["enemy"] = "base:glider";
            Reject(doc.ToString(), catalog, "waves[0].groups[0].enemy", DraftProblemCode.EnemyRouteMismatch);
        }
    }
}
