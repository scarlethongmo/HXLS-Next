using System.IO;
using Hxls.Content;
using Hxls.Simulation;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed class Step43C1TutorialTests
    {
        private const int Post = 1, Gate = 0;

        private static Battle Quay()
        {
            var json = File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, "quay-drill.json"));
            return Battle.CreateTutorial(Stage.Parse(json), "post", "gate");
        }

        private static void Start(Battle battle)
        {
            var actions = battle.Actions;
            Assert.That(actions.AdvanceTutorial(TutorialStep.Briefing).Accepted);
            Assert.That(actions.ViewIntel(battle.WaveIndex, "ferry").Accepted);
            Assert.That(actions.ConfirmStart().Accepted);
            Assert.That(battle.Tutorial.Step, Is.EqualTo(TutorialStep.PlaceBeacon));
        }

        private static void RunToStop(Battle battle, TutorialStep expected)
        {
            Assert.That(battle.IsPaused, Is.False);
            for (int i = 0; i < 1000 && battle.State == Phase.Running && !battle.IsPaused; i++)
                battle.Step();
            Assert.That(battle.Tutorial.Step, Is.EqualTo(expected));
            Assert.That(battle.Tutorial.Failure, Is.EqualTo(TutorialFailure.None));
            Assert.That(battle.Tutorial.PausesClock, Is.EqualTo(battle.State == Phase.Running));
        }

        [Test]
        public void QuayStopsOnIncomeAndContactThenRequiresFreshInspectionAndOneRelease()
        {
            var b = Quay();
            var a = b.Actions;
            var t = b.Tutorial;
            Assert.That((t.Step, t.PlatformSiteId, t.GroundSiteId), Is.EqualTo((TutorialStep.Briefing, "post", "gate")));
            Assert.That(a.RequiresOpeningIntel);
            Assert.That(t.Guard, Is.Null);
            Start(b);
            Assert.That((b.State, b.Tick, b.Balance, b.IsPaused), Is.EqualTo((Phase.Running, 0, 210, true)));
            Assert.That(b.DeploymentOrder, Is.Empty);

            var beacon = a.Deploy(Post, Roster.Beacon);
            Assert.That(beacon.Accepted);
            Assert.That(t.BeaconInstanceId, Is.EqualTo(beacon.InstanceId));
            Assert.That((t.Step, b.Balance), Is.EqualTo((TutorialStep.WaitForFunds, 90)));
            long firstIncome = b.NextIncomeTick;
            while (b.Tick + 1 < firstIncome && !b.IsPaused && b.State == Phase.Running) b.Step();
            Assert.That((b.Tick, b.Balance, t.Step), Is.EqualTo((29, 90, TutorialStep.WaitForFunds)));
            RunToStop(b, TutorialStep.PlaceGuard);
            Assert.That((b.Tick, b.Balance), Is.EqualTo((30, 100)));
            var guard = a.Deploy(Gate, Roster.Guard);
            Assert.That(guard.Accepted);
            Assert.That(t.GuardInstanceId, Is.EqualTo(guard.InstanceId));
            Assert.That((t.Step, b.Balance), Is.EqualTo((TutorialStep.WaitForBlock, 0)));
            Assert.That(a.SelectSite(Gate).InstanceId, Is.EqualTo(guard.InstanceId));
            RunToStop(b, TutorialStep.ExplainBlock);
            var held = t.Guard;
            Assert.That((b.Tick, b.Balance, b.Blocks, b.DeploymentAt(Gate).Occupant.InstanceId),
                Is.EqualTo((154, 40, 1, 3L)));
            Assert.That((held.Life, held.Occupied, held.Capacity), Is.EqualTo((10, 1, 1)));
            Assert.That(a.AdvanceTutorial(TutorialStep.ExplainBlock).Accepted);
            Assert.That(t.Step, Is.EqualTo(TutorialStep.Observe));
            RunToStop(b, TutorialStep.InspectGuard);
            Assert.That((b.State, b.Tick, b.Health, b.Defeated, b.Balance, b.Blocks),
                Is.EqualTo((Phase.Victory, 322, 3, 4, 90, 4)));
            Assert.That(t.ResultReleased, Is.False);
            Assert.That(a.SelectSite(Gate).Issue, Is.EqualTo(PlayerActionIssue.WrongPhase));
            Assert.That(a.Withdraw(Gate).Quote.Value.Issue, Is.EqualTo(TradeIssue.BattleEnded));
            Assert.That(a.InspectGuard(-1, held.InstanceId).Issue, Is.EqualTo(PlayerActionIssue.InvalidSite));
            Assert.That(a.InspectGuard(Post, held.InstanceId).Issue, Is.EqualTo(PlayerActionIssue.WrongTarget));
            Assert.That(a.InspectGuard(Gate, beacon.InstanceId.Value).Issue, Is.EqualTo(PlayerActionIssue.WrongTarget));
            Assert.That(a.AdvanceTutorial(TutorialStep.Summary).Issue, Is.EqualTo(PlayerActionIssue.TutorialLocked));

            var view = a.InspectGuard(Gate, held.InstanceId);
            Assert.That(view.Accepted);
            Assert.That(view.Source, Is.SameAs(a));
            Assert.That((view.Kind, view.WaveIndex, view.SiteId, view.DefenderId),
                Is.EqualTo((PlayerActionKind.InspectGuard, 0, "gate", Roster.Guard.Id)));
            Assert.That(view.InstanceId, Is.EqualTo(guard.InstanceId));
            Assert.That(view.Change, Is.Null);
            Assert.That(view.Quote, Is.Null);
            Assert.That((t.Step, t.ResultReleased), Is.EqualTo((TutorialStep.Summary, false)));
            var end = t.Guard;
            Assert.That((end.SiteId, end.DefenderId, end.InstanceId), Is.EqualTo(("gate", Roster.Guard.Id, held.InstanceId)));
            Assert.That((end.Life, end.Occupied, end.Capacity, end.RunningRefund), Is.EqualTo((6, 0, 1, 50)));
            Assert.That((held.Life, held.Occupied), Is.EqualTo((10, 1)));
            Assert.That(a.InspectGuard(Gate, held.InstanceId).Issue, Is.EqualTo(PlayerActionIssue.TutorialLocked));
            Assert.That(a.AdvanceTutorial(TutorialStep.Summary).Accepted);
            Assert.That((t.Step, t.ResultReleased), Is.EqualTo((TutorialStep.Completed, true)));
            Assert.That(a.AdvanceTutorial(TutorialStep.Summary).Issue, Is.EqualTo(PlayerActionIssue.TutorialLocked));
            Assert.That((b.State, b.Tick, b.Balance, b.DeploymentAt(Gate).InstanceId),
                Is.EqualTo((Phase.Victory, 322, 90, held.InstanceId)));
            b.Reset();
            Assert.That(b.Tutorial.ResultReleased, Is.False);
            Assert.That(b.Tutorial.GuardInstanceId, Is.Null);
        }

        [Test]
        public void LegacyAndActionCommandsShareIntelAndTradeGates()
        {
            var b = Quay();
            var a = b.Actions;
            int notices = 0;
            b.DeploymentChanged += (_, _, _) =>
            {
                notices++;
                Assert.That(a.AdvanceTutorial(TutorialStep.Briefing).Issue, Is.EqualTo(PlayerActionIssue.Busy));
                Assert.That(a.InspectGuard(Gate, 1).Issue, Is.EqualTo(PlayerActionIssue.Busy));
            };
            Assert.That(a.QueryIntel().Count, Is.EqualTo(4));
            Assert.That(a.SelectSite(Gate).Accepted && a.CancelSelection(Gate).Accepted);
            Assert.That(a.ViewIntel(0).Issue, Is.EqualTo(PlayerActionIssue.TutorialLocked));
            Assert.That(a.OpeningIntelViewed, Is.False);
            Assert.That(b.Deploy(Post, Roster.Beacon), Is.False);
            b.Start();
            Assert.That(b.State, Is.EqualTo(Phase.Planning));
            var confirm = a.AdvanceTutorial(TutorialStep.Briefing);
            Assert.That(confirm.Accepted);
            Assert.That(confirm.Source, Is.SameAs(a));
            Assert.That((confirm.Kind, confirm.WaveIndex), Is.EqualTo((PlayerActionKind.AdvanceTutorial, 0)));
            Assert.That(a.AdvanceTutorial(TutorialStep.Briefing).Issue, Is.EqualTo(PlayerActionIssue.TutorialLocked));
            Assert.That(a.ViewIntel(1).Issue, Is.EqualTo(PlayerActionIssue.StaleWave));
            Assert.That(a.ViewIntel(0, "missing").Issue, Is.EqualTo(PlayerActionIssue.UnknownEntrance));
            Assert.That(a.ConfirmStart().Issue, Is.EqualTo(PlayerActionIssue.IntelRequired));
            Assert.That(b.Tutorial.Step, Is.EqualTo(TutorialStep.Intel));
            Assert.That(a.ViewIntel(0).Accepted && a.ViewIntel(0).Accepted);
            Assert.That((b.Tutorial.Step, b.State), Is.EqualTo((TutorialStep.Start, Phase.Planning)));
            b.Start();
            Assert.That(a.ConfirmStart().Issue, Is.EqualTo(PlayerActionIssue.WrongPhase));
            Assert.That(b.QuoteDeploy(Post, Roster.Watch).Placement, Is.EqualTo(PlacementIssue.NotInRoster));
            Assert.That(b.QuoteDeploy(Gate, Roster.Beacon).Placement, Is.EqualTo(PlacementIssue.WrongTerrain));
            Assert.That(b.QuoteDeploy(Gate, Roster.Guard).Placement, Is.EqualTo(PlacementIssue.TutorialLocked));
            var denied = a.Deploy(Gate, Roster.Guard);
            Assert.That(denied.Issue, Is.EqualTo(PlayerActionIssue.TradeRejected));
            Assert.That(denied.Quote.Value.Placement, Is.EqualTo(PlacementIssue.TutorialLocked));
            Assert.That(denied.Quote.Value.Trade, Is.Null);
            Assert.That(denied.Quote.Value.Allowed, Is.False);
            Assert.That(b.Deploy(Gate, Roster.Guard), Is.False);
            Assert.That(b.Deploy(Post, Roster.Beacon));
            Assert.That(b.Tutorial.BeaconInstanceId, Is.EqualTo(1L));
            Assert.That(a.Deploy(Post, Roster.Beacon).Quote.Value.Issue, Is.EqualTo(TradeIssue.SameDefender));
            Assert.That(a.Deploy(Gate, Roster.Guard).Quote.Value.Trade.Value.Shortfall, Is.EqualTo(10));
            Assert.That(b.Withdraw(Post), Is.False);
            Assert.That(a.Withdraw(Post).Quote.Value.Placement, Is.EqualTo(PlacementIssue.TutorialLocked));
            Assert.That((notices, b.Balance), Is.EqualTo((1, 90)));
            RunToStop(b, TutorialStep.PlaceGuard);
            Assert.That(b.Deploy(Gate, Roster.Guard));
            Assert.That(b.Tutorial.GuardInstanceId, Is.EqualTo(2L));
            Assert.That((b.Tutorial.Step, notices, b.Balance), Is.EqualTo((TutorialStep.WaitForBlock, 2, 0)));
        }

        [Test]
        public void ClearingEitherPauseLeavesTheOtherInForce()
        {
            var b = Quay();
            Start(b);
            b.SetPaused(true);
            Assert.That(b.PlayerPaused && b.Tutorial.PausesClock);
            b.SetPaused(false);
            b.Step();
            Assert.That((b.PlayerPaused, b.IsPaused, b.Tick), Is.EqualTo((false, true, 0)));
            Assert.That(b.Deploy(Post, Roster.Beacon));
            RunToStop(b, TutorialStep.PlaceGuard);
            b.SetPaused(true);
            Assert.That(b.Deploy(Gate, Roster.Guard));
            b.Step();
            Assert.That((b.PlayerPaused, b.Tutorial.PausesClock, b.IsPaused, b.Tick), Is.EqualTo((true, false, true, 30)));
            b.SetPaused(false);
            RunToStop(b, TutorialStep.ExplainBlock);
            var guard = b.DeploymentAt(Gate);
            var frozen = (b.Tick, b.Balance, b.NextIncomeTick, guard.Life, guard.ReadyTick, guard.Occupant);
            b.SetPaused(true);
            for (int i = 0; i < 100; i++) b.Step();
            Assert.That(b.Actions.AdvanceTutorial(TutorialStep.ExplainBlock).Accepted);
            b.Step();
            Assert.That((b.Tick, b.Balance, b.NextIncomeTick, guard.Life, guard.ReadyTick, guard.Occupant), Is.EqualTo(frozen));
            b.SetPaused(false);
            b.Step();
            Assert.That(b.Tick, Is.EqualTo(frozen.Tick + 1));
        }

        [Test]
        public void ResetDuringPauseInvalidatesOldCommandsAndKeepsInstanceSequence()
        {
            var b = Quay();
            var old = b.Actions;
            Start(b);
            Assert.That(b.Deploy(Post, Roster.Beacon));
            RunToStop(b, TutorialStep.PlaceGuard);
            b.SetPaused(true);
            b.Reset();
            Assert.That(b.Actions, Is.Not.SameAs(old));
            Assert.That(b.Actions.RequiresOpeningIntel && !b.Actions.OpeningIntelViewed);
            Assert.That((b.Tutorial.Step, b.Tutorial.PlatformSiteId, b.Tutorial.GroundSiteId),
                Is.EqualTo((TutorialStep.Briefing, "post", "gate")));
            Assert.That(b.Tutorial.BeaconInstanceId, Is.Null);
            Assert.That((b.State, b.Tick, b.Balance, b.IsPaused, b.PlayerPaused),
                Is.EqualTo((Phase.Planning, 0, 210, false, false)));
            Assert.That(old.AdvanceTutorial(TutorialStep.Briefing).Issue, Is.EqualTo(PlayerActionIssue.StaleRun));
            Assert.That(old.InspectGuard(Gate, 1).Issue, Is.EqualTo(PlayerActionIssue.StaleRun));
            Start(b);
            Assert.That(old.Deploy(Post, Roster.Beacon).Issue, Is.EqualTo(PlayerActionIssue.StaleRun));
            Assert.That(b.Actions.Deploy(Post, Roster.Beacon).InstanceId, Is.EqualTo(2L));
        }
    }
}
