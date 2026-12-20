using System.Collections.Generic;
using System.Linq;
using Hxls.Content;
using Hxls.Simulation;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed partial class Step43C2Tests
    {
        // Copy values, never live units. Only tutorial progress and pause sources differ
        // between a guided run and a normal run at the same completed boundary.
        private static object[] Frame(Battle b)
        {
            static object Actor(Combatant unit) => (unit.InstanceId, unit.Life, unit.Position,
                unit.Attack, unit.ReadyTick, unit.ImpactTick, unit.TargetInstanceId);

            var values = new List<object>
            {
                (b.Tick, b.State, b.Health, b.Balance, b.NextIncomeTick),
                (b.WaveIndex, b.WaveStartTick, b.Spawned, b.Defeated, b.Blocks)
            };
            foreach (int slot in b.DeploymentOrder)
            {
                var d = b.DeploymentAt(slot);
                values.Add((slot, d.Unit.Id, d.Occupant?.InstanceId));
                values.Add(Actor(d));
            }
            foreach (var r in b.Runners)
            {
                values.Add((r.Id, r.EnemyId, r.Route?.Id, r.Lateral, r.HeldAt));
                values.Add((r.RoadProgress, r.Progress, r.LastAdvance, r.PreviousPosition));
                values.Add(Actor(r));
            }
            return values.ToArray();
        }

        private static void AssertBusy(Battle b)
        {
            var a = b.Actions;
            var before = (b.Tick, b.Balance, b.State, b.Tutorial.Step, b.PlayerPaused);
            Assert.That(a.AdvanceTutorial(b.Tutorial.Step).Issue, Is.EqualTo(PlayerActionIssue.Busy));
            Assert.That(a.InspectGuard(Gate, 0).Issue, Is.EqualTo(PlayerActionIssue.Busy));
            Assert.That(a.ViewIntel(b.WaveIndex).Issue, Is.EqualTo(PlayerActionIssue.Busy));
            Assert.That(a.ConfirmStart().Issue, Is.EqualTo(PlayerActionIssue.Busy));
            Assert.That(a.Deploy(Gate, Roster.Guard).Issue, Is.EqualTo(PlayerActionIssue.Busy));
            Assert.That(a.Withdraw(Post).Issue, Is.EqualTo(PlayerActionIssue.Busy));
            Assert.That(b.QuoteDeploy(Post, Roster.Beacon).Placement, Is.EqualTo(PlacementIssue.Busy));
            Assert.That(b.Deploy(Gate, Roster.Guard) || b.Withdraw(Post), Is.False);
            b.SetPaused(!b.PlayerPaused);
            b.Start();
            b.Step();
            b.Reset();
            Assert.That(b.Actions, Is.SameAs(a));
            Assert.That((b.Tick, b.Balance, b.State, b.Tutorial.Step, b.PlayerPaused), Is.EqualTo(before));
        }

        private static List<object> TrackEvents(Battle b)
        {
            var events = new List<object>();
            b.DeploymentChanged += (change, previous, current) =>
            {
                events.Add((b.Tick, change, previous?.InstanceId, current?.InstanceId, b.Balance));
                if (b.Tutorial != null) AssertBusy(b);
            };
            b.Shot += (slot, victim) =>
            {
                events.Add((b.Tick, slot, victim.InstanceId, victim.Life));
                if (b.Tutorial != null) AssertBusy(b);
            };
            b.Hit += (source, target, damage) =>
            {
                events.Add((b.Tick, source.InstanceId, target.InstanceId, damage, target.Life));
                if (b.Tutorial != null) AssertBusy(b);
            };
            return events;
        }

        [Test]
        public void F1EveryCompletedStepAndEventMatchesFreePlayDespiteReentrantAttempts()
        {
            var map = new Stage(Draft());
            var normal = new Battle(map);
            var guided = Tutorial(map);
            var expected = TrackEvents(normal);
            var actual = TrackEvents(guided);
            int placements = 0, shots = 0, hits = 0;
            guided.DeploymentChanged += (change, _, current) =>
            {
                Assert.That(change, Is.EqualTo(DeploymentChange.Placed));
                Assert.That(current.InstanceId, Is.EqualTo(++placements));
            };
            guided.Shot += (_, _) => shots++;
            guided.Hit += (_, _, _) => hits++;

            void Compare()
            {
                Assert.That(Frame(guided), Is.EqualTo(Frame(normal)), $"Completed tick {normal.Tick}");
                Assert.That(actual, Is.EqualTo(expected), $"Event order at tick {normal.Tick}");
            }

            void Purchase(int slot, Defender unit)
            {
                var free = normal.Actions.Deploy(slot, unit);
                var lesson = guided.Actions.Deploy(slot, unit);
                Assert.That(free.Accepted && lesson.Accepted);
                Assert.That((lesson.Change, lesson.SiteId, lesson.InstanceId, lesson.Quote.Value.Trade.Value.BalanceDelta),
                    Is.EqualTo((free.Change, free.SiteId, free.InstanceId, free.Quote.Value.Trade.Value.BalanceDelta)));
                Compare();
            }

            Compare();
            Assert.That(normal.Actions.ViewIntel(0).Accepted && normal.Actions.ConfirmStart().Accepted);
            Start(guided);
            Compare();
            Purchase(Post, Roster.Beacon);
            int compared = 0;
            bool sawContact = false;
            while (normal.State == Phase.Running && compared < 1000)
            {
                if (guided.IsPaused)
                {
                    Assert.That(guided.PlayerPaused, Is.False);
                    guided.Step();
                    Compare();
                    if (guided.Tutorial.Step == TutorialStep.PlaceGuard)
                    {
                        Assert.That(normal.QuoteDeploy(Gate, Roster.Guard).Allowed);
                        Purchase(Gate, Roster.Guard);
                    }
                    else
                    {
                        Assert.That(guided.Tutorial.Step, Is.EqualTo(TutorialStep.ExplainBlock));
                        Assert.That(normal.DeploymentAt(Gate).Occupant, Is.Not.Null);
                        Assert.That(guided.Actions.AdvanceTutorial(TutorialStep.ExplainBlock).Accepted);
                    }
                }
                Assert.That(guided.IsPaused, Is.False);
                normal.Step();
                guided.Step();
                compared++;
                Compare();
                if (normal.DeploymentAt(Gate) == null && normal.QuoteDeploy(Gate, Roster.Guard).Allowed)
                    Assert.That(guided.Tutorial.Step, Is.EqualTo(TutorialStep.PlaceGuard));
                if (!sawContact && normal.DeploymentAt(Gate)?.Occupant != null)
                {
                    sawContact = true;
                    Assert.That(guided.Tutorial.Step, Is.EqualTo(TutorialStep.ExplainBlock));
                }
            }
            Assert.That((compared, normal.State, guided.Tutorial.Step), Is.EqualTo((322, Phase.Victory, TutorialStep.InspectGuard)));
            Assert.That(placements, Is.EqualTo(2));
            Assert.That(shots, Is.Positive);
            Assert.That(hits, Is.GreaterThan(shots));
            Assert.That(actual.Count, Is.EqualTo(placements + shots + hits));
            int eventCount = actual.Count;
            Assert.That(guided.Actions.InspectGuard(Gate, guided.Tutorial.Guard.InstanceId).Accepted);
            Assert.That(guided.Actions.AdvanceTutorial(TutorialStep.Summary).Accepted);
            Assert.That(actual.Count, Is.EqualTo(eventCount));
            Compare();
            TestContext.Out.WriteLine($"F1 steps={compared}, placed={placements}, shots={shots}, hits={hits}");
        }

        private static void Frozen(Battle b, int attempts)
        {
            var before = Frame(b);
            var step = b.Tutorial.Step;
            Assert.That(b.IsPaused);
            for (int i = 0; i < attempts; i++) b.Step();
            Assert.That(Frame(b), Is.EqualTo(before));
            Assert.That(b.Tutorial.Step, Is.EqualTo(step));
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(4)]
        public void ExcessStepRequestsCannotOvershootIncomeOrFirstOccupant(int multiplier)
        {
            // The core accepts individual steps. Deliberately keep calling it after the stop.
            var b = Tutorial(new Stage(Draft()));
            Start(b);
            Frozen(b, 200 * multiplier);
            Assert.That(b.Deploy(Post, Roster.Beacon));
            for (int i = 0; i < 200 * multiplier; i++) b.Step();
            Assert.That((b.Tick, b.Balance, b.Tutorial.Step), Is.EqualTo((30, 100, TutorialStep.PlaceGuard)));
            Assert.That(b.Deploy(Gate, Roster.Guard));
            for (int i = 0; i < 200 * multiplier; i++) b.Step();
            Assert.That((b.Tick, b.Tutorial.Step, b.Tutorial.Guard.Occupied), Is.EqualTo((154, TutorialStep.ExplainBlock, 1)));
            Assert.That(b.DeploymentAt(Gate).Attack, Is.EqualTo(AttackPhase.Cooldown));
            Frozen(b, 200 * multiplier);
            Assert.That(b.Actions.AdvanceTutorial(TutorialStep.ExplainBlock).Accepted);
            b.Step();
            Assert.That(b.Tick, Is.EqualTo(155));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void DualPauseReleaseOrderPreservesAttackClocksAndMovement(bool playerFirst)
        {
            var b = Tutorial(new Stage(Draft()));
            DeployPair(b);
            RunToStop(b, TutorialStep.ExplainBlock);
            b.SetPaused(true);
            Assert.That(b.PlayerPaused && b.Tutorial.PausesClock);
            Frozen(b, 60);
            if (playerFirst) b.SetPaused(false);
            else Assert.That(b.Actions.AdvanceTutorial(TutorialStep.ExplainBlock).Accepted);
            Assert.That((b.PlayerPaused, b.Tutorial.PausesClock), Is.EqualTo((!playerFirst, playerFirst)));
            Frozen(b, 60);
            if (playerFirst) Assert.That(b.Actions.AdvanceTutorial(TutorialStep.ExplainBlock).Accepted);
            else b.SetPaused(false);
            Assert.That(b.IsPaused, Is.False);
            Assert.That(b.Actions.AdvanceTutorial(TutorialStep.ExplainBlock).Issue, Is.EqualTo(PlayerActionIssue.TutorialLocked));
            bool WindingUp() => b.Runners.Any(r => r.Attack == AttackPhase.Windup) ||
                b.DeploymentOrder.Any(s => b.DeploymentAt(s).Attack == AttackPhase.Windup);
            for (int i = 0; i < 100 && !WindingUp(); i++) b.Step();
            Assert.That(WindingUp());
            b.SetPaused(true);
            Frozen(b, 500);
            int tick = b.Tick;
            b.SetPaused(false);
            b.Step();
            Assert.That(b.Tick, Is.EqualTo(tick + 1));
            RunToStop(b, TutorialStep.InspectGuard);
            Assert.That((b.Tick, b.Tutorial.Guard.Life, b.Tutorial.Guard.Occupied), Is.EqualTo((322, 6, 0)));
        }
    }
}
