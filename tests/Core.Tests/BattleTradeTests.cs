using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Hxls.Content;
using Hxls.Simulation;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed class BattleTradeTests
    {
        private static StageDraft Load(string name = "tidegate") => StageDraft.Parse(File.ReadAllText(
            Path.Combine(TestContext.CurrentContext.TestDirectory, name + ".json")));

        private static void Steps(Battle b, int count)
        {
            for (int i = 0; i < count; i++) b.Step();
        }

        [Test]
        public void FormalPlacementRejectsUnknownSpoofedAndInvalidUnitsWithoutConsumingIds()
        {
            var b = new Battle(new Stage(Load()));
            var unknown = Defender.Tower("test:custom", 800, 1);
            var forged = Defender.Tower(Roster.Watch.Id, 800, 1);
            Assert.That(b.QuoteDeploy(1, unknown).Issue, Is.EqualTo(TradeIssue.UnknownDefender));
            Assert.That(b.QuoteDeploy(1, forged).Placement, Is.EqualTo(PlacementIssue.Unlisted));
            Assert.That(b.QuoteDeploy(int.MinValue, Roster.Watch).Placement, Is.EqualTo(PlacementIssue.Outside));
            Assert.That(b.QuoteDeploy(0, Roster.Watch).Placement, Is.EqualTo(PlacementIssue.WrongTerrain));
            Assert.That(b.QuoteWithdraw(1).Placement, Is.EqualTo(PlacementIssue.Empty));
            Assert.That(b.Deploy(1, unknown) || b.Deploy(1, forged) || b.Deploy(int.MaxValue, null), Is.False);
            Assert.That(b.Deploy(1, Roster.Watch));
            Assert.That((b.DeploymentAt(1).InstanceId, b.Balance), Is.EqualTo((1L, 260)));
            Assert.That(b.Withdraw(1));
            Assert.That(b.Balance, Is.EqualTo(400));
        }

        [Test]
        public void QuoteIsRecalculatedAfterLaunchAndPauseDoesNotAdvanceTheIncomeClock()
        {
            var b = new Battle(new Stage(Load()));
            var changes = new List<DeploymentChange>();
            b.DeploymentChanged += (reason, previous, current) => changes.Add(reason);
            Assert.That(b.Deploy(1, Roster.Beacon));
            var planning = b.QuoteDeploy(1, Roster.Watch).Trade.Value;
            Assert.That((planning.OldPrice, planning.NewPrice, planning.Refund, planning.BalanceAfter),
                Is.EqualTo((120, 140, 120, 260)));
            b.Start();
            Assert.That(b.QuoteWithdraw(1).Trade.Value.Refund, Is.EqualTo(60));
            Steps(b, 29);
            Assert.That((b.Balance, b.NextIncomeTick), Is.EqualTo((280, 30L)));
            b.SetPaused(true);
            Steps(b, 300);
            Assert.That((b.Tick, b.Balance), Is.EqualTo((29, 280)));
            b.SetPaused(false);
            b.Step();
            b.SetPaused(true);
            var live = b.QuoteDeploy(1, Roster.Watch).Trade.Value;
            Assert.That((live.BalanceBefore, live.Refund, live.BalanceAfter), Is.EqualTo((290, 60, 210)));
            Assert.That(b.Deploy(1, Roster.Watch));
            Assert.That(b.Balance, Is.EqualTo(210));
            Assert.That(b.Withdraw(1));
            Assert.That(b.Balance, Is.EqualTo(280));
            Assert.That(changes, Is.EqualTo(new[]
                { DeploymentChange.Placed, DeploymentChange.Replaced, DeploymentChange.Withdrawn }));
            Assert.That(b.Tick, Is.EqualTo(30));
        }

        [Test]
        public void InsufficientFundsPreserveSeatTargetAndAttackClockEvenAtImpact()
        {
            var e = new DraftEditor(Load());
            Assert.That(e.PlaceGroundOnRoad(0, 650, 250, false), Is.EqualTo(RouteIssue.None));
            Assert.That(e.PlaceGroundOnRoad(0, 750, 250, false), Is.EqualTo(RouteIssue.None));
            var b = new Battle(new Stage(e.Current));
            Assert.That(b.Deploy(0, Roster.Snare));
            b.Start();
            Steps(b, 70);
            Assert.That(b.Deploy(1, Roster.Watch) && b.Deploy(2, Roster.Guard) && b.Deploy(3, Roster.Guard));
            var gate = b.DeploymentAt(0);
            var rival = gate.Occupant;
            var quote = b.QuoteDeploy(0, Roster.Guard).Trade.Value;
            Assert.That((quote.Issue, quote.Refund, quote.Shortfall), Is.EqualTo((TradeIssue.InsufficientFunds, 30, 50)));
            Assert.That(b.Deploy(0, Roster.Guard), Is.False);
            Assert.That(b.DeploymentAt(0), Is.SameAs(gate));
            Assert.That(b.Balance, Is.EqualTo(20));
            Assert.That(b.DeploymentOrder, Is.EqualTo(new[] { 0, 1, 2, 3 }));
            Assert.That(gate.Occupant, Is.SameAs(rival));
            Assert.That(rival.Target, Is.SameAs(gate));
            Assert.That((rival.ImpactTick, rival.ReadyTick, rival.HeldAt), Is.EqualTo((70, 94, 0)));
            b.Step();
            Assert.That(gate.Life, Is.EqualTo(11));
            var watch = b.DeploymentAt(1);
            Assert.That(watch.Target, Is.SameAs(rival));
            Assert.That(b.QuoteDeploy(1, Roster.Watch).Issue, Is.EqualTo(TradeIssue.SameDefender));
            Assert.That(b.Deploy(1, Roster.Watch) || b.Deploy(1, Roster.Beacon), Is.False);
            Assert.That(b.DeploymentAt(1), Is.SameAs(watch));
            Assert.That((watch.ImpactTick, watch.ReadyTick), Is.EqualTo((74, 100)));
            Steps(b, 4);
            Assert.That((rival.Life, b.Balance), Is.EqualTo((3, 20)));
        }

        [Test]
        public void V1UsesCellsAndTheSurvivingTowersOwnClockAcrossReordering()
        {
            var b = new Battle(new Stage(Load("tideway")));
            Assert.That(b.QuoteToggleTower(9).Placement, Is.EqualTo(PlacementIssue.OnPath));
            Assert.That(b.Deploy(21, Roster.Beacon), Is.False);
            Assert.That(b.ToggleTower(24) && b.ToggleTower(21));
            Assert.That(b.QuoteToggleTower(0).Placement, Is.EqualTo(PlacementIssue.TowerLimit));
            b.Start();
            Steps(b, 35);
            var tower = b.DeploymentAt(21);
            Assert.That((tower.ReadyTick, tower.Attack), Is.EqualTo((49, AttackPhase.Cooldown)));
            Assert.That(b.ToggleTower(24));
            b.SetPaused(true);
            Assert.That(b.ToggleTower(24));
            Assert.That(b.ToggleTower(9) || b.ToggleTower(0) || b.ToggleTower(-1), Is.False);
            Assert.That(b.Towers, Is.EqualTo(new[] { 21, 24 }));
            Assert.That((b.Balance, tower.ReadyTick), Is.EqualTo((110, 49)));
            b.SetPaused(false);
            Steps(b, 17);
            Assert.That(b.DeploymentAt(21), Is.SameAs(tower));
            Assert.That(b.Runners[0].Life, Is.EqualTo(2));
            Steps(b, 500);
            Assert.That(b.State, Is.EqualTo(Phase.Victory));
            Assert.That(b.QuoteToggleTower(21).Issue, Is.EqualTo(TradeIssue.BattleEnded));
            Assert.That(b.ToggleTower(21), Is.False);
        }

        [TestCase(1, Phase.Defeat)]
        [TestCase(2, Phase.Victory)]
        public void TerminalStepPaysOnceThenFreezesEvenWithAnEmptyLegalCell(int health, Phase expected)
        {
            var b = new Battle(new Stage(new StageDraft("test:short", "Short", 3, 2, new[] { 0, 1 }, 1, 1, 30, health)));
            b.Start();
            Steps(b, 100);
            Assert.That((b.State, b.Tick, b.Balance), Is.EqualTo((expected, 30, 410)));
            Assert.That(b.QuoteToggleTower(4).Issue, Is.EqualTo(TradeIssue.BattleEnded));
            Assert.That(b.ToggleTower(4), Is.False);
            b.Reset();
            Assert.That((b.State, b.Tick, b.Health, b.Balance), Is.EqualTo((Phase.Planning, 0, health, 400)));
            Assert.That(b.ToggleTower(4));
        }

        [Test]
        public void WaveDelayPaysAndResetClearsLiveLocksReceiptsAndSpawnState()
        {
            var e = new DraftEditor(Load());
            Assert.That(e.AddWave(0), Is.EqualTo(PlanIssue.None));
            Assert.That(e.SetWaveDelay(1, 100), Is.EqualTo(PlanIssue.None));
            var b = new Battle(new Stage(e.Current));
            Assert.That(b.Deploy(0, Roster.Guard));
            b.Start();
            Steps(b, 200);
            Assert.That((b.WaveIndex, b.WaveStartTick, b.Balance), Is.EqualTo((1, 300, 360)));
            Steps(b, 99);
            Assert.That((b.Spawned, b.Balance), Is.EqualTo((2, 390)));
            Steps(b, 66);
            var old = b.DeploymentAt(0);
            var held = old.Occupant;
            Assert.That(held.Target, Is.SameAs(old));
            b.SetPaused(true);
            b.Reset();
            Assert.That(held.Target, Is.Null);
            Assert.That(old.Occupant, Is.Null);
            Assert.That(b.IsPaused, Is.False);
            Assert.That(b.Runners, Is.Empty);
            Assert.That(b.DeploymentOrder, Is.Empty);
            Assert.That((b.WaveIndex, b.WaveStartTick, b.Tick, b.Blocks, b.Spawned, b.Defeated), Is.EqualTo((0, 0, 0, 0, 0, 0)));
            Assert.That((b.Balance, b.Health, b.State), Is.EqualTo((400, 2, Phase.Planning)));
            Assert.That(b.Deploy(0, Roster.Guard));
            Assert.That(b.DeploymentAt(0).InstanceId, Is.GreaterThan(old.InstanceId));
            b.Start();
            b.Step();
            Assert.That(b.Runners.Single().Id, Is.EqualTo(1));
        }

        [Test]
        public void HitCallbackCannotAlterTheAttackPassOrReenterTheClock()
        {
            var b = new Battle(new Stage(Load()));
            Assert.That(b.Deploy(1, Roster.Beacon));
            int shots = 0;
            b.Shot += (slot, unit) =>
            {
                shots++;
                Assert.That(b.QuoteWithdraw(slot).Placement, Is.EqualTo(PlacementIssue.Busy));
                Assert.That(b.Withdraw(slot) || b.Deploy(0, Roster.Guard), Is.False);
                b.Reset();
                b.SetPaused(true);
                b.Step();
            };
            b.Start();
            Steps(b, 39);
            Assert.That((shots, b.Tick, b.IsPaused, b.Balance), Is.EqualTo((1, 39, false, 290)));
            Assert.That(b.Withdraw(1));
        }
    }
}
