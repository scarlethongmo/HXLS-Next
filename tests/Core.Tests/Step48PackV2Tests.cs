using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Hxls.Content;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed class Step48PackV2Tests
    {
        private static JObject Units(string id = "quay") => JObject.Parse(@"{
            'formatVersion':2,'id':'quay','version':7,'dependencies':[],
            'defenders':[
              {'id':'quay:guard','nameZh':'卫兵','nameEn':'Guard','role':'duelist','price':90,'holdTicks':0,
               'blockCapacity':8,'blockRange':800,'areaRadius':0,
               'stats':{'health':12,'power':1,'range':0,'radius':20,'speed':0,'interval':27,'windup':3,'air':false}},
              {'id':'quay:lamp','nameZh':'灯塔','nameEn':'Lamp','role':'tower','price':100,'holdTicks':0,
               'blockCapacity':0,'blockRange':0,'areaRadius':800,
               'stats':{'health':8,'power':2,'range':230,'radius':10,'speed':0,'interval':20,'windup':2,'air':false}},
              {'id':'quay:net','nameZh':'网','nameEn':'Net','role':'trap','price':55,'holdTicks':45,
               'blockCapacity':2,'blockRange':0,'areaRadius':0,
               'stats':{'health':1,'power':0,'range':0,'radius':10,'speed':0,'interval':0,'windup':0,'air':false}}
            ],
            'enemies':[
              {'id':'quay:heavy','nameZh':'重','nameEn':'Heavy','groupId':'quay:ship','blockCost':8,
               'stats':{'health':9,'power':1,'range':0,'radius':10,'speed':80,'interval':30,'windup':1,'air':false}},
              {'id':'quay:free','nameZh':'轻','nameEn':'Free','groupId':'quay:ship','blockCost':0,
               'stats':{'health':3,'power':0,'range':0,'radius':10,'speed':150,'interval':0,'windup':0,'air':false}},
              {'id':'quay:wing','nameZh':'翼','nameEn':'Wing','groupId':'quay:wing','blockCost':0,
               'stats':{'health':4,'power':0,'range':0,'radius':10,'speed':100,'interval':0,'windup':0,'air':true}}
            ]}".Replace("quay", id));

        private static JObject Legacy(string id = "quay")
        {
            var doc = Units(id);
            doc["formatVersion"] = 1;
            foreach (JObject row in doc["defenders"])
                foreach (string field in new[] { "blockCapacity", "blockRange", "areaRadius" }) row.Remove(field);
            foreach (JObject row in doc["enemies"]) row.Remove("blockCost");
            return doc;
        }

        private static PackText Pack(JObject doc)
        {
            string json = doc.ToString(Formatting.None) + "\n";
            string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json))).ToLowerInvariant();
            return new PackText((string)doc["id"], json, hash);
        }

        private static UnitCatalog Load(params JObject[] docs)
        {
            var catalog = UnitCatalog.Load(docs.Select(Pack), out var issues);
            Assert.That(issues, Is.Empty, string.Join(", ", issues.Select(i => i.FieldPath + " " + i.Message)));
            return catalog;
        }

        private static void Reject(JObject doc, string path, string code)
        {
            var catalog = UnitCatalog.Load(new[] { Pack(doc) }, out var issues);
            Assert.That(catalog, Is.SameAs(UnitCatalog.BuiltIn));
            Assert.That(issues, Has.Count.EqualTo(1));
            Assert.That((issues[0].FieldPath, issues[0].Code), Is.EqualTo((path, code)));
        }

        [Test]
        public void BuiltInsAndLegacyPacksRetainRoadContactAndSingleTargetDefaults()
        {
            var catalog = Load(Legacy());
            foreach (var unit in catalog.Defenders)
                Assert.That((unit.BlockCapacity, unit.BlockRange, unit.AreaRadius),
                    Is.EqualTo((unit.Kind == DefenderKind.Tower ? 0 : 1, 0, 0)), unit.Id);
            foreach (var enemy in catalog.Enemies)
                Assert.That(enemy.BlockCost, Is.EqualTo(enemy.Stats.IsAir ? 0 : 1), enemy.Id);
        }

        [Test]
        public void NewValuesSurviveLoadingWithoutChangingAttackRangeOrFlight()
        {
            var catalog = Load(Units());
            Assert.That(catalog.TryGetDefender("quay:guard", out var guard));
            Assert.That((guard.BlockCapacity, guard.BlockRange, guard.Stats.AttackRange), Is.EqualTo((8, 800, 0)));
            Assert.That(catalog.TryGetDefender("quay:lamp", out var lamp));
            Assert.That((lamp.BlockCapacity, lamp.AreaRadius, lamp.Stats.AttackRange), Is.EqualTo((0, 800, 230)));
            Assert.That(catalog.TryGetDefender("quay:net", out var net));
            Assert.That((net.BlockCapacity, net.HoldTicks), Is.EqualTo((2, 45)));
            Assert.That(catalog.TryGetEnemy("quay:free", out var free));
            Assert.That((free.Stats.IsAir, free.BlockCost), Is.EqualTo((false, 0)));
            Assert.That(catalog.TryGetEnemy("quay:heavy", out var heavy));
            Assert.That(heavy.GroupId, Is.EqualTo(free.GroupId));
            Assert.That(heavy.BlockCost, Is.EqualTo(8));
            Assert.That(catalog.TryGetEnemy("quay:wing", out var wing));
            Assert.That((wing.Stats.IsAir, wing.BlockCost), Is.EqualTo((true, 0)));
        }

        [TestCase("defenders[0]", "blockCapacity")]
        [TestCase("defenders[1]", "blockRange")]
        [TestCase("defenders[2]", "areaRadius")]
        [TestCase("enemies[2]", "blockCost")]
        public void FieldsAreRequiredInV2AndForbiddenInV1(string path, string key)
        {
            var old = Legacy();
            var next = Units();
            old.SelectToken(path)[key] = next.SelectToken(path)[key];
            ((JObject)next.SelectToken(path)).Remove(key);
            Reject(next, path + "." + key, "MissingField");
            Reject(old, path + "." + key, "UnknownField");
        }

        [TestCase("defenders[0].blockCapacity", 0)]
        [TestCase("defenders[0].blockCapacity", 9)]
        [TestCase("defenders[0].blockRange", -1)]
        [TestCase("defenders[0].blockRange", 801)]
        [TestCase("defenders[0].areaRadius", 1)]
        [TestCase("defenders[1].blockCapacity", 1)]
        [TestCase("defenders[1].blockRange", 1)]
        [TestCase("defenders[1].areaRadius", -1)]
        [TestCase("defenders[1].areaRadius", 801)]
        [TestCase("defenders[2].blockCapacity", 0)]
        [TestCase("defenders[2].blockRange", 1)]
        [TestCase("defenders[2].areaRadius", 1)]
        [TestCase("enemies[0].blockCost", -1)]
        [TestCase("enemies[0].blockCost", 9)]
        [TestCase("enemies[2].blockCost", 1)]
        public void InvalidCapabilityRejectsTheEntirePackageAtItsField(string path, int value)
        {
            var doc = Units();
            doc.SelectToken(path).Replace(value);
            Reject(doc, path, "InvalidStats");
        }

        [Test]
        public void CapabilityNumbersAreNeverCoercedOrRounded()
        {
            var doc = Units();
            const string path = "enemies[0].blockCost";
            foreach (JToken invalid in new JToken[] { true, "2", JValue.CreateNull() })
            {
                doc.SelectToken(path).Replace(invalid);
                Reject(doc, path, "InvalidType");
            }
            doc.SelectToken(path).Replace(1.5);
            Reject(doc, path, "InvalidInteger");
        }

        [Test]
        public void V11KeepsExactMixedFormatDependenciesAndRejectsChangedCapabilities()
        {
            static JObject Pin(JObject doc) => new JObject
            {
                ["id"] = doc["id"], ["version"] = doc["version"], ["sha256"] = Pack(doc).Sha256
            };
            var dependency = Legacy("reef");
            var doc = Units();
            doc["dependencies"] = new JArray(Pin(dependency));
            var map = JObject.Parse(@"{
                'formatVersion':11,'id':'test:pier','title':'Pier','width':9,'height':5,'health':2,'travelTicks':16,
                'draftType':'sketch','entrances':['west'],'core':'east',
                'points':[{'id':'west','x':50,'y':250},{'id':'east','x':850,'y':250}],
                'roads':[{'id':'channel','from':'west','to':'east'}],
                'sites':[{'id':'gate','kind':'ground','road':'channel','along':5000}],
                'rules':{'initialBalance':400,'defenders':['quay:guard']},'triggers':[],
                'routes':[{'id':'walk','name':'Walk','roads':['channel']}],
                'waves':[{'delay':0,'groups':[{'route':'walk','enemy':'quay:heavy','count':1,
                    'interval':45,'delay':0,'pattern':'single'}]}]}");
            map["requires"] = new JArray(Pin(doc), Pin(dependency));
            var catalog = Load(doc, dependency);
            string saved = StageDraft.Parse(map.ToString(), catalog).ToJson();
            Assert.That((int)JObject.Parse(saved)["formatVersion"], Is.EqualTo(11));
            var stage = Stage.Parse(saved, catalog);
            Assert.That(stage.RequiredPackages.Select(x => x.Sha256),
                Is.EqualTo(new[] { Pack(doc).Sha256, Pack(dependency).Sha256 }));
            doc["defenders"][0]["blockRange"] = 0;
            Assert.That(StageDraft.TryParse(saved, Load(doc, dependency), out var draft, out _, out var issue), Is.False);
            Assert.That(draft, Is.Null);
            Assert.That((issue.Code, issue.ReferenceId), Is.EqualTo((DraftProblemCode.PackDigestMismatch, "quay")));
        }
    }
}
