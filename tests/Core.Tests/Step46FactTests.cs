using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Hxls.Content;
using Hxls.Simulation;
using NUnit.Framework;
using static Hxls.Simulation.BattleFactKind;

namespace Hxls.Tests
{
    public sealed class Step46FactTests
    {
        private static StageDraft Draft(string name) => StageDraft.Parse(File.ReadAllText(
            Path.Combine(TestContext.CurrentContext.TestDirectory, name + ".json")));

        private static List<BattleFact> Observe(Battle b)
        {
            var facts = new List<BattleFact>();
            long sequence = 0;
            b.FactCommitted += fact =>
            {
                if (fact.Kind == Reset) sequence = 0;
                Assert.That(fact.Sequence, Is.EqualTo(++sequence));
                Assert.That(fact.Tick, Is.EqualTo(b.Tick));
                facts.Add(fact);

                var actions = b.Actions;
                var before = (b.Tick, b.State, b.PlayerPaused, b.Balance, b.Tutorial?.Step);
                Assert.That(actions.ConfirmStart().Issue, Is.EqualTo(PlayerActionIssue.Busy));
                Assert.That(actions.Deploy(0, Roster.Guard).Issue, Is.EqualTo(PlayerActionIssue.Busy));
                Assert.That(actions.Withdraw(1).Issue, Is.EqualTo(PlayerActionIssue.Busy));
                Assert.That(actions.AdvanceTutorial(TutorialStep.ExplainBlock).Issue, Is.EqualTo(PlayerActionIssue.Busy));
                Assert.That(b.QuoteWithdraw(0).Placement, Is.EqualTo(PlacementIssue.Busy));
                Assert.That(b.Deploy(0, Roster.Guard) || b.Withdraw(1) || b.ToggleTower(4), Is.False);
                b.Start();
                b.SetPaused(!b.PlayerPaused);
                b.Step();
                b.Reset();
                Assert.That(b.Actions, Is.SameAs(actions));
                Assert.That((b.Tick, b.State, b.PlayerPaused, b.Balance, b.Tutorial?.Step), Is.EqualTo(before));
            };
            return facts;
        }

        [Test]
        public void PausedReplacementUsesIncomingInstanceAndRejectedCommandsStaySilent()
        {
            var b = new Battle(new Stage(Draft("tidegate")), requireOpeningIntel: true);
            var facts = Observe(b);
            var changes = new List<DeploymentChange>();
            b.DeploymentChanged += (change, _, _) => changes.Add(change);
            var a = b.Actions;
            Assert.That(a.ConfirmStart().Issue, Is.EqualTo(PlayerActionIssue.IntelRequired));
            Assert.That(a.Withdraw(1).Accepted || b.Deploy(0, Roster.Watch), Is.False);
            Assert.That(a.ViewIntel(0).Accepted);
            Assert.That(facts, Is.Empty);
            Assert.That(b.Deploy(1, Roster.Beacon));
            var original = b.DeploymentAt(1);
            Assert.That(facts.Single().SourceId, Is.EqualTo(original.InstanceId));
            Assert.That(a.ConfirmStart().Accepted);
            b.Step();
            b.SetPaused(true);
            int before = facts.Count;
            b.Step();
            Assert.That(a.ConfirmStart().Accepted || a.Deploy(1, Roster.Beacon).Accepted, Is.False);
            Assert.That(facts.Count, Is.EqualTo(before));

            int afterSwap = b.QuoteDeploy(1, Roster.Watch).Trade.Value.BalanceAfter;
            b.FactCommitted += f =>
            {
                if (f.Kind != Deployed) return;
                Assert.That(changes.Last(), Is.EqualTo(DeploymentChange.Replaced));
                Assert.That((b.DeploymentAt(1).InstanceId, b.Balance, b.PlayerPaused),
                    Is.EqualTo((f.SourceId, afterSwap, true)));
            };
            var replaced = a.Deploy(1, Roster.Watch);
            Assert.That(replaced.Accepted);
            Assert.That(replaced.InstanceId, Is.Not.EqualTo(original.InstanceId));
            Assert.That(facts.Count, Is.EqualTo(before + 1));
            Assert.That(facts.Last().SourceId, Is.EqualTo(replaced.InstanceId));
            Assert.That(b.Withdraw(1));
            Assert.That(a.Withdraw(1).Accepted, Is.False);
            Assert.That(facts.Skip(before).Select(f => f.Kind), Is.EqualTo(new[] { Deployed, Withdrawn }));
            foreach (var fact in facts.Skip(before))
            {
                Assert.That((fact.SourceId, fact.SiteId, fact.UnitId, fact.Tick),
                    Is.EqualTo((replaced.InstanceId.Value, replaced.SiteId, replaced.DefenderId, 1)));
            }
            Assert.That(changes, Is.EqualTo(new[] { DeploymentChange.Placed, DeploymentChange.Replaced,
                DeploymentChange.Withdrawn }));
            Assert.That(b.PlayerPaused);
        }

