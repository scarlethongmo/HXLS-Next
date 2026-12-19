using System.Collections.Generic;
using System.Linq;
using Hxls.Content;
using Hxls.Simulation;
using NUnit.Framework;
using static Hxls.Tests.Pre34Pier;

namespace Hxls.Tests
{
    public class Pre34ReplayTests
    {
        private static string Actor(Combatant a) =>
            $"{a.InstanceId}/{a.Life}@{a.Position.X},{a.Position.Y} {a.Attack}>{a.TargetInstanceId} " +
            $"impact={a.ImpactTick} ready={a.ReadyTick}";

        private static string Frame(Battle b)
        {
            var defenders = b.DeploymentOrder.Select(b.DeploymentAt).Select(d =>
                $"{d.Slot}:{d.Unit.Id} {Actor(d)} holds={d.Occupant?.InstanceId}");
            var runners = b.Runners.Select(r =>
                $"{r.Id}:{r.EnemyId} {Actor(r)} held={r.HeldAt} from={r.PreviousPosition.X},{r.PreviousPosition.Y} " +
                $"progress={r.RoadProgress} advance={r.LastAdvance}");
            return $"{b.Tick} {b.State} paused={b.IsPaused} balance={b.Balance} next={b.NextIncomeTick} " +
                $"hp={b.Health} spawned={b.Spawned} kills={b.Defeated} blocks={b.Blocks} " +
                string.Join(" | ", defenders.Concat(runners));
        }

        private static List<string> Replay(Stage stage, int batch, Phase outcome)
        {
            var b = new Battle(stage);
            var events = new List<string>();
            b.DeploymentChanged += (reason, old, fresh) =>
                events.Add($"{b.Tick} {reason} {old?.InstanceId}->{fresh?.InstanceId}");
            b.Hit += (source, victim, damage) =>
                events.Add($"{b.Tick} hit {source.InstanceId}>{victim.InstanceId} -{damage} left={victim.Life}");
            b.Shot += (slot, r) => events.Add($"{b.Tick} shot {slot}>{r.Id}");

            void Trade(int slot, Defender unit, TradeIssue expected = TradeIssue.None)
            {
                var quote = unit == null ? b.QuoteWithdraw(slot) : b.QuoteDeploy(slot, unit);
                Assert.That(quote.Issue, Is.EqualTo(expected), $"t={b.Tick} slot={slot}");
                var q = quote.Trade.Value;
                bool ok = unit == null ? b.Withdraw(slot) : b.Deploy(slot, unit);
                Assert.That(ok, Is.EqualTo(expected == TradeIssue.None));
                Assert.That(b.Balance, Is.EqualTo(q.BalanceAfter));
                events.Add($"{b.Tick} trade {slot} {unit?.Id} {ok} {quote.Issue} refund={q.Refund} " +
                    $"short={q.Shortfall} {q.BalanceBefore}->{b.Balance}");
            }

            Trade(Gate, Roster.Snare);
            Trade(East, Roster.Beacon);
            b.Start();
            int boundaries = 0;
            while (b.State == Phase.Running && b.Tick < 900)
            {
                // A host update may straddle several inputs. Poll the logical clock
                // inside the batch, including between consecutive steps 29 and 30.
                for (int i = 0; i < batch && b.State == Phase.Running; i++)
                {
                    int t = b.Tick;
                    switch (t)
                    {
                        case 29:
                            Trade(East, Roster.Beacon, TradeIssue.SameDefender);
                            boundaries++;
                            break;
                        case 30:
                            b.SetPaused(true);
                            Trade(East, Roster.Watch);
                            Trade(East, null);
                            b.Step();
                            events.Add(Frame(b));
                            Assert.That((b.Tick, b.Balance), Is.EqualTo((30, 220)));
                            b.SetPaused(false);
                            boundaries++;
                            break;
                        case 89:
                            Assert.That(b.Runners[0].Target, Is.SameAs(b.DeploymentAt(Gate)));
                            Trade(Gate, Roster.Guard);
                            boundaries++;
                            break;
                        case 117:
                            Trade(East, Roster.Beacon);
                            boundaries++;
                            break;
                        case 121:
                            Trade(Mid, Roster.Watch, TradeIssue.InsufficientFunds);
                            boundaries++;
                            break;
                    }
                    b.Step();
                    Assert.That(b.Tick, Is.EqualTo(t + 1));
                    events.Add(Frame(b));
                    if (batch == 1 && (t == 29 || t == 30 || t >= 87 && t <= 89))
                        TestContext.WriteLine(events.Last());
                }
            }
            Assert.That(boundaries, Is.EqualTo(5));
            Assert.That(b.Blocks, Is.Positive);
            Assert.That(events.Any(e => e.Contains(" shot ")));
            Assert.That(events.Any(e => e.Contains(" hit ")));
            Assert.That(b.State, Is.EqualTo(outcome));
            if (batch == 1) TestContext.WriteLine(Frame(b));
            Trade(West, Roster.Beacon, TradeIssue.BattleEnded);
            events.Add(Frame(b));
            return events;
        }

        [Test]
        public void ResettingAnotherBattleCannotReleaseThisBattlesLock()
        {
            var stage = Stage.Parse(Pier(Group(Striker)).ToString());
            var a = new Battle(stage);
            var b = new Battle(stage);
            foreach (var battle in new[] { a, b })
            {
                Assert.That(battle.Deploy(Gate, Roster.Guard));
                battle.Start();
                Until(battle, 89);
            }
            Assert.That(a.Runners.Single(), Is.Not.SameAs(b.Runners.Single()));
            Assert.That(a.DeploymentAt(Gate), Is.Not.SameAs(b.DeploymentAt(Gate)));
            var pending = Frame(b);
            Assert.That(a.Withdraw(Gate));
            a.Reset();
            Assert.That(Frame(b), Is.EqualTo(pending));
            b.Step();
            Assert.That(b.DeploymentAt(Gate).Life, Is.EqualTo(8));
            Assert.That((a.Balance, b.Balance), Is.EqualTo((400, 330)));
        }

        [TestCase(1, Phase.Defeat)]
        [TestCase(20, Phase.Victory)]
        public void MixedFlightAndGroundInputsAreBatchIndependent(int health, Phase outcome)
        {
            var map = Pier(Group(Striker), Group(Brute), Group(Raider, delay: 7), Group(Glider, delay: 33));
            map["health"] = health;
            var stage = Stage.Parse(map.ToString());
            var single = Replay(stage, 1, outcome);
            foreach (int batch in new[] { 2, 4 })
                Assert.That(Replay(stage, batch, outcome), Is.EqualTo(single), $"batch={batch}");
        }
    }
}
