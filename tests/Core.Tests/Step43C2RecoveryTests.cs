using System;
using System.Collections.Generic;
using System.IO;
using Hxls.Content;
using Hxls.Simulation;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed partial class Step43C2Tests
    {
        private const int Gate = 0, Post = 1;

        private static StageDraft Draft(string name = "quay-drill") => StageDraft.Parse(
            File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, name + ".json")));

        private static DraftEditor Quay(int travel = 16, int health = 3, int count = 4,
            int interval = 48, int delay = 60, int balance = 210)
        {
            var e = new DraftEditor(Draft());
            e.SketchSettings(e.Current.Title, travel, health);
            Assert.That(e.SetGroup(0, 0, 0, count, interval, delay), Is.EqualTo(PlanIssue.None));
            Assert.That(e.SetRules(balance, e.Current.Rules.DefenderIds), Is.EqualTo(StageRuleIssue.None));
            return e;
        }

        private static Battle Tutorial(Stage map) => Battle.CreateTutorial(map, "post", "gate");

        private static void Start(Battle b)
        {
            Assert.That(b.Actions.AdvanceTutorial(TutorialStep.Briefing).Accepted);
            Assert.That(b.Actions.ViewIntel(b.WaveIndex).Accepted);
            Assert.That(b.Actions.ConfirmStart().Accepted);
            Assert.That((b.State, b.Tick), Is.EqualTo((Phase.Running, 0)));
        }

        private static void RunToStop(Battle b, TutorialStep expected)
        {
            Assert.That(b.State == Phase.Running && !b.IsPaused);
            for (int i = 0; i < 2000 && !b.IsPaused && b.State == Phase.Running; i++) b.Step();
            Assert.That(b.Tutorial.Step, Is.EqualTo(expected));
            Assert.That(b.IsPaused, Is.EqualTo(b.State == Phase.Running));
        }

        private static void DeployPair(Battle b)
        {
            Start(b);
            Assert.That(b.Actions.Deploy(Post, Roster.Beacon).Accepted);
            if (b.Tutorial.Step == TutorialStep.WaitForFunds) RunToStop(b, TutorialStep.PlaceGuard);
            Assert.That(b.Tutorial.Step, Is.EqualTo(TutorialStep.PlaceGuard));
            Assert.That(b.Actions.Deploy(Gate, Roster.Guard).Accepted);
            Assert.That(b.Tutorial.Step, Is.EqualTo(TutorialStep.WaitForBlock));
        }

        private static void CheckRecoveryAndRetry(Battle b, Phase phase, TutorialFailure reason)
        {
            var a = b.Actions;
            var t = b.Tutorial;
            Assert.That((b.State, t.Step, t.Failure), Is.EqualTo((phase, TutorialStep.Recovery, reason)));
            Assert.That((t.PausesClock, b.IsPaused, b.PlayerPaused),
                Is.EqualTo((phase == Phase.Running, phase == Phase.Running, false)));
            var before = Frame(b);
            b.SetPaused(true);
            b.SetPaused(false);
            b.Start();
            Assert.That(a.AdvanceTutorial(TutorialStep.Recovery).Issue, Is.EqualTo(PlayerActionIssue.TutorialLocked));
            Assert.That(a.AdvanceTutorial(TutorialStep.Summary).Issue, Is.EqualTo(PlayerActionIssue.TutorialLocked));
            Assert.That(a.InspectGuard(Gate, t.GuardInstanceId ?? 0).Issue, Is.EqualTo(PlayerActionIssue.TutorialLocked));
            Assert.That(b.Withdraw(Post) || b.Deploy(Gate, Roster.Guard), Is.False);
            for (int i = 0; i < 500; i++) b.Step();
            Assert.That(Frame(b), Is.EqualTo(before));
            Assert.That((t.Step, t.Failure, t.ResultReleased), Is.EqualTo((TutorialStep.Recovery, reason, false)));

            b.Reset();
            Assert.That(b.Actions, Is.Not.SameAs(a));
            Assert.That(a.ConfirmStart().Issue, Is.EqualTo(PlayerActionIssue.StaleRun));
            Assert.That((b.State, b.Tick, b.Health, b.Balance),
                Is.EqualTo((Phase.Planning, 0, b.Map.Health, b.Map.Rules.InitialBalance)));
            Assert.That((b.Tutorial.Step, b.Tutorial.Failure), Is.EqualTo((TutorialStep.Briefing, TutorialFailure.None)));
            Assert.That(b.Tutorial.BeaconInstanceId, Is.Null);
            Assert.That(b.Tutorial.GuardInstanceId, Is.Null);
            Assert.That(b.Tutorial.Guard, Is.Null);
            Assert.That(b.DeploymentOrder, Is.Empty);
            Assert.That(b.Runners, Is.Empty);
            Assert.That(b.IsPaused || b.Actions.OpeningIntelViewed || b.Tutorial.ResultReleased, Is.False);
            Assert.That(b.Actions.AdvanceTutorial(TutorialStep.Briefing).Accepted);
        }

        [Test]
        public void F2VictoryWithoutContactCannotReleaseTheResult()
        {
            var b = Tutorial(new Stage(Quay(travel: 120, count: 1).Current));
            DeployPair(b);
            RunToStop(b, TutorialStep.Recovery);
            Assert.That((b.Tick, b.Health, b.Blocks, b.Tutorial.Guard.Occupied), Is.EqualTo((477, 3, 0, 0)));
            Assert.That(b.QuoteWithdraw(Gate).Issue, Is.EqualTo(TradeIssue.BattleEnded));
            CheckRecoveryAndRetry(b, Phase.Victory, TutorialFailure.EarlyVictory);
        }

        [Test]
        public void F3DefeatAfterExplanationKeepsTheActualResult()
        {
            var b = Tutorial(new Stage(Quay(health: 1, count: 12, interval: 2).Current));
            DeployPair(b);
            RunToStop(b, TutorialStep.ExplainBlock);
            Assert.That(b.Tick, Is.EqualTo(154));
            Assert.That(b.Actions.AdvanceTutorial(TutorialStep.ExplainBlock).Accepted);
            RunToStop(b, TutorialStep.Recovery);
            Assert.That((b.Tick, b.Health, b.Blocks, b.Tutorial.Guard.InstanceId), Is.EqualTo((220, 0, 2, 2L)));
            CheckRecoveryAndRetry(b, Phase.Defeat, TutorialFailure.Defeat);
        }

        [Test]
        public void F4DestroyNoticePrecedesRecoveryAndRunningClockStopsImmediately()
        {
            var e = Quay(count: 8, interval: 140);
            Assert.That(e.SetGroupEnemy(0, 0, EnemyCatalog.Brute.Id), Is.EqualTo(PlanIssue.None));
            var b = Tutorial(new Stage(e.Current));
            var changes = new List<DeploymentChange>();
            int deathTick = -1;
            b.DeploymentChanged += (change, previous, current) =>
            {
                changes.Add(change);
                if (change != DeploymentChange.Destroyed) return;
                deathTick = b.Tick;
                Assert.That(previous.InstanceId, Is.EqualTo(b.Tutorial.GuardInstanceId));
                Assert.That(current, Is.Null);
                Assert.That(b.Tutorial.Step, Is.EqualTo(TutorialStep.Observe));
                AssertBusy(b);
            };
            DeployPair(b);
            RunToStop(b, TutorialStep.ExplainBlock);
            Assert.That(b.Tick, Is.EqualTo(216));
            Assert.That(b.Actions.AdvanceTutorial(TutorialStep.ExplainBlock).Accepted);
            RunToStop(b, TutorialStep.Recovery);
            Assert.That(changes, Is.EqualTo(new[] { DeploymentChange.Placed, DeploymentChange.Placed, DeploymentChange.Destroyed }));
            Assert.That((b.Tick, b.Health, b.Blocks), Is.EqualTo((649, 3, 4)));
            Assert.That(b.Tick, Is.EqualTo(deathTick + 1));
            Assert.That(b.Tutorial.GuardInstanceId, Is.EqualTo(2L));
            Assert.That(b.Tutorial.Guard, Is.Null);
            Assert.That(b.DeploymentAt(Gate), Is.Null);
            Assert.That(b.QuoteDeploy(Gate, Roster.Guard).Placement, Is.EqualTo(PlacementIssue.TutorialLocked));
            CheckRecoveryAndRetry(b, Phase.Running, TutorialFailure.TargetLost);
        }

        [Test]
        public void F5UnaffordableFirstPurchaseFreezesAtStartWithOriginalShortfall()
        {
            var b = Tutorial(new Stage(Quay(balance: 110).Current));
            Start(b);
            Assert.That(b.Balance, Is.EqualTo(110));
            var rejected = b.Actions.Deploy(Post, Roster.Beacon);
            Assert.That(rejected.Issue, Is.EqualTo(PlayerActionIssue.TradeRejected));
            Assert.That(rejected.Quote.Value.Trade.Value.Shortfall, Is.EqualTo(10));
            Assert.That(b.Tutorial.BeaconInstanceId, Is.Null);
            CheckRecoveryAndRetry(b, Phase.Running, TutorialFailure.CannotDeploy);
        }

        [Test]
        public void F5ExactFundsSkipIncomeAndBothPurchasesCommitBeforeFirstStep()
        {
            var b = Tutorial(new Stage(Quay(balance: 220).Current));
            Start(b);
            Assert.That(b.Deploy(Post, Roster.Beacon));
            Assert.That((b.Tutorial.Step, b.IsPaused, b.Balance), Is.EqualTo((TutorialStep.PlaceGuard, true, 100)));
            b.Step();
            Assert.That(b.Deploy(Gate, Roster.Guard));
            Assert.That((b.Tick, b.Balance, b.NextIncomeTick, b.IsPaused), Is.EqualTo((0, 0, 30L, false)));
            RunToStop(b, TutorialStep.ExplainBlock);
            Assert.That(b.Tutorial.Guard.Occupied, Is.EqualTo(1));
        }

        [TestCase(1, 0, Phase.Defeat, TutorialFailure.Defeat)]
        [TestCase(3, 0, Phase.Victory, TutorialFailure.EarlyVictory)]
        [TestCase(1, 20, Phase.Defeat, TutorialFailure.Defeat)]
        [TestCase(3, 20, Phase.Victory, TutorialFailure.EarlyVictory)]
        public void LastLeakBeforeOrOnFirstIncomeEndsTheWait(int health, int delay, Phase phase, TutorialFailure failure)
        {
            // At maximum travel speed the single raider crosses in ten steps, without a guard.
            var b = Tutorial(new Stage(Quay(travel: 1, health: health, count: 1, delay: delay).Current));
            Start(b);
            Assert.That(b.Deploy(Post, Roster.Beacon));
            Assert.That(b.Tutorial.Step, Is.EqualTo(TutorialStep.WaitForFunds));
            long income = b.NextIncomeTick;
            RunToStop(b, TutorialStep.Recovery);
            Assert.That(b.Tick, Is.EqualTo(delay + b.Map.Network.Routes[0].TravelTime(b.Map.TravelTicks)));
            Assert.That(b.Tick == income, Is.EqualTo(delay != 0));
            Assert.That((b.Balance, b.Health), Is.EqualTo((delay == 0 ? 90 : 100, health - 1)));
            Assert.That(b.Tutorial.GuardInstanceId, Is.Null);
            Assert.That(b.QuoteDeploy(Gate, Roster.Guard).Issue, Is.EqualTo(TradeIssue.BattleEnded));
            CheckRecoveryAndRetry(b, phase, failure);
        }

        private static Battle AirRaid(int health, int target)
        {
            // Only the last flight sample before the exit can reach the chosen defender.
            // Each striker finishes its windup and exits on its impact step.
            var e = Quay(travel: 1, health: health, balance: 220);
            e.BeginMove(e.Current.Sites[target == Gate ? Post : Gate].Point);
            Assert.That(e.MoveTo(100, 50, false), Is.EqualTo(RouteIssue.None));
            e.EndStroke();
            e.BeginMove(e.Current.Sites[target].Point);
            Assert.That(e.MoveTo(935, 70, false), Is.EqualTo(RouteIssue.None));
            e.EndStroke();
            Assert.That(e.AddAirRoute("Flight", e.Current.Sketch.Entrances[0], Array.Empty<MapPosition>()),
                Is.EqualTo(PlanIssue.None));
            Assert.That(e.SetGroup(0, 0, 1, 5, 1, 7), Is.EqualTo(PlanIssue.None));
            Assert.That(e.SetGroupEnemy(0, 0, EnemyCatalog.Striker.Id), Is.EqualTo(PlanIssue.None));
            return Tutorial(new Stage(e.Current));
        }

        [Test]
        public void LosingOnlyTheBeaconDoesNotLoseTheInspectionTarget()
        {
            var b = AirRaid(6, Post);
            DeployPair(b);
            long id = b.Tutorial.Guard.InstanceId;
            RunToStop(b, TutorialStep.Recovery);
            Assert.That(b.DeploymentAt(Post), Is.Null);
            Assert.That(b.Tutorial.Guard.InstanceId, Is.EqualTo(id));
            CheckRecoveryAndRetry(b, Phase.Victory, TutorialFailure.EarlyVictory);
        }

        [TestCase(5, Phase.Defeat, TutorialFailure.Defeat)]
        [TestCase(6, Phase.Victory, TutorialFailure.TargetLost)]
        public void FinalAirStrikeKillsGuardOnTheSameStepAsLastLeakAndIncome(
            int health, Phase phase, TutorialFailure failure)
        {
            var b = AirRaid(health, Gate);
            DeployPair(b);
            long income = b.NextIncomeTick;
            int hits = 0, destroyed = 0, deathTick = -1;
            b.Hit += (_, target, damage) =>
            {
                Assert.That(target.InstanceId, Is.EqualTo(b.Tutorial.GuardInstanceId));
                Assert.That(damage, Is.EqualTo(2));
                hits++;
            };
            b.DeploymentChanged += (change, previous, _) =>
            {
                if (change == DeploymentChange.Reset) return;
                Assert.That(change, Is.EqualTo(DeploymentChange.Destroyed));
                Assert.That(previous.InstanceId, Is.EqualTo(b.Tutorial.GuardInstanceId));
                Assert.That((b.State, b.Health, b.Balance, b.Tutorial.Step),
                    Is.EqualTo((Phase.Running, health - 4, 0, TutorialStep.WaitForBlock)));
                deathTick = b.Tick;
                destroyed++;
            };
            RunToStop(b, TutorialStep.Recovery);
            Assert.That((hits, destroyed, b.Tick, b.Health, b.Balance), Is.EqualTo((5, 1, deathTick + 1, health - 5, 10)));
            Assert.That(b.Tick, Is.EqualTo(income));
            Assert.That(b.Tutorial.Guard, Is.Null);
            Assert.That(b.Runners, Is.Empty);
            CheckRecoveryAndRetry(b, phase, failure);
        }
    }
}