        [Test]
        public void ResetStartsFreshAndLateActionsCannotAffectTheNewRun()
        {
            var b = new Battle(new Stage(Draft("quay-drill")));
            var facts = Observe(b);
            var stale = b.Actions;
            var old = stale.Deploy(1, Roster.Beacon);
            b.Start();
            b.Step();
            b.SetPaused(true);
            Assert.That(stale.Deploy(0, Roster.Guard).Quote.Value.Issue, Is.EqualTo(TradeIssue.InsufficientFunds));
            Assert.That(facts.Select(f => f.Kind), Is.EqualTo(new[] { Deployed, Started }));
            b.Reset();
            Assert.That((b.Tick, b.State, b.IsPaused, b.Balance), Is.EqualTo((0, Phase.Planning, false, b.Map.Rules.InitialBalance)));
            Assert.That(b.DeploymentOrder, Is.Empty);
            Assert.That(stale.ConfirmStart().Issue, Is.EqualTo(PlayerActionIssue.StaleRun));
            Assert.That(stale.Deploy(1, Roster.Beacon).Issue, Is.EqualTo(PlayerActionIssue.StaleRun));
            Assert.That(facts.Last().Kind, Is.EqualTo(Reset));
            Assert.That(facts.Count, Is.EqualTo(3));
            var fresh = b.Actions.Deploy(1, Roster.Beacon);
            Assert.That(fresh.Accepted);
            Assert.That(fresh.InstanceId, Is.Not.EqualTo(old.InstanceId));
            Assert.That(stale.Withdraw(1).Issue, Is.EqualTo(PlayerActionIssue.StaleRun));
            Assert.That(facts.Last().SourceId, Is.EqualTo(fresh.InstanceId));
            Assert.That(facts.Select(f => f.Sequence), Is.EqualTo(new long[] { 1, 2, 1, 2 }));
        }

        [TestCase(1, Phase.Defeat)]
        [TestCase(2, Phase.Victory)]
        public void TerminalBatchIncludesIncomeBeforeFirstNotificationAndCannotRepeat(int health, Phase outcome)
        {
            int end = BattleEconomy.IncomeInterval;
            var b = new Battle(new Stage(new StageDraft("test:short", "Short", 3, 2, new[] { 0, 1 }, 1, 1, end, health)));
            var facts = Observe(b);
            int initial = b.Balance;
            b.FactCommitted += f =>
            {
                if (f.Tick == end)
                    Assert.That((b.State, b.Health, b.Balance), Is.EqualTo((outcome, health - 1, initial + BattleEconomy.IncomeAmount)));
            };
            b.Start();
            b.Step();
            var runner = b.Runners.Single();
            for (int i = 1; i < end; i++) b.Step();
            Assert.That(facts.Select(f => f.Kind), Is.EqualTo(outcome == Phase.Defeat
                ? new[] { Started, Spawned, Leaked, Defeat, Income }
                : new[] { Started, Spawned, Leaked, WaveCleared, Victory, Income }));
            Assert.That((facts[1].Tick, facts[1].SourceId, facts[1].UnitId), Is.EqualTo((1, runner.InstanceId, runner.EnemyId)));
            Assert.That((facts[2].SourceId, facts[2].Amount), Is.EqualTo((runner.InstanceId, 1)));
            Assert.That(facts.Skip(2).All(f => f.Tick == end));
            Assert.That(facts.Last().Amount, Is.EqualTo(b.Balance - initial));
            Assert.That(facts.All(f => f.SiteId == null && f.TargetId == 0 && f.WaveIndex == 0));
            Assert.That(facts.Last().SourceId, Is.Zero);
            Assert.That(facts.Last().UnitId, Is.Null);
            int count = facts.Count;
            b.Step();
            b.Start();
            Assert.That(b.ToggleTower(4), Is.False);
            Assert.That((b.Tick, facts.Count), Is.EqualTo((end, count)));
            TestContext.Out.WriteLine($"tick={end} balance={b.Balance} {string.Join(", ", facts.Select(f => f.Kind))}");
        }

