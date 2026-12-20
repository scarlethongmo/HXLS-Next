using System.Collections.Generic;
using System.Linq;
using Hxls.Content;
using Hxls.Simulation;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed partial class Step42C2Tests
    {
        // Compare both public entry points against the actual quote, including null Trade.
        private static void DeniedTrade(Battle b, int slot, Defender unit, PlacementIssue placement,
            TradeIssue? issue = null, bool withdraw = false)
        {
            var quote = withdraw ? b.QuoteWithdraw(slot) : b.QuoteDeploy(slot, unit);
            Assert.That(quote.Allowed, Is.False);
            Assert.That(quote.Placement, Is.EqualTo(placement));
            Assert.That(quote.Issue, Is.EqualTo(issue));
            Assert.That(quote.Trade.HasValue, Is.EqualTo(issue.HasValue));
            var before = (b.Balance, b.Tick, b.State, b.DeploymentAt(slot));
            var order = b.DeploymentOrder.ToArray();
            int notices = 0;
            void Observe(DeploymentChange change, Deployment old, Deployment next) => notices++;
            b.DeploymentChanged += Observe;
            var result = withdraw ? b.Actions.Withdraw(slot) : b.Actions.Deploy(slot, unit);
            Reject(result, b.Actions, withdraw ? PlayerActionKind.Withdraw : PlayerActionKind.Deploy,
                PlayerActionIssue.TradeRejected, b.WaveIndex);
            Assert.That(result.Quote, Is.EqualTo(quote));
            Assert.That(withdraw ? b.Withdraw(slot) : b.Deploy(slot, unit), Is.False);
            b.DeploymentChanged -= Observe;
            Assert.That(notices, Is.Zero);
            Assert.That((b.Balance, b.Tick, b.State, b.DeploymentAt(slot)), Is.EqualTo(before));
            Assert.That(b.DeploymentOrder, Is.EqualTo(order));
        }

        [Test]
        public void QuayTradeFailuresRetainPlacementAndEconomicPrecedence()
        {
            var b = new Battle(Load("quay-drill"));
            Assert.That(b.Actions.Deploy(1, Roster.Beacon).Accepted);
            DeniedTrade(b, -1, Roster.Beacon, PlacementIssue.Outside);
            DeniedTrade(b, 2, null, PlacementIssue.Outside, withdraw: true);
            DeniedTrade(b, 0, null, PlacementIssue.Empty, withdraw: true);
            DeniedTrade(b, 0, Roster.Watch, PlacementIssue.WrongTerrain);
            DeniedTrade(b, 1, Roster.Watch, PlacementIssue.NotInRoster);
            DeniedTrade(b, 1, Defender.Tower(Roster.Beacon.Id, 100, 5), PlacementIssue.Unlisted);
            DeniedTrade(b, 1, null, PlacementIssue.None, TradeIssue.UnknownDefender);
            DeniedTrade(b, 1, Defender.Tower("test:unknown", 100, 5), PlacementIssue.None, TradeIssue.UnknownDefender);
            DeniedTrade(b, 1, Roster.Beacon, PlacementIssue.None, TradeIssue.SameDefender);
            DeniedTrade(b, 0, Roster.Guard, PlacementIssue.None, TradeIssue.InsufficientFunds);
            Assert.That(b.Balance, Is.EqualTo(90));
        }

        [Test]
        public void PausedQuayRequotesAtIncomeBoundaryAndKeepsFirstDepartureTick()
        {
            var b = new Battle(Load("quay-drill"));
            var a = b.Actions;
            int notices = 0;
            b.DeploymentChanged += (_, _, _) => notices++;
            var preview = b.QuoteDeploy(0, Roster.Guard);
            Assert.That(preview.Allowed);
            Assert.That(a.Deploy(1, Roster.Beacon).InstanceId, Is.EqualTo(1L));
            Assert.That(a.ConfirmStart().Accepted);
            for (int i = 0; i < 29; i++) b.Step();
            b.SetPaused(true);
            var denied = a.Deploy(0, Roster.Guard);
            Reject(denied, a, PlayerActionKind.Deploy, PlayerActionIssue.TradeRejected, 0);
            Assert.That(denied.Quote.Value.Trade.Value.Shortfall, Is.EqualTo(10));
            b.Step();
            Assert.That((b.Tick, b.Balance, notices), Is.EqualTo((29, 90, 1)));
            b.SetPaused(false);
            b.Step();
            Assert.That((b.Tick, b.Balance), Is.EqualTo((30, 100)));
            var live = b.QuoteDeploy(0, Roster.Guard);
            var bought = a.Deploy(0, Roster.Guard);
            Assert.That(bought.Quote, Is.EqualTo(live));
            Assert.That(bought.InstanceId, Is.EqualTo(2L));
            Assert.That((b.Balance, notices), Is.EqualTo((0, 2)));
            for (int i = 0; i < 30; i++) b.Step();
            Assert.That((b.Tick, b.Spawned), Is.EqualTo((60, 0)));
            b.Step();
            Assert.That((b.Tick, b.Spawned), Is.EqualTo((61, 1)));
        }

        [Test]
        public void RunningReplacementShortfallPreservesTheOriginalReceiptAndOccupant()
        {
            var b = new Battle(Load("moonhook"));
            var a = b.Actions;
            Assert.That(a.Deploy(0, Roster.Guard).Accepted);
            Assert.That(a.Deploy(1, Roster.Beacon).Accepted);
            Assert.That(a.Deploy(2, Roster.Watch).Accepted);
            var prior = b.QuoteDeploy(1, Roster.Watch);
            Assert.That(prior.Allowed);
            Assert.That(a.ConfirmStart().Accepted);
            var current = b.QuoteDeploy(1, Roster.Watch).Trade.Value;
            Assert.That((current.Refund, current.Shortfall, current.BalanceDelta), Is.EqualTo((60, 40, 0)));
            DeniedTrade(b, 1, Roster.Watch, PlacementIssue.None, TradeIssue.InsufficientFunds);
            Assert.That(b.QuoteWithdraw(1).Trade.Value.Previous, Is.SameAs(prior.Trade.Value.Previous));
            Assert.That(b.Balance, Is.EqualTo(40));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TwoPlatformsKeepIdentityAndOrderThroughReplacementAndWithdrawal(bool paused)
        {
            var stage = Load("bellport");
            var b = new Battle(stage);
            var legacy = new Battle(stage);
            var a = b.Actions;
            var notices = new List<(DeploymentChange, Deployment, Deployment, int)>();
            b.DeploymentChanged += (change, old, next) => notices.Add((change, old, next, b.Balance));
            var north = a.Deploy(1, Roster.Beacon);
            var south = a.Deploy(2, Roster.Beacon);
            Assert.That(legacy.Deploy(1, Roster.Beacon) && legacy.Deploy(2, Roster.Beacon));
            var first = b.DeploymentAt(1);
            var second = b.DeploymentAt(2);
            Assert.That((north.SiteId, south.SiteId), Is.EqualTo(("north", "south")));
            Assert.That(north.InstanceId, Is.EqualTo(first.InstanceId));
            Assert.That(south.InstanceId, Is.EqualTo(second.InstanceId));
            Assert.That(north.InstanceId, Is.Not.EqualTo(south.InstanceId));
            var planning = b.QuoteDeploy(1, Roster.Watch);
            if (paused)
            {
                Assert.That(a.ConfirmStart().Accepted);
                legacy.Start();
                b.SetPaused(true);
                legacy.SetPaused(true);
            }
            foreach (int slot in new[] { 1, 1, 2 })
            {
                var selected = a.SelectSite(slot);
                Assert.That(selected.Accepted);
                Assert.That(selected.Kind, Is.EqualTo(PlayerActionKind.SelectSite));
                Assert.That(selected.SiteId, Is.EqualTo(slot == 1 ? "north" : "south"));
                Assert.That(selected.InstanceId, Is.EqualTo(b.DeploymentAt(slot).InstanceId));
                Assert.That(selected.Change, Is.Null);
                var cancel = a.CancelSelection(slot);
                Assert.That(cancel.SiteId, Is.EqualTo(selected.SiteId));
                Assert.That(cancel.InstanceId, Is.Null);
                Assert.That(cancel.Change, Is.Null);
            }
            Assert.That((notices.Count, b.Balance), Is.EqualTo((2, 160)));
            var price = b.QuoteDeploy(1, Roster.Watch);
            Assert.That(planning.Trade.Value.Refund, Is.EqualTo(120));
            Assert.That(price.Trade.Value.Refund, Is.EqualTo(paused ? 60 : 120));
            var swap = a.Deploy(1, Roster.Watch);
            Assert.That(legacy.Deploy(1, Roster.Watch));
            var replacement = b.DeploymentAt(1);
            Assert.That(swap.Accepted);
            Assert.That(swap.Source, Is.SameAs(a));
            Assert.That(swap.Kind, Is.EqualTo(PlayerActionKind.Deploy));
            Assert.That(swap.Change, Is.EqualTo(DeploymentChange.Replaced));
            Assert.That(swap.Quote, Is.EqualTo(price));
            Assert.That((swap.SiteId, swap.DefenderId), Is.EqualTo(("north", Roster.Watch.Id)));
            Assert.That(swap.InstanceId, Is.EqualTo(replacement.InstanceId));
            Assert.That(swap.InstanceId, Is.Not.EqualTo(north.InstanceId));
            Assert.That(b.DeploymentOrder, Is.EqualTo(new[] { 1, 2 }));
            Assert.That(b.Balance, Is.EqualTo(legacy.Balance));
            Assert.That(notices[2], Is.EqualTo((DeploymentChange.Replaced, first, replacement, b.Balance)));
            DeniedTrade(b, 1, Roster.Watch, PlacementIssue.None, TradeIssue.SameDefender);

            var quote = b.QuoteWithdraw(1);
            var removed = a.Withdraw(1);
            Assert.That(legacy.Withdraw(1));
            Assert.That(removed.Accepted);
            Assert.That(removed.Kind, Is.EqualTo(PlayerActionKind.Withdraw));
            Assert.That(removed.Change, Is.EqualTo(DeploymentChange.Withdrawn));
            Assert.That(removed.Quote, Is.EqualTo(quote));
            Assert.That(quote.Trade.Value.BalanceDelta, Is.EqualTo(paused ? 70 : 140));
            Assert.That((removed.SiteId, removed.DefenderId, removed.InstanceId),
                Is.EqualTo((swap.SiteId, swap.DefenderId, swap.InstanceId)));
            Assert.That(b.DeploymentAt(1), Is.Null);
            Assert.That(b.DeploymentAt(2), Is.SameAs(second));
            Assert.That(b.DeploymentOrder, Is.EqualTo(legacy.DeploymentOrder));
            Assert.That((b.Tick, b.IsPaused, b.Balance), Is.EqualTo((0, paused, legacy.Balance)));
            Assert.That(notices.Count, Is.EqualTo(4));
            Assert.That(notices[3], Is.EqualTo((DeploymentChange.Withdrawn, replacement, (Deployment)null, b.Balance)));
            DeniedTrade(b, 1, null, PlacementIssue.Empty, withdraw: true);
        }

        [Test]
        public void EmptyRosterForTerrainStillAllowsSelectionButNeverInvalidSlots()
        {
            var editor = new DraftEditor(StageDraft.Parse(Json("quay-drill")));
            Assert.That(editor.SetRules(0, new[] { Roster.Watch.Id }), Is.EqualTo(StageRuleIssue.None));
            var b = new Battle(Stage.Parse(editor.Current.ToJson()));
            var a = b.Actions;
            Assert.That(b.AllowedDefenders(SiteKind.Ground), Is.Empty);
            Assert.That(a.SelectSite(0).SiteId, Is.EqualTo("gate"));
            Assert.That(a.CancelSelection(0).Accepted);
            foreach (int slot in new[] { -1, 2, int.MaxValue })
            {
                Reject(a.SelectSite(slot), a, PlayerActionKind.SelectSite, PlayerActionIssue.InvalidSite, 0);
                Reject(a.CancelSelection(slot), a, PlayerActionKind.CancelSelection, PlayerActionIssue.InvalidSite, 0);
            }
            Assert.That(b.Balance, Is.Zero);
            Assert.That(b.DeploymentOrder, Is.Empty);
        }
    }
}
