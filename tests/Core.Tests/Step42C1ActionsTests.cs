using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Hxls.Content;
using Hxls.Simulation;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed class Step42C1ActionsTests
    {
        private const int Gate = 0, Post = 1;

        private static Stage Load(string name = "quay-drill") =>
            Stage.Parse(File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, name + ".json")));

        [Test]
        public void MoonhookProjectsFourAuthoredGroupsWithoutRecordingAView()
        {
            var battle = new Battle(Load("moonhook"));
            var actions = battle.Actions;
            var all = actions.QueryIntel();
            Assert.That(all.EntranceId, Is.Null);
            Assert.That((all.WaveIndex, all.WaveCount, all.WaveTotal, all.Count), Is.EqualTo((0, 1, 9, 9)));
            Assert.That(all.Groups.Select(g => (g.GroupIndex, g.Route.Id, g.Route.IsAir, g.Group.EnemyId, g.Group.Count)),
                Is.EqualTo(new[]
                {
                    (0, "path1", false, "base:brute", 2),
                    (1, "path1", false, "base:raider", 2),
                    (2, "path2", true, "base:glider", 3),
                    (3, "path2", true, "base:striker", 2)
                }));
            Assert.That(all.Groups.All(g => g.EntranceId == "p1" && g.EntranceIndex == 0));
            Assert.Throws<NotSupportedException>(() => ((IList<IntelGroup>)all.Groups).Clear());
            Assert.That(actions.OpeningIntelViewed, Is.False);

            var view = actions.ViewIntel(all.WaveIndex, "p1");
            Assert.That(view.Accepted);
            Assert.That(view.Source, Is.SameAs(actions));
            Assert.That(view.Kind, Is.EqualTo(PlayerActionKind.ViewIntel));
            Assert.That((view.Intel.EntranceId, view.Intel.Count), Is.EqualTo(("p1", 9)));
            Assert.That(view.Intel.Groups, Is.EqualTo(all.Groups));
            Assert.That(actions.OpeningIntelViewed);
            Assert.That((battle.State, battle.Tick, battle.Spawned, battle.Balance), Is.EqualTo((Phase.Planning, 0, 0, 400)));
        }

        [Test]
        public void QuayStartsEmptyWithoutViewingAndRejectsRepeatConfirmation()
        {
            var battle = new Battle(Load());
            var actions = battle.Actions;
            Assert.That(actions.RequiresOpeningIntel, Is.False);
            var start = actions.ConfirmStart();
            Assert.That(start.Source, Is.SameAs(actions));
            Assert.That((start.Kind, start.Issue, start.WaveIndex),
                Is.EqualTo((PlayerActionKind.ConfirmStart, PlayerActionIssue.None, 0)));
            Assert.That(start.Accepted);
            Assert.That(actions.ConfirmStart().Issue, Is.EqualTo(PlayerActionIssue.WrongPhase));
            Assert.That(actions.OpeningIntelViewed, Is.False);
            Assert.That(battle.DeploymentOrder, Is.Empty);
            Assert.That((battle.State, battle.IsPaused, battle.Tick, battle.Balance), Is.EqualTo((Phase.Running, false, 0, 210)));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void QuayRequiresExplicitViewThenSeparateStartOnlyWhenEnabled(bool legacyStart)
        {
            var battle = new Battle(Load(), requireOpeningIntel: true);
            var actions = battle.Actions;
            Assert.That(actions.RequiresOpeningIntel);
            var intel = actions.QueryIntel("ferry");
            var group = intel.Groups.Single();
            Assert.That((group.Route.Id, group.Route.IsAir, group.Group.EnemyId, group.Group.Count, group.Group.At(0).Tick),
                Is.EqualTo(("landing", false, "base:raider", 4, 60)));
            Assert.That(actions.Deploy(Post, Roster.Beacon).Accepted);
            var beacon = battle.DeploymentAt(Post);
            Assert.That(actions.OpeningIntelViewed, Is.False);
            battle.Start();
            var blocked = actions.ConfirmStart();
            Assert.That(blocked.Accepted, Is.False);
            Assert.That(blocked.Issue, Is.EqualTo(PlayerActionIssue.IntelRequired));
            Assert.That(battle.State, Is.EqualTo(Phase.Planning));

            Assert.That(actions.ViewIntel(intel.WaveIndex, "ferry").Accepted);
            Assert.That(actions.ViewIntel(intel.WaveIndex).Accepted);
            Assert.That(actions.OpeningIntelViewed);
            Assert.That(battle.State, Is.EqualTo(Phase.Planning));
            if (legacyStart) battle.Start();
            else Assert.That(actions.ConfirmStart().Accepted);
            Assert.That((battle.State, battle.Tick, battle.Spawned, battle.Balance), Is.EqualTo((Phase.Running, 0, 0, 90)));
            Assert.That(battle.DeploymentAt(Post), Is.SameAs(beacon));
        }

        [Test]
        public void QuaySelectionAndCancellationPreserveThePurchasedInstance()
        {
            var battle = new Battle(Load());
            var actions = battle.Actions;
            int notices = 0;
            battle.DeploymentChanged += (_, _, _) => notices++;
            var empty = actions.SelectSite(Post);
            Assert.That(empty.Accepted);
            Assert.That((empty.Kind, empty.SiteId), Is.EqualTo((PlayerActionKind.SelectSite, "post")));
            Assert.That(empty.InstanceId, Is.Null);
            Assert.That((battle.Balance, notices), Is.EqualTo((210, 0)));

            var placed = actions.Deploy(Post, Roster.Beacon);
            var beacon = battle.DeploymentAt(Post);
            Assert.That(placed.Source, Is.SameAs(actions));
            Assert.That(placed.Accepted);
            Assert.That((placed.Kind, placed.SiteId, placed.DefenderId),
                Is.EqualTo((PlayerActionKind.Deploy, "post", "base:beacon")));
            Assert.That(placed.Change, Is.EqualTo(DeploymentChange.Placed));
            Assert.That(placed.InstanceId, Is.EqualTo(beacon.InstanceId));
            Assert.That(placed.Quote.Value.Trade.Value.BalanceDelta, Is.EqualTo(-120));
            var selected = actions.SelectSite(Post);
            Assert.That(selected.DefenderId, Is.EqualTo(placed.DefenderId));
            Assert.That(selected.InstanceId, Is.EqualTo(beacon.InstanceId));
            var cancel = actions.CancelSelection(Post);
            Assert.That(cancel.Accepted);
            Assert.That((cancel.Kind, cancel.SiteId), Is.EqualTo((PlayerActionKind.CancelSelection, "post")));
            Assert.That(cancel.Change, Is.Null);
            Assert.That(cancel.Quote, Is.Null);
            Assert.That(battle.DeploymentAt(Post), Is.SameAs(beacon));
            Assert.That((battle.Balance, notices), Is.EqualTo((90, 1)));
        }

        [Test]
        public void QuayRejectedActionsReturnBothKindsOfQuoteWithoutCommitting()
        {
            var battle = new Battle(Load());
            var actions = battle.Actions;
            Assert.That(actions.Deploy(Post, Roster.Beacon).Accepted);
            var beacon = battle.DeploymentAt(Post);
            int notices = 0;
            battle.DeploymentChanged += (_, _, _) => notices++;
            var banned = actions.Deploy(Post, Roster.Watch);
            Assert.That(banned.Quote.Value.Placement, Is.EqualTo(PlacementIssue.NotInRoster));
            Assert.That(banned.Quote.Value.Trade, Is.Null);
            var shortfall = actions.Deploy(Gate, Roster.Guard);
            Assert.That(shortfall.Quote.Value.Placement, Is.EqualTo(PlacementIssue.None));
            Assert.That(shortfall.Quote.Value.Issue, Is.EqualTo(TradeIssue.InsufficientFunds));
            Assert.That(shortfall.Quote.Value.Trade.Value.Shortfall, Is.EqualTo(10));
            foreach (var rejected in new[] { banned, shortfall })
            {
                Assert.That(rejected.Accepted, Is.False);
                Assert.That(rejected.Issue, Is.EqualTo(PlayerActionIssue.TradeRejected));
                Assert.That(rejected.InstanceId, Is.Null);
                Assert.That(rejected.Change, Is.Null);
            }
            Assert.That(battle.DeploymentAt(Post), Is.SameAs(beacon));
            Assert.That(battle.DeploymentAt(Gate), Is.Null);
            Assert.That((battle.Balance, notices), Is.EqualTo((90, 0)));
        }
    }
}