        [Test]
        public void BruteDamageIsClampedAndGuardDestructionFollowsLegacyCallbacks()
        {
            var editor = new DraftEditor(Draft("tidegate"));
            Assert.That(editor.SetGroup(0, 0, 0, 1, 1, 0), Is.EqualTo(PlanIssue.None));
            Assert.That(editor.SetGroupEnemy(0, 0, EnemyCatalog.Brute.Id), Is.EqualTo(PlanIssue.None));
            var b = new Battle(new Stage(editor.Current));
            var facts = Observe(b);
            Assert.That(b.Deploy(0, Roster.Guard));
            var guard = b.DeploymentAt(0);
            var order = new List<string>();
            b.Hit += (_, victim, _) =>
            {
                if (victim == guard && victim.Life == 0) order.Add("legacy hit");
            };
            b.DeploymentChanged += (change, _, _) =>
            {
                if (change == DeploymentChange.Destroyed) order.Add("legacy removal");
            };
            b.FactCommitted += f =>
            {
                if (f.Kind == Hit && f.TargetId == guard.InstanceId && guard.Life == 0)
                {
                    Assert.That(b.DeploymentAt(0), Is.Null);
                    order.Add("hit");
                }
                if (f.Kind == Destroyed) order.Add("removed");
            };
            b.Start();
            for (int i = 0; i < 500 && guard.Life > 0; i++) b.Step();
            Assert.That(order, Is.EqualTo(new[] { "legacy hit", "legacy removal", "hit", "removed" }));
            var hits = facts.Where(f => f.Kind == Hit && f.TargetId == guard.InstanceId).ToArray();
            Assert.That(hits.Sum(f => f.Amount), Is.EqualTo(guard.Stats.MaxHealth));
            Assert.That(hits.Last().Amount, Is.LessThan(EnemyCatalog.Brute.Stats.AttackPower));
            Assert.That(hits.All(f => f.SiteId == null && f.UnitId == EnemyCatalog.Brute.Id));
            var death = facts.Single(f => f.Kind == Destroyed);
            Assert.That((death.SourceId, death.SiteId, death.UnitId, death.Tick),
                Is.EqualTo((guard.InstanceId, "gate", guard.Unit.Id, hits.Last().Tick)));
            Assert.That(facts.Count(f => f.Kind == Blocked), Is.EqualTo(1));
            Assert.That(facts.Any(f => f.Kind == Withdrawn), Is.False);
        }

        private static IEnumerable<object> Frame(Battle b)
        {
            static object Actor(Combatant c) => (c.InstanceId, c.Life, c.Position, c.Attack,
                c.ReadyTick, c.ImpactTick, c.TargetInstanceId);
            yield return (b.Tick, b.State, b.Health, b.Balance, b.NextIncomeTick, b.IsPaused);
            yield return (b.WaveIndex, b.WaveStartTick, b.Spawned, b.Defeated, b.Blocks);
            foreach (int slot in b.DeploymentOrder)
            {
                var d = b.DeploymentAt(slot);
                yield return (slot, d.Unit.Id, d.Occupant?.InstanceId);
                yield return Actor(d);
            }
            foreach (var r in b.Runners)
            {
                yield return (r.Id, r.EnemyId, r.Route?.Id, r.Lateral, r.HeldAt);
                yield return (r.RoadProgress, r.Progress, r.LastAdvance, r.PreviousPosition);
                yield return Actor(r);
            }
        }

