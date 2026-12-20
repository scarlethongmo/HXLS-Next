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
    public sealed class Step48ContactTests
    {
        // A self-contained, legal authoring input. Two abreast exposes the gap
        // between a road stop and the lateral position of a small collision disc.
        private static Battle Start(string pattern = "pairs", int radius = 4, int range = 0,
            bool armed = true, string road = "straight", Defender post = null)
        {
            string text = JsonConvert.SerializeObject(new
            {
                formatVersion = 1, id = "jet", version = 1, dependencies = Array.Empty<string>(),
                defenders = Array.Empty<object>(),
                enemies = new[] { new
                {
                    id = "jet:light", groupId = "jet:boat", nameEn = "Skiff", nameZh = "轻舟",
                    stats = new { health = 5, speed = 100, radius, range, air = false,
                        power = armed ? 1 : 0, interval = armed ? 30 : 0, windup = armed ? 5 : 0 }
                } }
            });
            string digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
            var catalog = UnitCatalog.Load(new[] { new PackText("jet", text, digest) }, out var issues);
            Assert.That(issues, Is.Empty);
            var draft = JObject.Parse(@"{
                'formatVersion':11,'draftType':'sketch','id':'test:pass','title':'Pass',
                'width':9,'height':5,'travelTicks':16,'health':2,'entrances':['west'],'core':'east',
                'points':[{'id':'west','x':50,'y':250},{'id':'east','x':850,'y':250}],
                'roads':[{'id':'pass','from':'west','to':'east'}],
                'sites':[{'id':'gate','kind':'ground','road':'pass','along':5000}],
                'rules':{'initialBalance':400,'defenders':['base:guard','base:snare']},
                'triggers':[],'routes':[{'id':'cross','name':'Cross','roads':['pass']}],
                'waves':[{'delay':0,'groups':[{'route':'cross','enemy':'jet:light',
                    'count':2,'interval':45,'delay':0}]}]
            }");
            draft["requires"] = JArray.FromObject(new[] { new { id = "jet", version = 1, sha256 = digest } });
            var group = draft["waves"][0]["groups"][0];
            group["pattern"] = pattern;
            if (pattern == "scatter") group["seed"] = 6;
            if (road == "diagonal") draft["points"][1]["y"] = 50;
            if (road == "corner")
            {
                ((JArray)draft["points"]).Add(JObject.Parse("{'id':'bend','x':450,'y':250}"));
                draft["points"][1]["y"] = 50;
                draft["roads"][0]["to"] = "bend";
                ((JArray)draft["roads"]).Add(JObject.Parse("{'id':'turn','from':'bend','to':'east'}"));
                ((JArray)draft["routes"][0]["roads"]).Add("turn");
                draft["sites"][0] = JObject.Parse("{'id':'gate','kind':'ground','point':'bend'}");
            }
            var battle = new Battle(Stage.Parse(draft.ToString(), catalog));
            Assert.That(battle.Deploy(0, post ?? Roster.Guard));
            battle.Start();
            return battle;
        }

        private static void AdvanceUntil(Battle battle, Func<bool> done)
        {
            for (int i = 0; i < 1200 && battle.State == Phase.Running && !done(); i++) battle.Step();
            Assert.That(done(), Is.True, $"Unfinished at step {battle.Tick}, state {battle.State}");
        }

        [TestCase("pairs", 4, 0, true, "straight")]
        [TestCase("alternating", 4, 0, true, "straight")]
        [TestCase("scatter", 4, 0, true, "straight")]
        [TestCase("pairs", 4, 1, true, "straight")]
        [TestCase("pairs", 4, 0, false, "straight")]
        [TestCase("pairs", 0, 0, true, "diagonal")]
        [TestCase("pairs", 0, 0, true, "corner")]
        public void BothSidesOfADuelKeepTheirOwnClockAcrossTheGap(
            string pattern, int radius, int range, bool armed, string road)
        {
            var battle = Start(pattern, radius, range, armed, road);
            var facts = new List<BattleFact>();
            battle.FactCommitted += facts.Add;
            var post = battle.DeploymentAt(0);
            AdvanceUntil(battle, () => post.Occupant != null);
            int blocked = battle.Tick;
            var runner = post.Occupant;
            var contact = runner.Position;
            int reach = post.Stats.CollisionRadius + runner.Stats.CollisionRadius;
            Assert.That(contact.DistanceSquared(post.Position), Is.GreaterThan(reach * reach));
            Assert.That(runner.HeldAt, Is.EqualTo(post.Slot));
            Assert.That(runner.Target, Is.Null);
            battle.Step();
            Assert.That(runner.Position, Is.EqualTo(contact));
            Assert.That(runner.Target, Is.SameAs(armed ? post : null));
            AdvanceUntil(battle, () => battle.State != Phase.Running);
            Assert.That(battle.State, Is.EqualTo(Phase.Victory));
            var hits = facts.Where(f => f.Kind == BattleFactKind.Hit).ToArray();
            var blows = hits.Where(f => f.SourceId == post.InstanceId).ToArray();
            Assert.That(blows.First().Tick, Is.EqualTo(blocked + post.Stats.AttackIntervalTicks));
            Assert.That(blows.All(f => f.TargetId == runner.InstanceId));
            Assert.That(blows.Sum(f => f.Amount), Is.EqualTo(runner.Stats.MaxHealth));
            var counters = hits.Where(f => f.SourceId == runner.InstanceId).ToArray();
            if (armed)
            {
                Assert.That(counters.First().Tick, Is.EqualTo(blocked + runner.Stats.WindupTicks + 1));
                Assert.That(counters.All(f => f.TargetId == post.InstanceId));
            }
            else Assert.That(counters, Is.Empty);
            Assert.That(facts.Count(f => f.Kind == BattleFactKind.Blocked), Is.EqualTo(1));
            Assert.That(post.Occupant, Is.Null);
            Assert.That(runner.HeldAt, Is.EqualTo(-1));
        }

        [Test]
        public void WithdrawalAtImpactDoesNotTransferContactToTheReplacement()
        {
            var battle = Start();
            var old = battle.DeploymentAt(0);
            AdvanceUntil(battle, () => old.Occupant != null);
            var runner = old.Occupant;
            AdvanceUntil(battle, () => runner.ImpactTick == battle.Tick);
            Assert.That(runner.Target, Is.SameAs(old));
            int next = runner.ReadyTick;
            Assert.That(battle.Withdraw(0));
            Assert.That(battle.Deploy(0, Roster.Guard));
            var fresh = battle.DeploymentAt(0);
            Assert.That(fresh.InstanceId, Is.Not.EqualTo(old.InstanceId));
            battle.Step();
            Assert.That(runner.Target, Is.Null);
            Assert.That(runner.ReadyTick, Is.EqualTo(next));
            Assert.That(runner.LastAdvance, Is.GreaterThan(0));
            Assert.That(fresh.Occupant, Is.Null);
            Assert.That(fresh.Life, Is.EqualTo(fresh.Stats.MaxHealth));
            Assert.That(battle.Blocks, Is.EqualTo(1));
        }

        [Test]
        public void TimedTrapStillUsesPhysicalReachAndReleasesWithoutAnAttack()
        {
            var battle = Start(post: Roster.Snare);
            var trap = battle.DeploymentAt(0);
            AdvanceUntil(battle, () => trap.Occupant != null);
            int start = battle.Tick;
            var held = trap.Occupant;
            AdvanceUntil(battle, () => held.HeldAt < 0);
            Assert.That(battle.Tick, Is.EqualTo(start + trap.Unit.HoldTicks + 1));
            Assert.That(held.LastAdvance, Is.GreaterThan(0));
            Assert.That(trap.Life, Is.EqualTo(trap.Stats.MaxHealth));
        }
    }
}
