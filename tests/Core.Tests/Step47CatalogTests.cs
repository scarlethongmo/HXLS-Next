using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Hxls.Content;
using Hxls.Simulation;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed class Step47CatalogTests
    {
        private static JObject Land(string id = "jetty") => JObject.Parse(@"{
            'formatVersion':1,'id':'jetty','version':1,'dependencies':[],'enemies':[],
            'defenders':[
                {'id':'jetty:guard','nameZh':'护堤手','nameEn':'Jetty Guard','role':'duelist','price':90,'holdTicks':0,
                 'stats':{'health':12,'power':1,'range':0,'radius':20,'speed':0,'interval':27,'windup':3,'air':false}},
                {'id':'jetty:lamp','nameZh':'岸灯塔','nameEn':'Shore Lamp','role':'tower','price':130,'holdTicks':0,
                 'stats':{'health':8,'power':1,'range':260,'radius':20,'speed':0,'interval':20,'windup':2,'air':false}}
            ]}".Replace("jetty", id));

        private static JObject Sea() => JObject.Parse(@"{
            'formatVersion':1,'id':'shoal','version':1,'dependencies':[],'defenders':[],
            'enemies':[
                {'id':'shoal:guard','groupId':'shoal:skiff','nameZh':'浅滩艇 · 轻型','nameEn':'Skiff · Light',
                 'stats':{'health':5,'power':1,'range':60,'radius':20,'speed':100,'interval':30,'windup':5,'air':false}},
                {'id':'shoal:iron','groupId':'shoal:skiff','nameZh':'浅滩艇 · 重型','nameEn':'Skiff · Heavy',
                 'stats':{'health':12,'power':2,'range':60,'radius':20,'speed':70,'interval':36,'windup':5,'air':false}}
            ]}");

        private static string Map => @"{
            'formatVersion':7,'id':'test:pier','title':'Pier','width':10,'height':6,'health':4,'travelTicks':16,
            'entrances':['entry'],'core':'core',
            'points':[{'id':'entry','x':100,'y':400},{'id':'core','x':900,'y':400},{'id':'mast','x':500,'y':200}],
            'roads':[{'id':'pier','from':'entry','to':'core'}],
            'sites':[{'id':'gate','kind':'ground','road':'pier','along':5000},
                     {'id':'tower','kind':'platform','point':'mast'}],
            'routes':[{'id':'walk','name':'Walk','roads':['pier']},
                      {'id':'fly','name':'Fly','air':{'entry':'entry','controls':[]}}],
            'waves':[{'delay':0,'groups':[
                {'route':'walk','enemy':'base:raider','count':2,'interval':45,'delay':0,'pattern':'pairs'},
                {'route':'fly','enemy':'base:striker','count':1,'interval':45,'delay':0,'pattern':'single'}
            ]}]}".Replace('\'', '"');

        private static PackText Pack(JObject row, string label = "source") =>
            Pack(row.ToString(Formatting.None) + "\n", label);

        private static PackText Pack(string text, string label = "source") =>
            new PackText(label, text, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant());

        private static JObject Dependency(string id, PackText source = null, int version = 1) =>
            new JObject { ["id"] = id, ["version"] = version, ["sha256"] = source?.Sha256 ?? new string('0', 64) };

        private static PackText Depends(string id, params JObject[] dependencies)
        {
            var root = Land(id);
            root["dependencies"] = new JArray(dependencies);
            return Pack(root, id);
        }

        private static UnitCatalog Load(params PackText[] sources)
        {
            var catalog = UnitCatalog.Load(sources, out var issues);
            Assert.That(issues.Select(x => $"{x.Label} {x.Code} {x.FieldPath} {x.Message}"), Is.Empty);
            return catalog;
        }

        [Test]
        public void BundledPackKeepsItsIdentityWithAnExistingCopyAndAConflictingCopy()
        {
            var bundled = Pack(Land(), "bundled");
            var identical = Pack(bundled.Json, "existing");
            var changed = Land();
            changed["version"] = 2;
            var dependent = Depends("delta", Dependency("jetty", bundled));

            var catalog = UnitCatalog.Load(new[] { identical, Pack(changed, "newer"), dependent }, bundled, out var issues);

            Assert.That(catalog.Packages.Select(p => p.Id), Is.EqualTo(new[] { "delta", "jetty" }));
            Assert.That(catalog.Packages.Single(p => p.Id == "jetty").Sha256, Is.EqualTo(bundled.Sha256));
            Assert.That(issues.Single().Code, Is.EqualTo("BundledPackageConflict"));
            Assert.That(issues.Single().Label, Is.EqualTo("newer"));
        }

        [TestCase(16)]
        [TestCase(17)]
        public void BundledPackDoesNotUseAnExternalPackSlot(int count)
        {
            var bundled = Pack(Land(), "bundled");
            var files = Enumerable.Range(0, count).Select(i => Pack(Land("addon" + i)));

            var catalog = UnitCatalog.Load(files, bundled, out var issues);

            Assert.That(catalog.Packages.Count, Is.EqualTo(count == 16 ? 17 : 1));
            Assert.That(catalog.Packages.Single(p => p.Id == "jetty").Sha256, Is.EqualTo(bundled.Sha256));
            Assert.That(issues.Select(i => i.Code), Is.EqualTo(count == 16 ? Array.Empty<string>() : new[] { "PackLimit" }));
        }

        private static void Reject(PackText source, string code = null, string path = null)
        {
            var catalog = UnitCatalog.Load(new[] { source }, out var issues);
            Assert.That(catalog, Is.SameAs(UnitCatalog.BuiltIn), path ?? code);
            Assert.That(issues, Has.Count.EqualTo(1));
            Assert.That(issues[0].Label, Is.EqualTo(source.Label));
            Assert.That(issues[0].Message, Is.Not.Empty);
            if (code != null) Assert.That(issues[0].Code, Is.EqualTo(code), path);
            if (path != null) Assert.That(issues[0].FieldPath, Is.EqualTo(path));
        }

        [Test]
        public void BaseOrderNamesIdentityStatsAndPricesMatchTheGame()
        {
            var catalog = Load();
            Assert.That(catalog, Is.SameAs(UnitCatalog.BuiltIn));
            Assert.That(catalog.Packages, Is.Empty);
            Assert.That(catalog.Defenders.Select(d => d.Id), Is.EqualTo(StageRules.Default.DefenderIds));
            Assert.That(catalog.Defenders.Select(d => d.NameZh), Is.EqualTo(new[] { "迟滞陷阱", "决斗员", "信标塔", "瞭望塔" }));
            Assert.That(catalog.Defenders.Select(d => d.NameEn), Is.EqualTo(new[] { "Snare", "Duelist", "Beacon", "Watchtower" }));
            var originals = new[] { Roster.Snare, Roster.Guard, Roster.Beacon, Roster.Watch };
            Assert.That(catalog.Defenders.Select(d => d.Id), Is.EqualTo(originals.Select(d => d.Id)));
            static int[] Stats(UnitStats s) => new[] { s.MaxHealth, s.AttackPower, s.AttackRange, s.CollisionRadius,
                s.MoveSpeed, s.AttackIntervalTicks, s.WindupTicks, s.IsAir ? 1 : 0 };
            foreach (var original in originals)
            {
                Assert.That(catalog.TryGetDefender(original.Id, out var unit));
                Assert.That(BattleEconomy.TryGetPrice(original.Id, out int price));
                Assert.That((unit.Price, unit.HoldTicks, unit.Terrain, unit.Kind.ToString()),
                    Is.EqualTo((price, original.HoldTicks, original.Terrain, original.Role.ToString())));
                Assert.That(Stats(unit.Stats), Is.EqualTo(Stats(original.Stats)));
            }
            Assert.That(catalog.Enemies, Is.EqualTo(EnemyCatalog.All));
            Assert.That(catalog.Enemies.Select(e => e.NameZh), Is.EqualTo(new[] { "突袭兵", "重装兵", "滑翔机", "攻击机" }));
            Assert.That(catalog.Enemies.Select(e => e.NameEn), Is.EqualTo(new[] { "Raider", "Brute", "Glider", "Striker" }));
            foreach (var original in EnemyCatalog.All)
            {
                Assert.That(catalog.TryGetEnemy(original.Id, out var unit));
                Assert.That(unit, Is.SameAs(original));
                Assert.That(unit.GroupId, Is.EqualTo(unit.Id));
            }
        }

        [Test]
        public void IndependentPacksKeepFullIdsGroupsAuthorOrderAndCanonicalBaseObjects()
        {
            var land = Pack(Land(), "z");
            var sea = Pack(Sea(), "a");
            var onlyLand = Load(land);
            var onlySea = Load(sea);
            Assert.That(onlyLand.Enemies, Is.EqualTo(EnemyCatalog.All));
            Assert.That(onlySea.Defenders, Is.EqualTo(UnitCatalog.BuiltIn.Defenders));
            var extra = Land("cove");
            extra["defenders"] = new JArray(extra["defenders"].Reverse());
            var catalog = Load(sea, land, Pack(extra, "x"));
            Assert.That(catalog.Packages.Select(p => p.Id), Is.EqualTo(new[] { "cove", "jetty", "shoal" }));
            Assert.That(catalog.Defenders.Skip(4).Select(d => d.Id),
                Is.EqualTo(new[] { "cove:lamp", "cove:guard", "jetty:guard", "jetty:lamp" }));
            Assert.That(catalog.Enemies.Skip(4).Select(e => e.Id), Is.EqualTo(new[] { "shoal:guard", "shoal:iron" }));
            Assert.That(catalog.TryGetDefender("jetty:guard", out var guard));
            Assert.That(catalog.TryGetDefender("jetty:lamp", out var lamp));
            Assert.That((guard.Kind, guard.Terrain, guard.Price, guard.Stats.MaxHealth, guard.NameZh),
                Is.EqualTo((DefenderKind.Duelist, SiteKind.Ground, 90, 12, "护堤手")));
            Assert.That((lamp.Kind, lamp.Terrain, lamp.Price, lamp.NameEn),
                Is.EqualTo((DefenderKind.Tower, SiteKind.Platform, 130, "Shore Lamp")));
            Assert.That(catalog.TryGetEnemy("shoal:guard", out var light));
            Assert.That(catalog.TryGetEnemy("shoal:iron", out var heavy));
            Assert.That((light.GroupId, heavy.GroupId, light.Stats.MaxHealth, heavy.Stats.MaxHealth,
                light.Stats.MoveSpeed, heavy.Stats.MoveSpeed), Is.EqualTo(("shoal:skiff", "shoal:skiff", 5, 12, 100, 70)));
            Assert.That(catalog.TryGetEnemy("shoal:skiff", out _) || catalog.TryGetEnemy("jetty:guard", out _) ||
                catalog.TryGetDefender("shoal:guard", out _) || catalog.TryGetDefender("guard", out _) ||
                catalog.TryGetDefender("Jetty:guard", out _) || catalog.TryGetDefender(null, out _) ||
                EnemyCatalog.TryGet("shoal:guard", out _) || UnitCatalog.BuiltIn.TryGetDefender("jetty:guard", out _), Is.False);
            Assert.That(catalog.Defenders.Take(4), Is.EqualTo(UnitCatalog.BuiltIn.Defenders));
            Assert.That(catalog.Enemies.Take(4), Is.EqualTo(EnemyCatalog.All));
        }

        [Test]
        public void CatalogAndTransitiveClosureAreFrozenAndUseExactReferences()
        {
            var foundation = Pack(Land("pier"));
            var middle = Depends("delta", Dependency("pier", foundation));
            var top = Depends("reef", Dependency("delta", middle), Dependency("pier", foundation));
            var input = new[] { top, middle, foundation, Pack(Sea()) };
            var catalog = Load(input);
            input[0] = Pack(Land("reef"));
            var replacement = Load(input);
            var required = catalog.Requirements(new[] { "reef:guard", "base:watch", "delta:lamp", "reef:guard" });
            Assert.That(required.Select(p => p.Id), Is.EqualTo(new[] { "delta", "pier", "reef" }));
            Assert.That(required.Select(p => p.Sha256), Is.EqualTo(new[] { middle.Sha256, foundation.Sha256, top.Sha256 }));
            Assert.That(required.All(p => p.Version == 1 && catalog.Packages.Contains(p)));
            Assert.That(catalog.Requirements(new[] { "base:guard", "base:glider" }), Is.Empty);
            Assert.That(catalog.Requirements(new[] { "shoal:iron" }).Single().Id, Is.EqualTo("shoal"));
            Assert.That(replacement.Requirements(new[] { "reef:guard" }).Single().Sha256, Is.EqualTo(input[0].Sha256));
            foreach (string unknown in new[] { null, "base:bad", "reef:bad", "shoal:skiff", "guard" })
                Assert.Throws<ArgumentException>(() => catalog.Requirements(new[] { unknown }));
            Assert.Throws<ArgumentNullException>(() => catalog.Requirements(null));
            Assert.Throws<NotSupportedException>(() => ((IList<PackReference>)catalog.Packages).Clear());
            Assert.Throws<NotSupportedException>(() => ((IList<PackReference>)required).Clear());
            Assert.Throws<NotSupportedException>(() => ((IList<DefenderDefinition>)catalog.Defenders).Clear());
            Assert.Throws<NotSupportedException>(() => ((IList<EnemyDefinition>)catalog.Enemies).Clear());
        }

        [Test]
        public void DuplicateProvidersAndTheirDependentsFailTogetherRegardlessOfInputOrder()
        {
            var provider = Pack(Land(), "b");
            var child = Depends("delta", Dependency("jetty", provider));
            var invalid = Land();
            invalid["defenders"][1]["price"] = 0;
            foreach (var duplicate in new[] { Pack(Land(), "a"), Pack(invalid, "a"),
                Pack(provider.Json.Replace("12", "null"), "a"), Pack(provider.Json.Replace("12", "12.5"), "a") })
            {
                var files = new[] { provider, child, duplicate, Pack(Sea(), "ok") };
                var mixed = UnitCatalog.Load(files, out var issues);
                var reversed = UnitCatalog.Load(files.Reverse(), out var other);
                Assert.That(mixed.Packages.Single().Id, Is.EqualTo("shoal"));
                Assert.That(reversed.Packages.Single().Id, Is.EqualTo("shoal"));
                Assert.That(issues.Where(x => x.Code == "DuplicatePackage").Select(x => x.Label),
                    Is.EqualTo(new[] { "a", "b" }));
                Assert.That(issues.Single(x => x.Label == "delta").Code, Is.EqualTo("InvalidDependency"));
                Assert.That(issues.Select(x => (x.Label, x.FieldPath, x.Code, x.Message)),
                    Is.EqualTo(other.Select(x => (x.Label, x.FieldPath, x.Code, x.Message))));
                Assert.Throws<NotSupportedException>(() => ((IList<PackIssue>)issues).Clear());
            }
        }

        [Test]
        public void DependencyGraphRejectsMissingWrongVersionDigestCyclesAndIndirectFailures()
        {
            var good = Pack(Sea(), "ok");
            var missing = Depends("missing", Dependency("absent"));
            var wrongVersion = Depends("version", Dependency("shoal", good, 2));
            var wrongHash = Depends("hash", Dependency("shoal"));
            var first = Depends("first", Dependency("second"));
            var second = Depends("second", Dependency("first"));
            var indirect = Depends("indirect", Dependency("missing", missing));
            var catalog = UnitCatalog.Load(new[] { wrongHash, second, indirect, good, wrongVersion, first, missing },
                out var issues);
            Assert.That(catalog.Packages.Single().Id, Is.EqualTo("shoal"));
            Assert.That(issues.Select(i => (i.Label, i.Code, i.FieldPath)), Does.Contain(
                ("version", "DependencyVersionMismatch", "dependencies[0].version")));
            Assert.That(issues.Select(i => (i.Label, i.Code, i.FieldPath)), Does.Contain(
                ("hash", "DependencyDigestMismatch", "dependencies[0].sha256")));
            Assert.That(issues.Select(i => (i.Label, i.Code, i.FieldPath)), Does.Contain(
                ("missing", "MissingDependency", "dependencies[0].id")));
            Assert.That(issues.Single(i => i.Label == "indirect").Code, Is.EqualTo("InvalidDependency"));
            Assert.That(issues.Any(i => i.Code == "DependencyCycle"));
            Assert.That(issues.Select(i => i.Label), Is.Ordered.Using<string>(StringComparer.Ordinal));
            Reject(Depends("self", Dependency("self")), "SelfDependency", "dependencies[0].id");
            Reject(Depends("two", Dependency("one"), Dependency("one")), "DuplicateDependency", "dependencies[1].id");
            Reject(Depends("a", Dependency("base")), "InvalidId", "dependencies[0].id");
            var reference = Dependency("b");
            reference["sha256"] = new string('A', 64);
            Reject(Depends("a", reference), "InvalidDigest", "dependencies[0].sha256");
            reference["script"] = "run";
            Reject(Depends("a", reference), "UnknownField", "dependencies[0].script");
        }

        [Test]
        public void CountsAreBoundedForTheBatchDependenciesAndCombinedUnitList()
        {
            var leaves = Enumerable.Range(0, 15).Select(i => Pack(Land("p" + i))).ToArray();
            var deps = leaves.Select((p, i) => Dependency("p" + i, p)).ToArray();
            var exact = leaves.Append(Depends("all", deps)).ToArray();
            Assert.That(Load(exact).Requirements(new[] { "all:lamp" }), Has.Count.EqualTo(16));
            var overflow = UnitCatalog.Load(exact.Append(Pack(Sea())), out var issues);
            Assert.That(overflow, Is.SameAs(UnitCatalog.BuiltIn));
            Assert.That(issues.Single().Code, Is.EqualTo("PackLimit"));
            Reject(Depends("all", deps.Append(Dependency("more")).ToArray()), "DependencyLimit", "dependencies");

            var pack = Land();
            pack["defenders"] = new JArray();
            Reject(Pack(pack), "DefinitionCount");
            var enemies = (JArray)pack["enemies"];
            for (int i = 0; i < 8; i++)
            {
                var unit = Sea()["enemies"][0];
                unit["id"] = "jetty:e" + i;
                unit["groupId"] = "jetty:group";
                enemies.Add(unit);
            }
            Assert.That(Load(Pack(pack)).Enemies.Count, Is.EqualTo(EnemyCatalog.All.Count + 8));
            ((JArray)pack["defenders"]).Add(Land()["defenders"][0]);
            Reject(Pack(pack), "DefinitionCount");
        }

        [Test]
        public void DigestBindsExactUtf8WhitespaceAndByteLimit()
        {
            var source = Pack(Land());
            string json = "\t\r\n" + source.Json;
            string padded = json + new string(' ', 65536 - Encoding.UTF8.GetByteCount(json));
            var exact = Pack(padded);
            Assert.That(Load(exact).Packages.Single().Sha256, Is.EqualTo(exact.Sha256));
            Reject(Pack(padded + " "), "InvalidSize");
            Reject(Pack(""), "InvalidSize");
            Reject(Pack("\ufeff" + json), "InvalidEncoding");
            Reject(Pack(json + "\ud800"), "InvalidEncoding");
            Reject(new PackText("label", json, source.Sha256), "DigestMismatch", "sha256");
            foreach (string invalid in new[] { null, "", new string('A', 64), source.Sha256 + "\n", new string('z', 64) })
                Reject(new PackText("label", source.Json, invalid), "InvalidDigest", "sha256");
        }

        [Test]
        public void StrictJsonRejectsAmbiguousSyntaxAndRepetitionIncludingEscapedKeys()
        {
            string json = Pack(Land()).Json.TrimEnd();
            foreach (string malformed in new[]
            {
                json + "{}", json + " // tail", "/*head*/" + json, json.Replace("\"id\"", "id"),
                json.Replace("\"id\"", "'id'"), json.Insert(json.Length - 1, ","),
                json.Replace("[]", "[,]"), json.Replace("\"version\":1", "\"version\":0x1"),
                json.Replace("12", "012"), json.Replace("12", "12.0"), json.Replace("12", "12e0"),
                json.Replace("12", "+12"), json.Replace("12", "2147483648"), json.Replace("12", "null"),
                json.Replace("Jetty Guard", "Bad\nText"), json.Replace("Jetty Guard", @"\x41"),
                json.Replace("Jetty Guard", @"\u000X"), json.Replace("false", "0"),
                json.Substring(0, json.Length - 1), json + "\0", "[]", "false", "t", "{", "\u00a0" + json
            }) Reject(Pack(malformed));
            Reject(Pack(json.Insert(1, "\"\\u0069d\":\"other\",")), "DuplicateField", "id");
            Reject(Pack(json.Replace("\"power\":1", "\"power\":0,\"power\":1")),
                "DuplicateField", "defenders[0].stats.power");
            Reject(Pack(new string('[', 17) + new string(']', 17)), "DepthLimit");
            Reject(Pack(new string('[', 16) + new string(']', 16)), "InvalidType");
        }

        [Test]
        public void EveryRequiredObjectIsClosedAndTypesAreNeverCoerced()
        {
            foreach (string objectPath in new[] { "", "defenders[0]", "defenders[0].stats", "enemies[1]", "dependencies[0]" })
            {
                var row = objectPath.StartsWith("enemies", StringComparison.Ordinal) ? Sea() : Land();
                row["dependencies"] = new JArray(Dependency("other"));
                var obj = objectPath == "" ? row : (JObject)row.SelectToken(objectPath);
                string prefix = objectPath == "" ? "" : objectPath + ".";
                obj["effect"] = true;
                Reject(Pack(row), "UnknownField", prefix + "effect");
                obj.Remove("effect");
                foreach (var property in obj.Properties().ToArray())
                {
                    var value = property.Value;
                    property.Remove();
                    Reject(Pack(row), "MissingField", prefix + property.Name);
                    obj.Add(property.Name, value.Type == JTokenType.String ? new JValue(true) : new JValue("1"));
                    Reject(Pack(row), "InvalidType", prefix + property.Name);
                    obj[property.Name] = value;
                }
            }
        }

        [Test]
        public void NamesUseUnicodeScalarsAndDefinitionIdsAreUniqueAcrossSides()
        {
            foreach (string reserved in new[] { "base", "local", "examples", "A", "1a", "a.b", "a\n", new string('a', 25) })
            {
                var row = Land();
                row["id"] = reserved;
                Reject(Pack(row), "InvalidId", "id");
            }
            var pack = Land(new string('a', 24));
            string full = string.Concat(Enumerable.Repeat("🛶", 32));
            pack["version"] = int.MaxValue;
            pack["defenders"][1]["nameZh"] = full;
            Assert.That(Load(Pack(pack)).Defenders.Last().NameZh, Is.EqualTo(full));
            foreach (string invalid in new[] { "", " \u3000", "\u007f", "a\nb", full + "a" })
            {
                pack["defenders"][1]["nameZh"] = invalid;
                Reject(Pack(pack), "InvalidName", "defenders[1].nameZh");
            }
            string json = Pack(Land()).Json;
            foreach (string escape in new[] { @"\ud800", @"\udc00", @"\ud800x", @"\ud800\ud800" })
                Reject(Pack(json.Replace("Jetty Guard", escape)), "InvalidName", "defenders[0].nameEn");
            Assert.That(Load(Pack(json.Replace("Jetty Guard", @"\ud83d\udef6"))).Defenders[4].NameEn, Is.EqualTo("🛶"));
            foreach (string bad in new[] { "base:guard", "other:lamp", "jetty:", "jetty:lamp\n", "jetty:a:b", "guard" })
                Reject(Pack(json.Replace("jetty:lamp", bad.Replace("\n", @"\n"))), "InvalidId", "defenders[1].id");
            Reject(Pack(json.Replace("jetty:lamp", "jetty:guard")), "DuplicateDefinition", "defenders[1].id");
            var mixed = Land("shoal");
            mixed["enemies"] = Sea()["enemies"];
            Reject(Pack(mixed), "DuplicateDefinition", "enemies[0].id");
            var sea = Sea();
            sea["enemies"][1]["groupId"] = "base:skiff";
            Reject(Pack(sea), "InvalidId", "enemies[1].groupId");
        }

        [Test]
        public void RolesBoundsAndStatsRejectTheWholeBadPackAndLeaveUnrelatedPacksUsable()
        {
            void Invalid(string path, JToken value, string code)
            {
                var root = path.StartsWith("enemies", StringComparison.Ordinal) ? Sea() : Land();
                root.SelectToken(path).Replace(value);
                Reject(Pack(root), code, path);
            }

            Invalid("formatVersion", 3, "UnsupportedFormat");
            Invalid("version", 0, "InvalidVersion");
            Invalid("defenders[0].role", "healer", "InvalidRole");
            Invalid("defenders[1].price", 0, "InvalidPrice");
            Invalid("defenders[0].price", StageRules.MaxInitialBalance + 1, "InvalidPrice");
            Invalid("defenders[0].holdTicks", 1, "InvalidHold");
            Invalid("defenders[1].stats.range", 0, "InvalidStats");
            Invalid("defenders[0].stats.range", 1, "InvalidStats");
            Invalid("defenders[0].stats.air", true, "InvalidStats");
            Invalid("defenders[0].stats.speed", 1, "InvalidStats");
            Invalid("enemies[1].stats.speed", 0, "InvalidStats");
            foreach (var (key, value) in new[] { ("health", 0), ("power", -1), ("range", UnitStats.RangeLimit + 1),
                ("radius", UnitStats.RadiusLimit + 1), ("speed", UnitStats.SpeedLimit + 1), ("interval", 0), ("windup", 30) })
                Invalid("enemies[0].stats." + key, value, "InvalidStats");

            var root = Land();
            var trap = root["defenders"][0];
            trap["role"] = "trap";
            trap["holdTicks"] = 300;
            Reject(Pack(root), "InvalidStats", "defenders[0].stats.power");
            trap["stats"]["power"] = trap["stats"]["interval"] = trap["stats"]["windup"] = 0;
            Assert.That(Load(Pack(root)).Defenders[4].Kind, Is.EqualTo(DefenderKind.Trap));
            trap["holdTicks"] = 301;
            var catalog = UnitCatalog.Load(new[] { Pack(root), Pack(Sea()) }, out var issues);
            Assert.That(issues.Single().Code, Is.EqualTo("InvalidHold"));
            Assert.That(catalog.Packages.Single().Id, Is.EqualTo("shoal"));
            Assert.That(catalog.TryGetDefender("jetty:lamp", out _), Is.False);
        }

        [Test]
        public void FourDifferentMembersNeverCollapseToDefaultAndUndoRestoresTheEntireSnapshot()
        {
            var catalog = Load(Pack(Land()), Pack(Sea()));
            var original = StageDraft.Parse(Map);
            var copy = original.CopyAs("local:edit").WithCatalog(catalog);
            var editor = new DraftEditor(copy);
            Assert.That(original.Catalog, Is.SameAs(UnitCatalog.BuiltIn));
            Assert.That(copy.Rules, Is.SameAs(StageRules.Default));
            Assert.That(copy.ToJson(), Is.EqualTo(original.CopyAs("local:edit").ToJson()));
            Assert.That(editor.SetRules(400, new[] { "jetty:lamp", "base:watch", "base:guard", "jetty:guard" }),
                Is.EqualTo(StageRuleIssue.None));
            var selected = editor.Current;
            Assert.That(selected.Rules.IsDefault, Is.False);
            Assert.That(selected.Rules.DefenderIds,
                Is.EqualTo(new[] { "base:guard", "base:watch", "jetty:guard", "jetty:lamp" }));
            Assert.That(selected.Catalog, Is.SameAs(catalog));
            Assert.That(selected.WithCatalog(catalog), Is.SameAs(selected));
            Assert.Throws<InvalidOperationException>(() => selected.WithCatalog(Load(Pack(Land()), Pack(Sea()))));
            Assert.Throws<InvalidOperationException>(() => selected.WithCatalog(UnitCatalog.BuiltIn));
            editor.Undo();
            Assert.That(editor.Current, Is.SameAs(copy));
            Assert.That(editor.SetRules(400, new[] { "shoal:guard" }), Is.EqualTo(StageRuleIssue.UnknownDefender));
            Assert.That(editor.SetRules(400, new[] { "jetty:lamp", "jetty:lamp" }), Is.EqualTo(StageRuleIssue.DuplicateDefender));
            editor.Redo();
            Assert.That(editor.Current, Is.SameAs(selected));
            Assert.That(editor.SetRules(400, catalog.Defenders.Select(d => d.Id)), Is.EqualTo(StageRuleIssue.None));
            Assert.That(editor.Current.Rules.DefenderIds, Has.Count.EqualTo(6));
            Assert.That(editor.SetRules(400, StageRules.Default.DefenderIds.Reverse()), Is.EqualTo(StageRuleIssue.None));
            Assert.That(editor.Current.Rules, Is.SameAs(StageRules.Default));
            Assert.That(editor.Current.WithCatalog(UnitCatalog.BuiltIn).ToJson(), Is.EqualTo(copy.ToJson()));
        }

        [Test]
        public void EnemyEditsResolveOnlyExactCompatibleDefinitionsAndRetainObjectIdentityInStage()
        {
            var sea = Sea();
            sea["enemies"][1]["stats"]["air"] = true;
            var catalog = Load(Pack(sea), Pack(Land()));
            var editor = new DraftEditor(StageDraft.Parse(Map).WithCatalog(catalog));
            Assert.That(editor.SetGroupEnemy(0, 0, "shoal:skiff"), Is.EqualTo(PlanIssue.UnknownEnemy));
            Assert.That(editor.SetGroupEnemy(0, 0, "jetty:guard"), Is.EqualTo(PlanIssue.UnknownEnemy));
            Assert.That(editor.SetGroupEnemy(0, 0, "shoal:iron"), Is.EqualTo(PlanIssue.EnemyRouteMismatch));
            Assert.That(editor.SetGroupEnemy(0, 1, "shoal:guard"), Is.EqualTo(PlanIssue.EnemyRouteMismatch));
            Assert.That(editor.CanUndo, Is.False);
            Assert.That(editor.SetGroupEnemy(0, 0, "shoal:guard"), Is.EqualTo(PlanIssue.None));
            Assert.That(editor.SetGroupEnemy(0, 1, "shoal:iron"), Is.EqualTo(PlanIssue.None));
            var selected = editor.Current;
            Assert.Throws<InvalidOperationException>(() => selected.WithCatalog(UnitCatalog.BuiltIn));
            Assert.That(editor.SetRules(400, new[] { "jetty:lamp" }), Is.EqualTo(StageRuleIssue.None));
            editor.GroupSettings("Edited", 0, 0, 4, 45, 0, 16, 5);
            var copy = editor.Current.CopyAs("local:other", "Other");
            var stage = new Stage(copy);
            Assert.That(stage.Catalog, Is.SameAs(catalog));
            Assert.That(catalog.TryGetEnemy("shoal:guard", out var ground));
            Assert.That(catalog.TryGetEnemy("shoal:iron", out var air));
            Assert.That(stage.Network.Waves[0].Groups[0].Enemy, Is.SameAs(ground));
            Assert.That(stage.Network.Waves[0].Groups[1].Enemy, Is.SameAs(air));
            Assert.That(stage.Network.Waves[0].Departures.Count(d => d.Enemy == ground), Is.EqualTo(4));
            Assert.That(stage.Rules.DefenderIds.Single(), Is.EqualTo("jetty:lamp"));
            editor.Undo();
            editor.Undo();
            Assert.That(editor.Current, Is.SameAs(selected));
            editor.Undo();
            Assert.That(editor.Current.Plan.Waves[0].Groups[1].Enemy, Is.SameAs(EnemyCatalog.Striker));
            editor.Redo();
            Assert.That(editor.Current, Is.SameAs(selected));
            Assert.That(editor.SetGroup(0, 0, 1, 2, 45, 0), Is.EqualTo(PlanIssue.None));
            Assert.That(editor.Current.Plan.Waves[0].Groups[0].Enemy, Is.SameAs(EnemyCatalog.Glider));
            Assert.That(stage.Network.Waves[0].Groups[0].Enemy, Is.SameAs(ground));
        }

        [Test]
        public void GridSketchTutorialAndTriggerEditsKeepCatalogAndLegacyOutput()
        {
            var catalog = Load(Pack(Land()), Pack(Sea()));
            var grid = new StageDraft("test:grid", "Grid", 4, 3).WithCatalog(catalog)
                .WithRoute(new[] { 0, 1 }).WithSettings("Other", 2, 3, 4, 5).CopyAs("local:grid");
            Assert.That(new Stage(grid).Catalog, Is.SameAs(catalog));
            Assert.That(Stage.Parse(grid.ToJson()).Catalog, Is.SameAs(UnitCatalog.BuiltIn));
            var sketch = new DraftEditor(StageDraft.BlankRoads("test:sketch", "Sketch", 10, 6).WithCatalog(catalog));
            Assert.That(sketch.PlacePoint(PointKind.Entrance, 50, 250, false, out int entry), Is.EqualTo(RouteIssue.None));
            Assert.That(sketch.PlacePoint(PointKind.Core, 850, 250, false, out _, entry), Is.EqualTo(RouteIssue.None));
            sketch.SketchSettings("Edited", 18, 5);
            Assert.That(sketch.SetGroupEnemy(0, 0, "shoal:iron"), Is.EqualTo(PlanIssue.None));
            Assert.That(new Stage(sketch.Current).Network.Waves[0].Groups[0].EnemyId, Is.EqualTo("shoal:iron"));
            Assert.That(sketch.Current.Catalog, Is.SameAs(catalog));

            var editor = new DraftEditor(StageDraft.Parse(Map).WithCatalog(catalog));
            Assert.That(editor.SetTutorial("entry", "core", "tower", "gate", "", "", "", "", "", out _),
                Is.EqualTo(TutorialEditIssue.None));
            Assert.That(editor.Current.Catalog, Is.SameAs(catalog));
            var rule = new TriggerRule("start", TriggerEvent.Started, null, "Pier", false, false);
            Assert.That(editor.SetTriggers(new[] { rule }, out _));
            Assert.That(editor.Current.Catalog, Is.SameAs(catalog));
            string legacy = editor.Current.ToJson();
            Assert.That(StageDraft.TryParse(legacy, out var saved, out int version));
            Assert.That(version, Is.EqualTo(10));
            Assert.That(saved.ToJson(), Is.EqualTo(legacy));
            Assert.That(editor.SetRules(400, new[] { "base:beacon", "jetty:guard" }), Is.EqualTo(StageRuleIssue.None));
            Assert.That(DraftDiagnostics.Inspect(editor.Current).Single().Code, Is.EqualTo(DraftProblemCode.TutorialGuardUnavailable));
            Assert.That(editor.ClearTutorial(), Is.EqualTo(TutorialEditIssue.None));
            Assert.That(editor.Current.Catalog, Is.SameAs(catalog));
            Assert.That(StageDraft.TryParse(Map.Replace("base:raider", "shoal:guard"), out _, out _, out var problem), Is.False);
            Assert.That(problem.Code, Is.EqualTo(DraftProblemCode.UnknownEnemy));
        }
    }
}