        [Test]
        public void ReentrantObserverMatchesOrdinaryRunAtEveryBoundaryAndHitsMatchOnce()
        {
            var map = new Stage(Draft("quay-drill"));
            var normal = new Battle(map);
            var watched = new Battle(map);
            var facts = Observe(watched);
            var hits = new List<(int, long, long, int, string, string)>();
            int shots = 0;
            normal.Shot += (_, _) => shots++;
            normal.Hit += (source, target, amount) =>
            {
                var post = source as Deployment;
                hits.Add((normal.Tick + 1, source.InstanceId, target.InstanceId, amount,
                    post == null ? null : map.Network.Sites[post.Slot].Id, post?.Unit.Id ?? ((Runner)source).EnemyId));
            };

            void Both(Action<Battle> action)
            {
                int count = facts.Count;
                action(normal);
                Assert.That(facts.Count, Is.EqualTo(count));
                action(watched);
                Assert.That(Frame(watched), Is.EqualTo(Frame(normal)), $"completed tick {normal.Tick}");
            }

            Both(b => b.Start());
            Both(b => Assert.That(b.Deploy(1, Roster.Beacon)));
            for (int i = 0; i < 1000 && normal.State == Phase.Running; i++)
            {
                if (normal.DeploymentAt(0) == null && normal.QuoteDeploy(0, Roster.Guard).Allowed)
                    Both(b => Assert.That(b.Deploy(0, Roster.Guard)));
                int before = normal.Blocks;
                Both(b => b.Step());
                if (normal.Blocks != before)
                {
                    var guard = normal.DeploymentAt(0);
                    var block = facts.Single(f => f.Kind == Blocked && f.Tick == normal.Tick);
                    Assert.That((block.SourceId, block.TargetId, block.SiteId, block.UnitId),
                        Is.EqualTo((guard.InstanceId, guard.Occupant.InstanceId, "gate", guard.Unit.Id)));
                }
            }

            Assert.That(normal.State, Is.EqualTo(Phase.Victory));
            Assert.That(shots, Is.Positive);
            Assert.That(hits.Count, Is.GreaterThan(shots));
            Assert.That(facts.Where(f => f.Kind == Hit).Select(f =>
                (f.Tick, f.SourceId, f.TargetId, f.Amount, f.SiteId, f.UnitId)), Is.EqualTo(hits));
            Assert.That(facts.Count(f => f.Kind == Spawned), Is.EqualTo(normal.Spawned));
            Assert.That(facts.Count(f => f.Kind == Destroyed), Is.EqualTo(normal.Defeated));
            Assert.That(normal.Blocks, Is.Positive);
            Assert.That(facts.Count(f => f.Kind == Blocked), Is.EqualTo(normal.Blocks));
            TestContext.Out.WriteLine($"steps={normal.Tick} shots={shots} hits={hits.Count} blocks={normal.Blocks} facts={facts.Count}");
        }

        [Test]
        public void TutorialTransitionsAreVisibleInsideCommittedCallbacks()
        {
            var b = Battle.CreateTutorial(new Stage(Draft("quay-drill")), "post", "gate");
            var facts = Observe(b);
            var steps = new List<TutorialStep>();
            b.FactCommitted += _ => steps.Add(b.Tutorial.Step);
            Assert.That(b.Actions.AdvanceTutorial(TutorialStep.Briefing).Accepted);
            Assert.That(b.Actions.ViewIntel(0).Accepted);
            b.Start();
            Assert.That(steps.Single(), Is.EqualTo(TutorialStep.PlaceBeacon));
            Assert.That(b.Deploy(1, Roster.Beacon));
            Assert.That(steps.Last(), Is.EqualTo(TutorialStep.WaitForFunds));

            void Until(BattleFactKind kind, TutorialStep expected)
            {
                for (int i = 0; i < 1000 && !b.IsPaused && b.State == Phase.Running; i++) b.Step();
                int index = facts.FindIndex(f => f.Kind == kind);
                Assert.That(index, Is.GreaterThanOrEqualTo(0));
                Assert.That((facts[index].Tick, steps[index]), Is.EqualTo((b.Tick, expected)));
                TestContext.Out.WriteLine($"tick={b.Tick} {kind} {expected} balance={b.Balance}");
            }

            Until(Income, TutorialStep.PlaceGuard);
            Assert.That(b.Deploy(0, Roster.Guard));
            Assert.That(steps.Last(), Is.EqualTo(TutorialStep.WaitForBlock));
            Until(Blocked, TutorialStep.ExplainBlock);
            Assert.That(b.Actions.AdvanceTutorial(TutorialStep.ExplainBlock).Accepted);
            Until(Victory, TutorialStep.InspectGuard);
            b.Reset();
            Assert.That(steps.Last(), Is.EqualTo(TutorialStep.Briefing));
        }

