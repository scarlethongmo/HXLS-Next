using System;
using System.Collections.Generic;
using Hxls.Content;
using Hxls.Simulation;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed partial class Step43C2Tests
    {
        [Test]
        public void F6FactoryRejectsGridMissingCaseMismatchedOrSwappedAnchorsAndIncompleteRosters()
        {
            var map = new Stage(Draft());
            Assert.Throws<ArgumentNullException>(() => Tutorial(null));
            Assert.Catch<ArgumentException>(() => Tutorial(new Stage(Draft("tideway"))));
            foreach (var id in new[] { null, "", "missing", "POST", "post ", "gate" })
                Assert.Catch<ArgumentException>(() => Battle.CreateTutorial(map, id, "gate"));
            foreach (var id in new[] { null, "", "missing", "Gate", "gate ", "post" })
                Assert.Catch<ArgumentException>(() => Battle.CreateTutorial(map, "post", id));
            Assert.Catch<ArgumentException>(() => Battle.CreateTutorial(map, "gate", "post"));
            foreach (var unit in new[] { Roster.Beacon, Roster.Guard })
            {
                var e = Quay();
                Assert.That(e.SetRules(400, new[] { unit.Id }), Is.EqualTo(StageRuleIssue.None));
                Assert.Catch<ArgumentException>(() => Tutorial(new Stage(e.Current)));
            }
        }

        // Exercise both public execution paths against the same fresh quote.
        private static void Deny(Battle b, int slot, Defender unit, PlacementIssue placement, TradeIssue? trade = null)
        {
            var before = Frame(b);
            var step = b.Tutorial.Step;
            var quote = unit == null ? b.QuoteWithdraw(slot) : b.QuoteDeploy(slot, unit);
            Assert.That(quote.Allowed, Is.False);
            Assert.That((quote.Placement, quote.Issue), Is.EqualTo((placement, trade)));
            Assert.That(quote.Trade.HasValue, Is.EqualTo(trade.HasValue));
            Assert.That(unit == null ? b.Withdraw(slot) : b.Deploy(slot, unit), Is.False);
            var result = unit == null ? b.Actions.Withdraw(slot) : b.Actions.Deploy(slot, unit);
            Assert.That(result.Issue, Is.EqualTo(PlayerActionIssue.TradeRejected));
            Assert.That(result.Quote.Value, Is.EqualTo(quote));
            Assert.That(result.Change, Is.Null);
            Assert.That(result.InstanceId, Is.Null);
            Assert.That(b.Tutorial.Step, Is.EqualTo(step));
            Assert.That(Frame(b), Is.EqualTo(before));
        }

        [Test]
        public void F6TwoSitesOfEachKindAllowOnlyAnchoredFirstPurchasesAcrossBothApis()
        {
            var e = new DraftEditor(Draft("bellport"));
            // Add a second ground site on the fork. Both chosen slots differ from F1.
            Assert.That(e.PlaceGround(2), Is.EqualTo(RouteIssue.None));
            var map = new Stage(e.Current);
            const int north = 1, south = 2, fork = 3;
            var b = Battle.CreateTutorial(map, "south", map.Network.Sites[fork].Id);
            var a = b.Actions;
            var changes = new List<(DeploymentChange, int, long, int)>();
            b.DeploymentChanged += (change, _, current) =>
                changes.Add((change, current.Slot, current.InstanceId, b.Balance));
            Assert.That(b.AllowedDefenders(SiteKind.Platform), Is.EqualTo(new[] { Roster.Beacon, Roster.Watch }));
            Assert.That(b.AllowedDefenders(SiteKind.Ground), Is.EqualTo(new[] { Roster.Snare, Roster.Guard }));
            Deny(b, south, Roster.Beacon, PlacementIssue.TutorialLocked);
            Deny(b, north, null, PlacementIssue.Empty);
            Start(b);
            Assert.That(a.SelectSite(north).Accepted && a.CancelSelection(north).Accepted);
            Assert.That(a.SelectSite(south).SiteId, Is.EqualTo("south"));
            Deny(b, north, Roster.Beacon, PlacementIssue.TutorialLocked);
            Deny(b, south, Roster.Watch, PlacementIssue.TutorialLocked);
            Deny(b, south, Defender.Tower(Roster.Beacon.Id, 100, 8), PlacementIssue.Unlisted);
            Deny(b, south, Roster.Guard, PlacementIssue.WrongTerrain);
            Deny(b, fork, Roster.Guard, PlacementIssue.TutorialLocked);
            Assert.That(changes, Is.Empty);

            Assert.That(b.Deploy(south, Roster.Beacon));
            Assert.That(b.Tutorial.BeaconInstanceId, Is.EqualTo(1L));
            Assert.That(a.ViewIntel(b.WaveIndex, "south").Accepted);
            Assert.That(b.Tutorial.Step, Is.EqualTo(TutorialStep.PlaceGuard));
            Deny(b, south, Roster.Beacon, PlacementIssue.None, TradeIssue.SameDefender);
            Deny(b, south, Roster.Watch, PlacementIssue.TutorialLocked);
            Deny(b, south, null, PlacementIssue.TutorialLocked);
            Deny(b, Gate, Roster.Guard, PlacementIssue.TutorialLocked);
            Deny(b, fork, Roster.Snare, PlacementIssue.TutorialLocked);
            var guard = a.Deploy(fork, Roster.Guard);
            Assert.That(guard.Accepted);
            Assert.That(guard.SiteId, Is.EqualTo(b.Tutorial.GroundSiteId));
            Assert.That(b.Tutorial.Guard.InstanceId, Is.EqualTo(2L));
            b.SetPaused(true);
            Deny(b, fork, Roster.Snare, PlacementIssue.TutorialLocked);
            Deny(b, fork, null, PlacementIssue.TutorialLocked);
            Deny(b, north, Roster.Beacon, PlacementIssue.TutorialLocked);
            Assert.That(changes, Is.EqualTo(new[]
            {
                (DeploymentChange.Placed, south, 1L, 280),
                (DeploymentChange.Placed, fork, 2L, 180)
            }));
        }

        [Test]
        public void IntelMustBeExplicitNonemptyAndSeparateFromStart()
        {
            var b = Battle.CreateTutorial(new Stage(Draft("twinwake")), "west", "gate");
            var a = b.Actions;
            Assert.That(a.QueryIntel("north").Count, Is.EqualTo(3));
            Assert.That(a.ViewIntel(0, "north").Issue, Is.EqualTo(PlayerActionIssue.TutorialLocked));
            Assert.That(a.AdvanceTutorial(TutorialStep.Briefing).Accepted);
            Assert.That(a.AdvanceTutorial(TutorialStep.Briefing).Issue, Is.EqualTo(PlayerActionIssue.TutorialLocked));
            Assert.That(a.AdvanceTutorial(TutorialStep.Intel).Issue, Is.EqualTo(PlayerActionIssue.TutorialLocked));
            Assert.That(a.ViewIntel(1, "north").Issue, Is.EqualTo(PlayerActionIssue.StaleWave));
            Assert.That(a.ViewIntel(0, "North").Issue, Is.EqualTo(PlayerActionIssue.UnknownEntrance));
            var empty = a.ViewIntel(0, "south");
            Assert.That(empty.Issue, Is.EqualTo(PlayerActionIssue.NoGroups));
            Assert.That(empty.Intel.Groups, Is.Empty);
            b.Start();
            Assert.That(a.ConfirmStart().Issue, Is.EqualTo(PlayerActionIssue.IntelRequired));
            Assert.That((a.OpeningIntelViewed, b.Tutorial.Step), Is.EqualTo((false, TutorialStep.Intel)));
            Assert.That(a.ViewIntel(0, "north").Accepted && a.ViewIntel(0).Accepted);
            Assert.That((b.State, b.Tutorial.Step), Is.EqualTo((Phase.Planning, TutorialStep.Start)));
            b.Start();
            b.Start();
            Assert.That(a.ConfirmStart().Issue, Is.EqualTo(PlayerActionIssue.WrongPhase));
            Assert.That((b.Tutorial.Step, b.Tick, b.PlayerPaused), Is.EqualTo((TutorialStep.PlaceBeacon, 0, false)));
        }

        private static void ToInspection(Battle b)
        {
            DeployPair(b);
            Assert.That(b.Actions.SelectSite(Gate).Accepted);
            Assert.That(b.Actions.InspectGuard(Gate, b.Tutorial.Guard.InstanceId).Issue,
                Is.EqualTo(PlayerActionIssue.TutorialLocked));
            RunToStop(b, TutorialStep.ExplainBlock);
            Assert.That(b.Actions.AdvanceTutorial(TutorialStep.ExplainBlock).Accepted);
            RunToStop(b, TutorialStep.InspectGuard);
        }

        [Test]
        public void SameNumbersAcrossBattlesAndOldNumbersAfterResetCannotReleaseAnotherRun()
        {
            var map = new Stage(Draft());
            var left = Tutorial(map);
            var right = Tutorial(map);
            ToInspection(left);
            Assert.That(right.Tutorial.Step, Is.EqualTo(TutorialStep.Briefing));
            ToInspection(right);
            var old = left.Actions;
            long id = left.Tutorial.Guard.InstanceId;
            Assert.That(right.Tutorial.Guard.InstanceId, Is.EqualTo(id));
            Assert.That(old, Is.Not.SameAs(right.Actions));
            var delayed = old.InspectGuard(Gate, id);
            Assert.That(delayed.Accepted);
            Assert.That(old.AdvanceTutorial(TutorialStep.Summary).Accepted);
            Assert.That(right.Tutorial.Step, Is.EqualTo(TutorialStep.InspectGuard));
            int resets = 0;
            left.DeploymentChanged += (change, _, _) =>
            {
                if (change != DeploymentChange.Reset) return;
                resets++;
                Assert.That(old.InspectGuard(Gate, id).Issue, Is.EqualTo(PlayerActionIssue.StaleRun));
                Assert.That(old.AdvanceTutorial(TutorialStep.Summary).Issue, Is.EqualTo(PlayerActionIssue.StaleRun));
                AssertBusy(left);
            };
            left.Reset();
            Assert.That(resets, Is.EqualTo(1));
            Assert.That(left.Tutorial.ResultReleased, Is.False);
            ToInspection(left);
            var a = left.Actions;
            var end = Frame(left);
            Assert.That(delayed.Source, Is.SameAs(old));
            Assert.That(delayed.Source, Is.Not.SameAs(a));
            long fresh = left.Tutorial.Guard.InstanceId;
            Assert.That(fresh, Is.GreaterThan(id));
            var stale = old.InspectGuard(Gate, fresh);
            Assert.That((stale.Issue, stale.WaveIndex), Is.EqualTo((PlayerActionIssue.StaleRun, -1)));
            Assert.That(a.InspectGuard(Gate, id).Issue, Is.EqualTo(PlayerActionIssue.WrongTarget));
            Assert.That(a.InspectGuard(Post, fresh).Issue, Is.EqualTo(PlayerActionIssue.WrongTarget));
            Assert.That(a.InspectGuard(map.Network.Sites.Count, fresh).Issue, Is.EqualTo(PlayerActionIssue.InvalidSite));
            Assert.That(a.SelectSite(Gate).Issue, Is.EqualTo(PlayerActionIssue.WrongPhase));
            Deny(left, Gate, null, PlacementIssue.None, TradeIssue.BattleEnded);
            Deny(left, Gate, Roster.Beacon, PlacementIssue.WrongTerrain);
            Assert.That(a.AdvanceTutorial(TutorialStep.Summary).Issue, Is.EqualTo(PlayerActionIssue.TutorialLocked));
            var inspect = a.InspectGuard(Gate, fresh);
            Assert.That(inspect.Accepted);
            Assert.That(inspect.Change, Is.Null);
            Assert.That(inspect.Quote, Is.Null);
            Assert.That(inspect.InstanceId, Is.EqualTo(fresh));
            Assert.That(a.InspectGuard(Gate, fresh).Issue, Is.EqualTo(PlayerActionIssue.TutorialLocked));
            Assert.That(left.Tutorial.ResultReleased, Is.False);
            Assert.That(a.AdvanceTutorial(TutorialStep.Summary).Accepted);
            Assert.That(a.AdvanceTutorial(TutorialStep.Summary).Issue, Is.EqualTo(PlayerActionIssue.TutorialLocked));
            Assert.That(left.Tutorial.ResultReleased);
            Assert.That(Frame(left), Is.EqualTo(end));
            Assert.That(right.Tutorial.ResultReleased, Is.False);
            Assert.That(right.Actions.InspectGuard(Gate, id).Accepted);
        }

        [Test]
        public void ResetDuringExplanationReleasesTheSeatAndAllPauseSources()
        {
            var b = Tutorial(new Stage(Draft()));
            DeployPair(b);
            RunToStop(b, TutorialStep.ExplainBlock);
            var a = b.Actions;
            var guard = b.DeploymentAt(Gate);
            var held = guard.Occupant;
            var snapshot = b.Tutorial.Guard;
            b.SetPaused(true);
            b.Reset();
            Assert.That(guard.Occupant, Is.Null);
            Assert.That(held.HeldAt, Is.EqualTo(-1));
            Assert.That(snapshot.Occupied, Is.EqualTo(1));
            Assert.That(b.Tutorial.Guard, Is.Null);
            Assert.That(b.IsPaused || b.PlayerPaused || b.Tutorial.PausesClock, Is.False);
            Assert.That(a.AdvanceTutorial(TutorialStep.ExplainBlock).Issue, Is.EqualTo(PlayerActionIssue.StaleRun));
            Assert.That(b.Actions.AdvanceTutorial(TutorialStep.ExplainBlock).Issue, Is.EqualTo(PlayerActionIssue.TutorialLocked));
            Assert.That((b.Tutorial.Step, b.Blocks, b.Spawned, b.Tick), Is.EqualTo((TutorialStep.Briefing, 0, 0, 0)));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void NonTutorialModesKeepFreePlanningAndPausedTradesAcrossReset(bool intelOnly)
        {
            var draft = Draft();
            var map = new Stage(draft);
            var b = intelOnly ? new Battle(map, true) : new Battle(map);
            var a = b.Actions;
            Assert.That(b.Tutorial, Is.Null);
            Assert.That(a.AdvanceTutorial(TutorialStep.Briefing).Issue, Is.EqualTo(PlayerActionIssue.TutorialLocked));
            Assert.That(a.InspectGuard(-1, 0).Issue, Is.EqualTo(PlayerActionIssue.TutorialLocked));
            Assert.That(b.Deploy(Gate, Roster.Guard));
            Assert.That(b.QuoteWithdraw(Gate).Trade.Value.Refund, Is.EqualTo(100));
            Assert.That(a.Withdraw(Gate).Accepted);
            Assert.That(b.Balance, Is.EqualTo(210));
            if (intelOnly)
            {
                Assert.That(a.ConfirmStart().Issue, Is.EqualTo(PlayerActionIssue.IntelRequired));
                Assert.That(a.ViewIntel(0).Accepted);
            }
            Assert.That(a.ConfirmStart().Accepted);
            b.SetPaused(true);
            Assert.That(a.Deploy(Gate, Roster.Guard).Accepted);
            Assert.That(b.QuoteWithdraw(Gate).Trade.Value.Refund, Is.EqualTo(50));
            var suspended = Frame(b);
            var lesson = Tutorial(map);
            DeployPair(lesson);
            Assert.That(lesson.Tutorial.Guard.RunningRefund, Is.EqualTo(b.QuoteWithdraw(Gate).Trade.Value.Refund));
            Assert.That(Frame(b), Is.EqualTo(suspended));
            Assert.That(b.Actions, Is.SameAs(a));
            Assert.That(draft.Rules.InitialBalance, Is.EqualTo(210));
            Assert.That(b.Withdraw(Gate));
            Assert.That((b.Balance, b.PlayerPaused, b.IsPaused), Is.EqualTo((160, true, true)));
            b.SetPaused(false);
            b.Step();
            Assert.That(b.Deploy(Post, Roster.Beacon));
            b.Reset();
            Assert.That(b.Tutorial, Is.Null);
            Assert.That(b.Actions.RequiresOpeningIntel, Is.EqualTo(intelOnly));
            Assert.That(b.Actions.OpeningIntelViewed || b.IsPaused, Is.False);
            Assert.That(b.Actions.ConfirmStart().Accepted, Is.EqualTo(!intelOnly));
        }

        [Test]
        public void OrdinaryCrossWaveQueriesAndLegacyGridKeepTheirOriginalPermissions()
        {
            var b = new Battle(new Stage(Draft("twinwake")), true);
            var a = b.Actions;
            Assert.That(a.ViewIntel(0, "south").Issue, Is.EqualTo(PlayerActionIssue.NoGroups));
            Assert.That(a.ViewIntel(0, "north").Accepted);
            Assert.That(b.Deploy(Gate, Roster.Snare) && b.Deploy(1, Roster.Beacon) && b.Deploy(2, Roster.Beacon));
            b.Start();
            for (int i = 0; i < 1000 && b.WaveIndex == 0 && b.State == Phase.Running; i++) b.Step();
            Assert.That(a.ViewIntel(0, "north").Issue, Is.EqualTo(PlayerActionIssue.StaleWave));
            var south = a.ViewIntel(1, "south");
            Assert.That(south.Accepted);
            Assert.That((south.WaveIndex, south.Intel.Count, south.Intel.WaveTotal), Is.EqualTo((1, 4, 8)));
            Assert.That(b.Tutorial, Is.Null);

            var grid = new Battle(new Stage(Draft("tideway")));
            Assert.That(grid.Tutorial, Is.Null);
            Assert.That(grid.Actions.ViewIntel(0).Issue, Is.EqualTo(PlayerActionIssue.WrongMap));
            Assert.That(grid.Actions.AdvanceTutorial(TutorialStep.Briefing).Issue, Is.EqualTo(PlayerActionIssue.TutorialLocked));
            Assert.That(grid.Actions.InspectGuard(0, 0).Issue, Is.EqualTo(PlayerActionIssue.TutorialLocked));
            Assert.That(grid.ToggleTower(21) && grid.ToggleTower(24));
            grid.Start();
            for (int i = 0; i < 1000 && grid.State == Phase.Running; i++) grid.Step();
            Assert.That((grid.State, grid.Tick, grid.Health), Is.EqualTo((Phase.Victory, 395, 3)));
        }
    }
}
