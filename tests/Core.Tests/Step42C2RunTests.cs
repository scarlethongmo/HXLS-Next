using System;
using System.Collections.Generic;
using Hxls.Content;
using Hxls.Simulation;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed partial class Step42C2Tests
    {
        private static void RejectRoadActions(PlayerActions a, PlayerActionIssue issue, int wave)
        {
            Assert.That(a.QueryIntel(), Is.Null);
            Reject(a.ViewIntel(0), a, PlayerActionKind.ViewIntel, issue, wave);
            Reject(a.SelectSite(0), a, PlayerActionKind.SelectSite, issue, wave);
            Reject(a.CancelSelection(0), a, PlayerActionKind.CancelSelection, issue, wave);
            Reject(a.Deploy(0, Roster.Guard), a, PlayerActionKind.Deploy, issue, wave);
            Reject(a.Withdraw(0), a, PlayerActionKind.Withdraw, issue, wave);
        }

        private static void Blocked(PlayerActions a, PlayerActionIssue issue, int wave)
        {
            RejectRoadActions(a, issue, wave);
            Reject(a.ConfirmStart(), a, PlayerActionKind.ConfirmStart, issue, wave);
        }

        [Test]
        public void ParallelBattlesCanShareMapAndInstanceNumbersButNeverActionSources()
        {
            var map = Load("quay-drill");
            var left = new Battle(map, requireOpeningIntel: true);
            var right = new Battle(map, requireOpeningIntel: true);
            var purchase = left.Actions.Deploy(1, Roster.Beacon);
            var other = right.Actions.Deploy(1, Roster.Beacon);
            Assert.That(purchase.Accepted && other.Accepted);
            Assert.That((purchase.SiteId, purchase.DefenderId, purchase.InstanceId),
                Is.EqualTo((other.SiteId, other.DefenderId, other.InstanceId)));
            Assert.That(purchase.Source, Is.SameAs(left.Actions));
            Assert.That(other.Source, Is.SameAs(right.Actions));
            Assert.That(other.Source, Is.Not.SameAs(purchase.Source));
            Assert.That(left.Actions.ViewIntel(0).Accepted);
            Assert.That(left.Actions.ConfirmStart().Accepted);
            Reject(right.Actions.ConfirmStart(), right.Actions, PlayerActionKind.ConfirmStart, PlayerActionIssue.IntelRequired, 0);
            right.Reset();
            Assert.That(other.Source, Is.Not.SameAs(right.Actions));
            Assert.That(left.Actions, Is.SameAs(purchase.Source));
            Assert.That(left.Actions.Withdraw(1).InstanceId, Is.EqualTo(purchase.InstanceId));
            Assert.That((left.Balance, right.Balance), Is.EqualTo((150, 210)));
        }

        [Test]
        public void ResetInvalidatesOldCommandsBeforeNotifyingAndRestoresOpeningRequirement()
        {
            var b = new Battle(Load("quay-drill"), requireOpeningIntel: true);
            var old = b.Actions;
            var purchase = old.Deploy(1, Roster.Beacon);
            Assert.That(old.ViewIntel(0).Accepted && old.ConfirmStart().Accepted);
            b.Step();
            b.SetPaused(true);
            int resets = 0;
            b.DeploymentChanged += (reason, previous, current) =>
            {
                if (reason != DeploymentChange.Reset) return;
                Assert.That(++resets, Is.EqualTo(1));
                Assert.That(previous, Is.Null);
                Assert.That(current, Is.Null);
                Assert.That(b.Actions, Is.Not.SameAs(old));
                Assert.That(b.Actions.OpeningIntelViewed, Is.False);
                Blocked(old, PlayerActionIssue.StaleRun, -1);
                Blocked(b.Actions, PlayerActionIssue.Busy, 0);
                b.Reset();
            };
            b.Reset();
            Assert.That(resets, Is.EqualTo(1));
            Assert.That((b.State, b.IsPaused, b.Tick, b.Balance), Is.EqualTo((Phase.Planning, false, 0, 210)));
            Assert.That(b.DeploymentOrder, Is.Empty);
            Assert.That(b.Actions.RequiresOpeningIntel);
            Assert.That(purchase.Source, Is.SameAs(old));
            Assert.That(purchase.WaveIndex, Is.Zero);
            Assert.That(purchase.Source, Is.Not.SameAs(b.Actions));
            Blocked(old, PlayerActionIssue.StaleRun, -1);
            b.Start();
            Reject(b.Actions.ConfirmStart(), b.Actions, PlayerActionKind.ConfirmStart, PlayerActionIssue.IntelRequired, 0);
            var fresh = b.Actions.Deploy(1, Roster.Beacon);
            Reject(old.Withdraw(1), old, PlayerActionKind.Withdraw, PlayerActionIssue.StaleRun, -1);
            Assert.That(b.DeploymentAt(1).InstanceId, Is.EqualTo(fresh.InstanceId));
            Assert.That(b.Actions.ViewIntel(0).Accepted && b.Actions.ConfirmStart().Accepted);
        }

        [Test]
        public void PurchaseCallbackSeesCommittedStateButCannotReenterEitherApi()
        {
            var b = new Battle(Load("quay-drill"));
            var a = b.Actions;
            int notices = 0;
            b.DeploymentChanged += (reason, previous, current) =>
            {
                Assert.That(++notices, Is.EqualTo(1));
                Assert.That(reason, Is.EqualTo(DeploymentChange.Placed));
                Assert.That(previous, Is.Null);
                Assert.That(current, Is.SameAs(b.DeploymentAt(1)));
                Assert.That(b.Balance, Is.EqualTo(90));
                Blocked(a, PlayerActionIssue.Busy, 0);
                Reject(a.Withdraw(1), a, PlayerActionKind.Withdraw, PlayerActionIssue.Busy, 0);
                Assert.That(b.QuoteWithdraw(1).Placement, Is.EqualTo(PlacementIssue.Busy));
                Assert.That(b.Withdraw(1), Is.False);
                b.Start();
                b.Step();
                b.Reset();
            };
            var result = a.Deploy(1, Roster.Beacon);
            Assert.That(result.InstanceId, Is.EqualTo(b.DeploymentAt(1).InstanceId));
            Assert.That((notices, b.State, b.Tick, b.Balance), Is.EqualTo((1, Phase.Planning, 0, 90)));
            Assert.That(b.Actions, Is.SameAs(a));
            Assert.That(a.OpeningIntelViewed, Is.False);
            Assert.That(a.ConfirmStart().Accepted);
        }

        [Test]
        public void DestructionInvalidatesTheInstanceWithoutRefundOrWithdrawal()
        {
            var editor = new DraftEditor(StageDraft.Parse(Json("tidegate")));
            Assert.That(editor.SetGroup(0, 0, 0, 1, 1, 0), Is.EqualTo(PlanIssue.None));
            Assert.That(editor.SetGroupEnemy(0, 0, "base:brute"), Is.EqualTo(PlanIssue.None));
            var b = new Battle(new Stage(editor.Current));
            var a = b.Actions;
            var changes = new List<DeploymentChange>();
            var placed = a.Deploy(0, Roster.Guard);
            var guard = b.DeploymentAt(0);
            b.DeploymentChanged += (change, previous, current) =>
            {
                changes.Add(change);
                if (change != DeploymentChange.Destroyed) return;
                Assert.That(previous, Is.SameAs(guard));
                Assert.That(current, Is.Null);
                Blocked(a, PlayerActionIssue.Busy, 0);
                b.Step();
                b.SetPaused(true);
                b.Reset();
            };
            Assert.That(a.ConfirmStart().Accepted);
            for (int i = 0; i < 255; i++) b.Step();
            Assert.That((b.Tick, b.IsPaused, b.Balance, guard.Life), Is.EqualTo((255, false, 380, 0)));
            Assert.That(a.SelectSite(0).InstanceId, Is.Null);
            DeniedTrade(b, 0, null, PlacementIssue.Empty, withdraw: true);
            var again = a.Deploy(0, Roster.Guard);
            Assert.That(again.Change, Is.EqualTo(DeploymentChange.Placed));
            Assert.That(again.InstanceId, Is.EqualTo(b.DeploymentAt(0).InstanceId));
            Assert.That(placed.InstanceId, Is.EqualTo(guard.InstanceId));
            Assert.That(again.InstanceId, Is.Not.EqualTo(placed.InstanceId));
            Assert.That((again.Source, again.SiteId, again.DefenderId), Is.EqualTo((placed.Source, placed.SiteId, placed.DefenderId)));
            Assert.That(changes, Is.EqualTo(new[] { DeploymentChange.Destroyed, DeploymentChange.Placed }));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void TerminalPhasesRejectInteractionsButRetainTradePriorities(bool defended)
        {
            var b = new Battle(Load("tidegate"));
            var a = b.Actions;
            if (defended)
            {
                Assert.That(a.Deploy(0, Roster.Snare).Accepted);
                Assert.That(a.Deploy(1, Roster.Beacon).Accepted);
            }
            Assert.That(a.ConfirmStart().Accepted);
            for (int i = 0; i < 500 && b.State == Phase.Running; i++) b.Step();
            Assert.That(b.State, Is.EqualTo(defended ? Phase.Victory : Phase.Defeat));
            var end = (b.Tick, b.Balance, b.Health, b.State);
            Assert.That(a.QueryIntel(), Is.Null);
            Reject(a.ViewIntel(-1, ""), a, PlayerActionKind.ViewIntel, PlayerActionIssue.WrongPhase, 0);
            Reject(a.SelectSite(-1), a, PlayerActionKind.SelectSite, PlayerActionIssue.WrongPhase, 0);
            Reject(a.CancelSelection(0), a, PlayerActionKind.CancelSelection, PlayerActionIssue.WrongPhase, 0);
            Reject(a.ConfirmStart(), a, PlayerActionKind.ConfirmStart, PlayerActionIssue.WrongPhase, 0);
            DeniedTrade(b, 1, Roster.Beacon, PlacementIssue.None, TradeIssue.BattleEnded);
            DeniedTrade(b, 1, Roster.Guard, PlacementIssue.WrongTerrain);
            if (defended) DeniedTrade(b, 1, null, PlacementIssue.None, TradeIssue.BattleEnded, withdraw: true);
            else DeniedTrade(b, 1, null, PlacementIssue.Empty, withdraw: true);
            b.Start();
            b.Step();
            Assert.That((b.Tick, b.Balance, b.Health, b.State), Is.EqualTo(end));
        }

        [Test]
        public void CustomCombatDefinitionsStillStartFreelyAndReportTheInstalledUnit()
        {
            var variant = Defender.Tower(Roster.Beacon.Id, 100, 5);
            var b = new Battle(Load("quay-drill"), variant);
            Assert.That(b.Actions.RequiresOpeningIntel, Is.False);
            var result = b.Actions.Deploy(1, Roster.Beacon);
            Assert.That(result.Accepted);
            Assert.That(b.UnitAt(1), Is.SameAs(variant));
            Assert.That(result.DefenderId, Is.EqualTo(variant.Id));
            Assert.That(result.InstanceId, Is.EqualTo(b.DeploymentAt(1).InstanceId));
            Assert.That(b.Actions.ConfirmStart().Accepted);
            Assert.That((b.State, b.Balance), Is.EqualTo((Phase.Running, 90)));
        }

        [Test]
        public void TidewayKeepsGridTradesPauseAndBothStartPaths()
        {
            var stage = Load("tideway");
            Assert.Throws<ArgumentException>(() => new Battle(stage, requireOpeningIntel: true));
            var b = new Battle(stage);
            var a = b.Actions;
            RejectRoadActions(a, PlayerActionIssue.WrongMap, -1);
            b.DeploymentChanged += (_, _, _) => Blocked(b.Actions, PlayerActionIssue.Busy, -1);
            Assert.That(b.ToggleTower(21));
            Assert.That(b.ToggleTower(21));
            Assert.That(b.Balance, Is.EqualTo(400));
            Assert.That(b.ToggleTower(21) && b.ToggleTower(24));
            var start = a.ConfirmStart();
            Assert.That(start.Accepted);
            Assert.That(start.WaveIndex, Is.EqualTo(-1));
            b.SetPaused(true);
            b.Step();
            Assert.That(b.Tick, Is.Zero);
            b.SetPaused(false);
            for (int i = 0; i < 395; i++) b.Step();
            Assert.That((b.State, b.Tick, b.Defeated, b.Health), Is.EqualTo((Phase.Victory, 395, 8, 3)));
            RejectRoadActions(a, PlayerActionIssue.WrongMap, -1);
            b.Reset();
            Blocked(a, PlayerActionIssue.StaleRun, -1);
            Assert.That(b.DeploymentOrder, Is.Empty);
            b.Start();
            b.Step();
            Assert.That((b.State, b.Tick, b.Spawned, b.Balance), Is.EqualTo((Phase.Running, 1, 1, 400)));
        }
    }
}