        [Test]
        public void WaveClearKeepsDepartingWaveAndIncomeOnlyCreditsRemainingCapacity()
        {
            var editor = new DraftEditor(Draft("tidegate"));
            // Leave one core health after the empty field leaks wave zero.
            Assert.That(editor.SetGroup(0, 0, 0, 1, 1, 0), Is.EqualTo(PlanIssue.None));
            Assert.That(editor.AddWave(0), Is.EqualTo(PlanIssue.None));
            Assert.That(editor.SetRules(BattleEconomy.BalanceCap - 1, StageRules.Default.DefenderIds),
                Is.EqualTo(StageRuleIssue.None));
            var b = new Battle(new Stage(editor.Current));
            var facts = Observe(b);
            b.Start();
            for (int i = 0; i < 1000 && b.WaveIndex == 0 && b.State == Phase.Running; i++) b.Step();
            Assert.That(b.WaveIndex, Is.EqualTo(1));
            Assert.That(facts.Single(f => f.Kind == Income).Amount, Is.EqualTo(1));
            Assert.That(b.Balance, Is.EqualTo(BattleEconomy.BalanceCap));
            var cleared = facts.Single(f => f.Kind == WaveCleared);
            Assert.That((cleared.WaveIndex, cleared.Tick), Is.EqualTo((0, b.Tick)));
            for (int i = 0; i < 1000 && facts.Last().WaveIndex == 0; i++) b.Step();
            Assert.That((facts.Last().Kind, facts.Last().WaveIndex), Is.EqualTo((Spawned, 1)));
        }

        [Test]
        public void ReplacingBlockerAtImpactCancelsTheHitAndDoesNotRecapture()
        {
            var b = new Battle(new Stage(Draft("tidegate")));
            var facts = Observe(b);
            Assert.That(b.Deploy(0, Roster.Snare));
            b.Start();
            for (int i = 0; i < 200 && b.DeploymentAt(0).Occupant?.ImpactTick != b.Tick; i++) b.Step();
            var attacker = b.DeploymentAt(0).Occupant;
            Assert.That(attacker.ImpactTick, Is.EqualTo(b.Tick));
            Assert.That(b.Deploy(0, Roster.Guard));
            var guard = b.DeploymentAt(0);
            b.Step();
            Assert.That(attacker.HeldAt, Is.EqualTo(-1));
            Assert.That(guard.Life, Is.EqualTo(guard.Stats.MaxHealth));
            Assert.That(facts.Any(f => f.Kind == Hit), Is.False);
            Assert.That(facts.Single(f => f.Kind == Blocked).TargetId, Is.EqualTo(attacker.InstanceId));
        }

        [Test]
        public void ThrowingObserverCannotReplayTheRestOfATerminalBatchAfterReset()
        {
            var b = new Battle(new Stage(new StageDraft("test:short", "Short", 3, 2, new[] { 0, 1 }, 1, 1, 30, 1)));
            b.Start();
            b.FactCommitted += f =>
            {
                if (f.Kind == Leaked) throw new InvalidOperationException("observer");
            };
            for (int i = 0; i < 29; i++) b.Step();
            Assert.Throws<InvalidOperationException>(b.Step);
            Assert.That(b.State, Is.EqualTo(Phase.Defeat));
            var facts = Observe(b);
            b.Reset();
            Assert.That(b.ToggleTower(4));
            Assert.That(facts.Select(f => f.Kind), Is.EqualTo(new[] { Reset, Deployed }));
            Assert.That(facts.Last().SiteId, Is.Null);
        }
    }
}
