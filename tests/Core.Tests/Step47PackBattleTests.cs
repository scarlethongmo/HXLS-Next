using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Hxls.Content;
using Hxls.Packs;
using Hxls.Simulation;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed class Step47PackBattleTests
    {
        private const int Gate = 0, Post = 1;
        private const string Guard = "jetty:guard", Lamp = "jetty:lamp", Net = "jetty:net";

        private static UnitCatalog Samples()
        {
            var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
            while (root != null && !File.Exists(Path.Combine(root.FullName, "HxlsNext.sln")))
                root = root.Parent;
            Assert.That(root, Is.Not.Null);
            var installed = new InstalledPacks(Path.Combine(root.FullName, "content", "step47", "packs"));
            Assert.That(installed.Issues, Is.Empty);
            return installed.Catalog;
        }

        // Reuse the same IDs with different prices and stats, including non-factory values.
        private static UnitCatalog OtherCatalog()
        {
            string json = @"{
                'formatVersion':1,'id':'jetty','version':2,'dependencies':[],'enemies':[],
                'defenders':[
                    {'id':'jetty:guard','nameZh':'护卫','nameEn':'Guard','role':'duelist','price':111,'holdTicks':0,
                     'stats':{'health':35,'power':3,'range':0,'radius':27,'speed':0,'interval':9,'windup':2,'air':false}},
                    {'id':'jetty:lamp','nameZh':'塔','nameEn':'Lamp','role':'tower','price':137,'holdTicks':0,
                     'stats':{'health':18,'power':2,'range':800,'radius':16,'speed':0,'interval':15,'windup':1,'air':false}},
                    {'id':'jetty:net','nameZh':'网','nameEn':'Net','role':'trap','price':51,'holdTicks':3,
                     'stats':{'health':16,'power':0,'range':0,'radius':13,'speed':0,'interval':0,'windup':0,'air':false}}
                ]}".Replace('\'', '"');
            string digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json))).ToLowerInvariant();
            var catalog = UnitCatalog.Load(new[] { new PackText("alternate", json, digest) }, out var issues);
            Assert.That(issues, Is.Empty);
            return catalog;
        }

        private static StageDraft Draft(UnitCatalog catalog, string name = "quay-drill") =>
            StageDraft.Parse(File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, name + ".json")))
                .WithCatalog(catalog);

        private static Battle Quay(UnitCatalog catalog, int balance, params string[] ids)
        {
            var editor = new DraftEditor(Draft(catalog));
            Assert.That(editor.SetRules(balance, ids), Is.EqualTo(StageRuleIssue.None));
            return new Battle(new Stage(editor.Current));
        }

        private static DefenderDefinition Definition(UnitCatalog catalog, string id) =>
            catalog.Defenders.Single(d => d.Id == id);

        private static Defender Card(Battle b, string id) =>
            b.AllowedDefenders(Definition(b.Map.Catalog, id).Terrain).Single(d => d.Id == id);

        private static List<BattleFact> Observe(Battle b)
        {
            var facts = new List<BattleFact>();
            b.FactCommitted += facts.Add;
            return facts;
        }

        [Test]
        public void OldGridAndDefaultRoadRosterStayBuiltInWithBothPacksInstalled()
        {
            var catalog = Samples();
            var road = new Battle(new Stage(Draft(catalog, "tidegate")));
            var grid = new Battle(new Stage(Draft(catalog, "tideway")));
            foreach (var b in new[] { road, grid })
            {
                Assert.That(b.Map.Rules.IsDefault);
                foreach (var kind in new[] { SiteKind.Ground, SiteKind.Platform })
                {
                    Assert.That(b.AllowedDefenders(kind), Is.EqualTo(Roster.For(kind)));
                    foreach (var unit in b.AllowedDefenders(kind))
                    {
                        var definition = Definition(UnitCatalog.BuiltIn, unit.Id);
                        Assert.That(unit.Stats, Is.SameAs(definition.Stats));
                        Assert.That(BattleEconomy.TryGetPrice(unit.Id, out int price));
                        Assert.That(price, Is.EqualTo(definition.Price));
                    }
                }
            }
            Assert.That(BattleEconomy.TryGetPrice(Guard, out int unknown), Is.False);
            Assert.That(unknown, Is.Zero);
            Assert.That(grid.ToggleTower(21));
            Assert.That(grid.UnitAt(21), Is.SameAs(Roster.Beacon));
            Assert.That(Battle.Cooldown, Is.EqualTo(Roster.Beacon.Interval));
            var extra = Card(Quay(catalog, 400, Guard), Guard);
            Assert.That(road.QuoteDeploy(Gate, extra).Placement, Is.EqualTo(PlacementIssue.NotInRoster));
            Assert.That(road.Deploy(Gate, extra), Is.False);
        }

        [Test]
        public void FourSelectedUnitsUseCatalogOrderAndTeachingStillRequiresTheBuiltInInstances()
        {
            var b = Quay(Samples(), StageRules.Default.InitialBalance, Lamp, Guard, Roster.Beacon.Id, Roster.Guard.Id);
            var guard = Card(b, Guard);
            var lamp = Card(b, Lamp);
            Assert.That(b.AllowedDefenders(SiteKind.Ground), Is.EqualTo(new[] { Roster.Guard, guard }));
            Assert.That(b.AllowedDefenders(SiteKind.Platform), Is.EqualTo(new[] { Roster.Beacon, lamp }));
            Assert.Throws<NotSupportedException>(() => ((IList<Defender>)b.AllowedDefenders(SiteKind.Ground)).Clear());
            var lesson = Battle.CreateTutorial(b.Map, "post", "gate");
            Assert.That(lesson.Actions.AdvanceTutorial(TutorialStep.Briefing).Accepted);
            Assert.That(lesson.Actions.ViewIntel(0).Accepted);
            Assert.That(lesson.Actions.ConfirmStart().Accepted);
            Assert.That(lesson.QuoteDeploy(Post, Card(lesson, Lamp)).Placement, Is.EqualTo(PlacementIssue.TutorialLocked));
            Assert.That(lesson.Deploy(Post, Card(lesson, Roster.Beacon.Id)));
            Assert.That(lesson.QuoteDeploy(Gate, Card(lesson, Guard)).Placement, Is.EqualTo(PlacementIssue.TutorialLocked));
            Assert.That(lesson.Deploy(Gate, Card(lesson, Roster.Guard.Id)));
            Assert.That(lesson.Tutorial.Guard.InstanceId, Is.EqualTo(lesson.DeploymentAt(Gate).InstanceId));

            var fixture = HistoricalBattle.Create(b.Map);
            Assert.That(fixture.Deploy(Post, Roster.Beacon));
            var old = fixture.UnitAt(Post);
            Assert.That(old, Is.Not.SameAs(Roster.Beacon));
            Assert.That(old.Id, Is.EqualTo(Roster.Beacon.Id));
            Assert.That(fixture.QuoteDeploy(Post, old).Placement, Is.EqualTo(PlacementIssue.Unlisted));
            Assert.That(fixture.QuoteWithdraw(Post).Trade.Value.OldPrice,
                Is.EqualTo(Definition(b.Map.Catalog, Roster.Beacon.Id).Price));
        }

        [Test]
        public void ForgedForeignAndExcludedCardsCannotReplaceAnExistingPurchase()
        {
            var b = Quay(Samples(), 400, Guard, Lamp, Roster.Snare.Id);
            var guard = Card(b, Guard);
            var foreign = Quay(OtherCatalog(), 400, Guard);
            var other = Card(foreign, Guard);
            Assert.That(foreign.Deploy(Gate, other));
            Assert.That(foreign.DeploymentAt(Gate).Receipt.Paid, Is.EqualTo(Definition(foreign.Map.Catalog, Guard).Price));
            Assert.That(b.Deploy(Gate, Roster.Snare));
            var current = b.DeploymentAt(Gate);
            int balance = b.Balance;
            var facts = Observe(b);
            void Reject(Defender unit, PlacementIssue placement, TradeIssue? trade = null)
            {
                var quote = b.QuoteDeploy(Gate, unit);
                Assert.That((quote.Placement, quote.Issue), Is.EqualTo((placement, trade)));
                Assert.That(b.Deploy(Gate, unit), Is.False);
                Assert.That(b.Actions.Deploy(Gate, unit).Issue, Is.EqualTo(PlayerActionIssue.TradeRejected));
                Assert.That(b.DeploymentAt(Gate), Is.SameAs(current));
                Assert.That(b.QuoteWithdraw(Gate).Trade.Value.Previous, Is.SameAs(current.Receipt));
                Assert.That(b.Balance, Is.EqualTo(balance));
                Assert.That(facts, Is.Empty);
            }
            Reject(Defender.Duelist(Guard, guard.Interval), PlacementIssue.Unlisted);
            Reject(new Defender(Definition(b.Map.Catalog, Guard)), PlacementIssue.Unlisted);
            Reject(other, PlacementIssue.Unlisted);
            Reject(Card(Quay(Samples(), 400, Guard), Guard), PlacementIssue.Unlisted);
            Reject(Roster.Guard, PlacementIssue.NotInRoster);
            Reject(Card(b, Lamp), PlacementIssue.WrongTerrain);
            Reject(Defender.Duelist("shoal:guard", 1), PlacementIssue.None, TradeIssue.UnknownDefender);
            var foreignQuote = foreign.QuoteWithdraw(Gate).Trade.Value;
            var local = b.QuoteDeploy(Gate, guard).Trade.Value;
            Assert.That(local.Owner.Commit(foreignQuote, _ => true), Is.EqualTo(TradeIssue.StaleQuote));
            Assert.That(local.Owner.QuoteWithdraw(foreignQuote.Previous).Issue, Is.EqualTo(TradeIssue.InvalidReceipt));
            Assert.That(b.Balance, Is.EqualTo(balance));
            Assert.That(facts, Is.Empty);
            Assert.That(b.Deploy(Gate, guard));
            Assert.That(b.DeploymentAt(Gate).Receipt.Paid, Is.EqualTo(Definition(b.Map.Catalog, Guard).Price));
            Assert.That(b.DeploymentAt(Gate).Receipt.Paid, Is.Not.EqualTo(foreign.DeploymentAt(Gate).Receipt.Paid));
        }

        [Test]
        public void ReceiptsAndFactsFollowTheActualPurchaseReplacementAndWithdrawal()
        {
            var catalog = Samples();
            int initial = StageRules.Default.InitialBalance;
            var b = Quay(catalog, initial, Guard, Lamp, Roster.Guard.Id);
            var facts = Observe(b);
            var guard = Card(b, Guard);
            var lamp = Card(b, Lamp);
            int price = Definition(catalog, Guard).Price, tower = Definition(catalog, Lamp).Price;
            Assert.That(b.QuoteDeploy(Gate, guard).Trade.Value.NewPrice, Is.EqualTo(price));
            Assert.That(b.Deploy(Gate, guard) && b.Deploy(Post, lamp));
            var first = b.DeploymentAt(Gate);
            Assert.That(first.Stats, Is.SameAs(Definition(catalog, Guard).Stats));
            Assert.That(first.Life, Is.EqualTo(first.Stats.MaxHealth));
            Assert.That((first.Receipt.Paid, b.DeploymentAt(Post).Receipt.Paid), Is.EqualTo((price, tower)));
            Assert.That(b.Balance, Is.EqualTo(initial - price - tower));
            Assert.That(b.Actions.Deploy(Gate, guard).Quote.Value.Issue, Is.EqualTo(TradeIssue.SameDefender));
            var swap = b.Actions.Deploy(Gate, Roster.Guard);
            Assert.That(swap.Change, Is.EqualTo(DeploymentChange.Replaced));
            Assert.That(swap.Quote.Value.Trade.Value.Previous, Is.SameAs(first.Receipt));
            Assert.That(swap.Quote.Value.Trade.Value.Refund, Is.EqualTo(price));
            Assert.That(swap.InstanceId, Is.Not.EqualTo(first.InstanceId));
            Assert.That(b.DeploymentOrder, Is.EqualTo(new[] { Gate, Post }));
            b.Start();
            b.SetPaused(true);
            int before = b.Balance, half = b.DeploymentAt(Gate).Receipt.Paid / 2;
            var back = b.Actions.Deploy(Gate, guard);
            Assert.That(back.Change, Is.EqualTo(DeploymentChange.Replaced));
            Assert.That(back.InstanceId, Is.Not.EqualTo(first.InstanceId));
            Assert.That(b.DeploymentAt(Gate).Receipt, Is.Not.SameAs(first.Receipt));
            Assert.That(b.Balance, Is.EqualTo(before + half - price));
            var withdrawn = b.Actions.Withdraw(Gate);
            Assert.That(withdrawn.InstanceId, Is.EqualTo(back.InstanceId));
            Assert.That(b.Balance, Is.EqualTo(before + half - price + price / 2));
            Assert.That(facts.Where(f => f.Kind == BattleFactKind.Deployed).Select(f => (f.UnitId, f.SourceId)),
                Is.EqualTo(new[] { (Guard, first.InstanceId), (Lamp, b.DeploymentAt(Post).InstanceId),
                    (Roster.Guard.Id, swap.InstanceId.Value), (Guard, back.InstanceId.Value) }));
            Assert.That(facts.Last().Kind, Is.EqualTo(BattleFactKind.Withdrawn));
            Assert.That(facts.Last().SourceId, Is.EqualTo(back.InstanceId));
        }

        [Test]
        public void ShortfallIncomeAndRetryInvalidateOldPricesAndCommandsWithoutExtraFacts()
        {
            var catalog = Samples();
            int price = Definition(catalog, Guard).Price;
            int initial = price + Definition(catalog, Lamp).Price - BattleEconomy.IncomeAmount;
            var b = Quay(catalog, initial, Guard, Lamp);
            var guard = Card(b, Guard);
            var preview = b.QuoteDeploy(Gate, guard).Trade.Value;
            Assert.That(b.Deploy(Post, Card(b, Lamp)));
            var facts = Observe(b);
            Assert.That(preview.Owner.Commit(preview, _ => throw new InvalidOperationException()), Is.EqualTo(TradeIssue.StaleQuote));
            var denial = b.Actions.Deploy(Gate, guard);
            Assert.That(denial.Quote.Value.Issue, Is.EqualTo(TradeIssue.InsufficientFunds));
            Assert.That(denial.Quote.Value.Trade.Value.Shortfall, Is.EqualTo(BattleEconomy.IncomeAmount));
            Assert.That(b.Balance, Is.EqualTo(price - BattleEconomy.IncomeAmount));
            Assert.That(b.DeploymentAt(Gate), Is.Null);
            Assert.That(facts, Is.Empty);

            b.Start();
            for (int i = 1; i < BattleEconomy.IncomeInterval; i++) b.Step();
            Assert.That(b.Deploy(Gate, guard), Is.False);
            b.Step();
            var income = facts.Single(f => f.Kind == BattleFactKind.Income);
            Assert.That((income.Tick, income.Amount), Is.EqualTo((BattleEconomy.IncomeInterval, BattleEconomy.IncomeAmount)));
            Assert.That(b.Deploy(Gate, guard));
            Assert.That(b.Balance, Is.Zero);
            var old = b.DeploymentAt(Gate);
            var withdraw = b.QuoteWithdraw(Gate).Trade.Value;
            var actions = b.Actions;
            b.Reset();
            facts.Clear();
            Assert.That(actions.Deploy(Gate, guard).Issue, Is.EqualTo(PlayerActionIssue.StaleRun));
            Assert.That(withdraw.Owner.Commit(withdraw, _ => true), Is.EqualTo(TradeIssue.StaleQuote));
            Assert.That(withdraw.Owner.QuoteWithdraw(old.Receipt).Issue, Is.EqualTo(TradeIssue.InvalidReceipt));
            Assert.That((b.Balance, b.Tick), Is.EqualTo((initial, 0)));
            Assert.That(b.DeploymentOrder, Is.Empty);
            Assert.That(facts, Is.Empty);
            Assert.That(b.Actions.Deploy(Gate, Card(b, Guard)).Accepted);
            Assert.That(b.DeploymentAt(Gate).InstanceId, Is.Not.EqualTo(old.InstanceId));
            Assert.That(b.DeploymentAt(Gate).Receipt, Is.Not.SameAs(old.Receipt));
        }

        [Test]
        public void SameGroupVariantsSpawnWithTheirOwnHealthSpeedAndDefinition()
        {
            var catalog = Samples();
            var editor = new DraftEditor(Draft(catalog));
            Assert.That(editor.SetRules(400, new[] { Guard, Lamp }), Is.EqualTo(StageRuleIssue.None));
            Assert.That(editor.AddGroup(0, 0), Is.EqualTo(PlanIssue.None));
            string[] ids = { "shoal:guard", "shoal:iron" };
            for (int i = 0; i < ids.Length; i++)
            {
                Assert.That(editor.SetGroup(0, i, 0, 1, 1, 0), Is.EqualTo(PlanIssue.None));
                Assert.That(editor.SetGroupEnemy(0, i, ids[i]), Is.EqualTo(PlanIssue.None));
            }
            var b = new Battle(new Stage(editor.Current));
            var intel = b.Actions.QueryIntel().Groups;
            var facts = Observe(b);
            Assert.That(b.Deploy(Gate, Card(b, Guard)));
            b.Start();
            b.Step();
            Assert.That(facts.Where(f => f.Kind == BattleFactKind.Spawned).Select(f => f.UnitId), Is.EqualTo(ids));
            Assert.That(b.Runners, Has.Count.EqualTo(2));
            for (int i = 0; i < ids.Length; i++)
            {
                Assert.That(catalog.TryGetEnemy(ids[i], out var enemy));
                Assert.That(intel[i].Group.Enemy, Is.SameAs(enemy));
                Assert.That(b.Runners[i].Enemy, Is.SameAs(enemy));
                Assert.That((b.Runners[i].Life, b.Runners[i].LastAdvance),
                    Is.EqualTo((enemy.Stats.MaxHealth, enemy.Stats.MoveSpeed)));
            }
            var light = b.Runners[0];
            var heavy = b.Runners[1];
            Assert.That(light.Enemy.GroupId, Is.EqualTo(heavy.Enemy.GroupId));
            Assert.That(light.InstanceId, Is.Not.EqualTo(heavy.InstanceId));
            Assert.That(light.Life, Is.LessThan(heavy.Life));
            Assert.That(light.RoadProgress, Is.GreaterThan(heavy.RoadProgress));
            for (int i = 0; i < 300 && b.Blocks == 0; i++) b.Step();
            Assert.That(b.DeploymentAt(Gate).Occupant, Is.SameAs(light));
            Assert.That(heavy.HeldAt, Is.EqualTo(-1));
        }

        [Test]
        public void PackTowerHitsTheFlyingInstanceWhileTheGroundUnitCannotInterceptIt()
        {
            var catalog = Samples();
            var editor = new DraftEditor(Draft(catalog, "tidegate"));
            Assert.That(editor.SetRules(400, new[] { Guard, Lamp }), Is.EqualTo(StageRuleIssue.None));
            Assert.That(editor.AddAirRoute("Flight", 0, Array.Empty<MapPosition>()), Is.EqualTo(PlanIssue.None));
            Assert.That(editor.SetGroup(0, 0, 1, 1, 30, 0), Is.EqualTo(PlanIssue.None));
            var b = new Battle(new Stage(editor.Current));
            Assert.That(b.Deploy(Gate, Card(b, Guard)) && b.Deploy(Post, Card(b, Lamp)));
            var facts = Observe(b);
            b.Start();
            b.Step();
            var flyer = b.Runners.Single();
            Assert.That(flyer.Airborne);
            for (int i = 0; i < 300 && b.State == Phase.Running; i++) b.Step();
            var hits = facts.Where(f => f.Kind == BattleFactKind.Hit).ToArray();
            Assert.That(hits, Is.Not.Empty);
            Assert.That(hits.All(f => f.SourceId == b.DeploymentAt(Post).InstanceId && f.TargetId == flyer.InstanceId));
            Assert.That(b.Blocks, Is.Zero);
        }

        [TestCase(Guard)]
        [TestCase(Lamp)]
        [TestCase(Net)]
        public void CustomCombatStatsAndTrapDurationAreUsedByTheInstalledInstance(string id)
        {
            var catalog = OtherCatalog();
            var definition = Definition(catalog, id);
            var b = Quay(catalog, 400, id);
            int slot = definition.Terrain == SiteKind.Ground ? Gate : Post;
            Assert.That(b.Deploy(slot, Card(b, id)));
            var post = b.DeploymentAt(slot);
            Assert.That(post.Stats, Is.SameAs(definition.Stats));
            Assert.That(post.Life, Is.EqualTo(definition.Stats.MaxHealth));
            var facts = Observe(b);
            b.Start();
            if (definition.Kind == DefenderKind.Trap)
            {
                for (int i = 0; i < 300 && post.Occupant == null; i++) b.Step();
                var held = post.Occupant;
                Assert.That(held, Is.Not.Null);
                for (int i = 0; i < definition.HoldTicks; i++) b.Step();
                Assert.That(post.Occupant, Is.SameAs(held));
                b.Step();
                Assert.That(post.Occupant, Is.Null);
                Assert.That(held.HeldAt, Is.EqualTo(-1));
            }
            else
            {
                for (int i = 0; i < 300 && !facts.Any(f => f.Kind == BattleFactKind.Hit && f.UnitId == id); i++) b.Step();
                var hit = facts.Single(f => f.Kind == BattleFactKind.Hit && f.UnitId == id);
                Assert.That((hit.SourceId, hit.Amount), Is.EqualTo((post.InstanceId, definition.Stats.AttackPower)));
            }
            Assert.That(b.QuoteWithdraw(slot).Trade.Value.Refund, Is.EqualTo(definition.Price / 2));
        }
    }
}
