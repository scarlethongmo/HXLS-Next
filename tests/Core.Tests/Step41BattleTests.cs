using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Hxls.Content;
using Hxls.Simulation;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed class Step41BattleTests
    {
        private const int Gate = 0, Post = 1;
        private static Stage Load(string name = "quay-drill") =>
            Stage.Parse(File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, name + ".json")));

        [Test]
        public void StartKeepsBothAnEmptyBoardAndAPlanningPurchase()
        {
            var map = Load();
            Assert.That(map.Id, Is.EqualTo("examples:quay-drill"));
            Assert.That(map.Network.Sites.Select(s => s.Id), Is.EqualTo(new[] { "gate", "post" }));
            Assert.That(map.Network.Waves.Single().Departures[0].Tick, Is.EqualTo(60));
            var battle = new Battle(map);
            Assert.That(battle.AllowedDefenders(SiteKind.Ground), Is.EqualTo(new[] { Roster.Guard }));
            Assert.That(battle.AllowedDefenders(SiteKind.Platform), Is.EqualTo(new[] { Roster.Beacon }));
            Assert.That(battle.DeploymentOrder, Is.Empty);
            Assert.That(battle.Balance, Is.EqualTo(210));
            battle.Start();
            Assert.That((battle.State, battle.Balance), Is.EqualTo((Phase.Running, 210)));
            Assert.That(battle.DeploymentOrder, Is.Empty);

            var prepared = new Battle(map);
            Assert.That(prepared.Deploy(Post, Roster.Beacon));
            var tower = prepared.DeploymentAt(Post);
            prepared.Start();
            Assert.That(prepared.DeploymentAt(Post), Is.SameAs(tower));
            Assert.That((prepared.State, prepared.Balance), Is.EqualTo((Phase.Running, 90)));
            Assert.That(battle.DeploymentOrder, Is.Empty);
        }

        [Test]
        public void RunningPurchasesCrossExactlyOneIncomeBoundary()
        {
            var b = new Battle(Load());
            int notices = 0;
            b.DeploymentChanged += (_, _, _) => notices++;
            b.Start();
            var denied = b.QuoteDeploy(Post, Roster.Watch);
            Assert.That(denied.Placement, Is.EqualTo(PlacementIssue.NotInRoster));
            Assert.That(denied.Trade, Is.Null);
            Assert.That(denied.Allowed || b.Deploy(Post, Roster.Watch), Is.False);
            Assert.That((b.Balance, notices), Is.EqualTo((210, 0)));
            Assert.That(b.DeploymentOrder, Is.Empty);
            Assert.That(b.Deploy(Post, Roster.Beacon));
            var beacon = b.DeploymentAt(Post);
            Assert.That(b.Deploy(Post, Roster.Beacon), Is.False);
            Assert.That((b.Balance, notices), Is.EqualTo((90, 1)));

            for (int i = 0; i < 29; i++) b.Step();
            var shortQuote = b.QuoteDeploy(Gate, Roster.Guard);
            Assert.That(shortQuote.Issue, Is.EqualTo(TradeIssue.InsufficientFunds));
            Assert.That(shortQuote.Trade.Value.Shortfall, Is.EqualTo(10));
            Assert.That(b.Deploy(Gate, Roster.Guard), Is.False);
            Assert.That(b.DeploymentAt(Gate), Is.Null);
            b.SetPaused(true);
            b.Step();
            Assert.That((b.Tick, b.Balance, notices), Is.EqualTo((29, 90, 1)));
            b.SetPaused(false);
            b.Step();
            Assert.That((b.Tick, b.Balance), Is.EqualTo((30, 100)));
            Assert.That(b.QuoteDeploy(Gate, Roster.Guard).Allowed);
            Assert.That(b.Deploy(Gate, Roster.Guard));
            var guard = b.DeploymentAt(Gate);
            Assert.That(b.QuoteDeploy(Gate, Roster.Guard).Issue, Is.EqualTo(TradeIssue.SameDefender));
            Assert.That(b.Deploy(Gate, Roster.Guard), Is.False);
            Assert.That(b.DeploymentAt(Gate), Is.SameAs(guard));
            Assert.That(b.DeploymentAt(Post), Is.SameAs(beacon));
            Assert.That(b.DeploymentOrder, Is.EqualTo(new[] { Post, Gate }));
            Assert.That((b.Balance, notices), Is.EqualTo((0, 2)));
        }

        [Test]
        public void RejectedReplacementPreservesPurchaseAndReasonCodes()
        {
            var b = new Battle(Load());
            Assert.That(b.Deploy(Post, Roster.Beacon));
            var tower = b.DeploymentAt(Post);
            var receipt = b.QuoteWithdraw(Post).Trade.Value.Previous;
            var state = (tower.Life, tower.ReadyTick, tower.Attack);
            int notices = 0;
            b.DeploymentChanged += (_, _, _) => notices++;
            Assert.That(b.QuoteDeploy(Post, Roster.Snare).Placement, Is.EqualTo(PlacementIssue.WrongTerrain));
            Assert.That(b.QuoteDeploy(Post, Defender.Tower("local:other", 100, 5)).Issue,
                Is.EqualTo(TradeIssue.UnknownDefender));
            Assert.That(b.QuoteDeploy(Post, Defender.Tower(Roster.Watch.Id, 100, 5)).Placement,
                Is.EqualTo(PlacementIssue.Unlisted));
            Assert.That(b.QuoteDeploy(Post, Roster.Watch).Placement, Is.EqualTo(PlacementIssue.NotInRoster));
            Assert.That(b.Deploy(Post, Roster.Watch), Is.False);
            Assert.That(b.DeploymentAt(Post), Is.SameAs(tower));
            Assert.That((tower.Life, tower.ReadyTick, tower.Attack), Is.EqualTo(state));
            Assert.That(b.QuoteWithdraw(Post).Trade.Value.Previous, Is.SameAs(receipt));
            Assert.That((b.Balance, notices), Is.EqualTo((90, 0)));
            Assert.That(b.DeploymentOrder, Is.EqualTo(new[] { Post }));
            Assert.That(b.Withdraw(Post));
            Assert.That(b.Balance, Is.EqualTo(210));
        }

        [Test]
        public void BannedReplacementCannotRefreshAWoundedGuardInCombat()
        {
            var b = new Battle(Load());
            Assert.That(b.Deploy(Gate, Roster.Guard));
            var guard = b.DeploymentAt(Gate);
            b.Start();
            // Wait for a real exchange of blows, without pinning a specific combat tick.
            while (b.State == Phase.Running && (guard.Life == guard.Stats.MaxHealth ||
                guard.Attack != AttackPhase.Cooldown || guard.Occupant == null)) b.Step();
            Assert.That(b.State, Is.EqualTo(Phase.Running));
            Assert.That(guard.Life, Is.InRange(1, guard.Stats.MaxHealth - 1));
            Assert.That(guard.ReadyTick, Is.GreaterThan(b.Tick));
            Assert.That(b.Deploy(Post, Roster.Beacon));
            var order = b.DeploymentOrder.ToArray();
            var state = (guard.Life, guard.Attack, guard.ReadyTick, guard.ImpactTick, guard.Occupant);
            var withdrawal = b.QuoteWithdraw(Gate).Trade.Value;
            int balance = b.Balance, notices = 0;
            b.DeploymentChanged += (_, _, _) => notices++;

            var quote = b.QuoteDeploy(Gate, Roster.Snare);
            Assert.That(quote.Placement, Is.EqualTo(PlacementIssue.NotInRoster));
            Assert.That(quote.Trade, Is.Null);
            Assert.That(quote.Allowed, Is.False);
            Assert.That(b.Deploy(Gate, Roster.Snare), Is.False);
            Assert.That(b.DeploymentAt(Gate), Is.SameAs(guard));
            Assert.That((guard.Life, guard.Attack, guard.ReadyTick, guard.ImpactTick, guard.Occupant), Is.EqualTo(state));
            Assert.That(b.QuoteWithdraw(Gate).Trade.Value.Previous, Is.SameAs(withdrawal.Previous));
            Assert.That(b.DeploymentOrder, Is.EqualTo(order));
            Assert.That((b.Balance, notices), Is.EqualTo((balance, 0)));
            Assert.That(b.Withdraw(Gate));
            Assert.That(b.Balance, Is.EqualTo(balance + 50));
        }

        [Test]
        public void ResetAndConcurrentBattlesUseTheirOwnStartingBalances()
        {
            var map = Load();
            var first = new Battle(map);
            Assert.That(first.Deploy(Gate, Roster.Guard));
            first.Start();
            for (int i = 0; i < 30; i++) first.Step();
            var second = new Battle(map);
            var old = new Battle(Load("twinwake"));
            Assert.That(second.Balance, Is.EqualTo(210));
            Assert.That(second.DeploymentOrder, Is.Empty);
            Assert.That(second.Deploy(Post, Roster.Beacon));
            first.Reset();
            Assert.That(first.DeploymentOrder, Is.Empty);
            Assert.That((first.Balance, first.Tick, first.State), Is.EqualTo((210, 0, Phase.Planning)));
            Assert.That(second.UnitAt(Post), Is.SameAs(Roster.Beacon));
            Assert.That((second.Balance, old.Balance), Is.EqualTo((90, 400)));
            Assert.That(old.Map.Rules.IsDefault);
            Assert.That(old.AllowedDefenders(SiteKind.Ground), Is.EqualTo(Roster.For(SiteKind.Ground)));
            Assert.That(old.AllowedDefenders(SiteKind.Platform), Is.EqualTo(Roster.For(SiteKind.Platform)));
        }

        [Test]
        public void ListFiltersOnlyByTerrainAndMembership()
        {
            var e = new DraftEditor(StageDraft.Parse(File.ReadAllText(
                Path.Combine(TestContext.CurrentContext.TestDirectory, "quay-drill.json"))));
            Assert.That(e.SetRules(0, new[] { "base:watch", "base:beacon" }), Is.EqualTo(StageRuleIssue.None));
            var b = new Battle(Stage.Parse(e.Current.ToJson()));
            var empty = b.AllowedDefenders(SiteKind.Ground);
            Assert.That(empty, Is.Empty);
            Assert.Throws<NotSupportedException>(() => ((IList<Defender>)empty).Add(Roster.Guard));
            Assert.That(b.AllowedDefenders(SiteKind.Platform), Is.EqualTo(new[] { Roster.Beacon, Roster.Watch }));
            Assert.That(b.QuoteDeploy(Post, Roster.Beacon).Issue, Is.EqualTo(TradeIssue.InsufficientFunds));
        }
    }
}
