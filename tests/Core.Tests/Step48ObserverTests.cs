using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Hxls.Content;
using Hxls.Simulation;
using Hxls.Verification;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed class Step48ObserverTests
    {
        private static DraftEditor Road() => new DraftEditor(StageDraft.Parse(File.ReadAllText(
            Path.Combine(TestContext.CurrentContext.TestDirectory, "tidegate.json"))));

        private static Stage Duel()
        {
            var editor = Road();
            Assert.That(editor.SetGroup(0, 0, 0, 1, 1, 0), Is.EqualTo(PlanIssue.None));
            Assert.That(editor.SetGroupEnemy(0, 0, EnemyCatalog.Brute.Id), Is.EqualTo(PlanIssue.None));
            return new Stage(editor.Current);
        }

        [TestCase("Shot", false)]
        [TestCase("Hit", false)]
        [TestCase("FactCommitted", false)]
        [TestCase("Shot", true)]
        [TestCase("Hit", true)]
        public void FirstStrikeCompletesOnceAndItsNoticeKeepsTheSameTick(string source, bool grid)
        {
            var editor = Road();
            var rule = new TriggerRule("strike", TriggerEvent.Hit, null, "First hit", true, false);
            Assert.That(editor.SetTriggers(new[] { rule }, out var field), Is.True, field);
            var stage = grid ? new Stage(new StageDraft("test:grid", "Grid", 3, 2, new[] { 0, 1, 2 },
                1, 1, 60, 2)) : new Stage(editor.Current);

            (string frames, List<BattleFact> facts) Run(bool inject)
            {
                var b = new Battle(stage);
                var output = new StringWriter();
                var trace = new MoonhookTrace(b, output);
                var facts = new List<BattleFact>();
                b.FactCommitted += facts.Add;
                var fault = new InvalidOperationException(source);
                int injected = -1, reported = 0;
                void Fail()
                {
                    if (!inject || injected >= 0) return;
                    injected = b.Tick;
                    Assert.That(b.Actions.Withdraw(1).Issue, Is.EqualTo(PlayerActionIssue.Busy));
                    b.Step();
                    b.Reset();
                    throw fault;
                }
                if (source == "Shot") b.Shot += (_, _) => Fail();
                if (source == "Hit") b.Hit += (_, _, _) => Fail();
                if (source == "FactCommitted")
                    b.FactCommitted += f => { if (f.Kind == BattleFactKind.Hit) Fail(); };
                Assert.That(grid ? b.ToggleTower(4) : b.Deploy(1, Roster.Watch));
                b.Start();
                for (int i = 0; i < 500 && b.State == Phase.Running; i++)
                {
                    int before = b.Tick;
                    try { b.Step(); }
                    catch (InvalidOperationException ex) when (ex == fault)
                    {
                        reported++;
                        Assert.That(b.Tick, Is.EqualTo(before + 1));
                        Assert.That(facts.Last(f => f.Kind == BattleFactKind.Hit).Tick, Is.EqualTo(b.Tick));
                        if (!grid) Assert.That(b.TriggerPaused);
                    }
                    trace.Frame();
                    if (b.PendingTrigger != null) Assert.That(b.Actions.ConfirmTrigger(b.PendingTrigger).Accepted);
                }
                Assert.That(b.State, Is.Not.EqualTo(Phase.Running));
                Assert.That(reported, Is.EqualTo(inject ? 1 : 0));
                var firstHit = facts.First(f => f.Kind == BattleFactKind.Hit);
                if (!grid) Assert.That(b.TriggerHistory.Single().Fact, Is.EqualTo(firstHit));
                if (inject) Assert.That(injected, Is.EqualTo(firstHit.Tick - (source == "FactCommitted" ? 0 : 1)));
                return (output.ToString(), facts);
            }

            var control = Run(false);
            var actual = Run(true);
            Assert.That(actual.frames, Is.EqualTo(control.frames));
            Assert.That(actual.facts, Is.EqualTo(control.facts));
        }

        [TestCase("Hit")]
        [TestCase("Destroyed")]
        [TestCase("FactCommitted")]
        public void LethalHitForfeitsReceiptAndReleasesBothSidesBeforeErrorEscapes(string source)
        {
            var stage = Duel();
            (string frames, List<BattleFact> facts) Run(bool inject)
            {
                var b = new Battle(stage);
                var output = new StringWriter();
                var trace = new MoonhookTrace(b, output);
                var facts = new List<BattleFact>();
                b.FactCommitted += facts.Add;
                Assert.That(b.Deploy(0, Roster.Guard));
                var guard = b.DeploymentAt(0);
                var receipt = b.QuoteWithdraw(0).Trade.Value;
                var fault = new InvalidOperationException(source);
                if (inject && source == "Hit")
                    b.Hit += (_, target, _) => { if (target == guard && target.Life == 0) throw fault; };
                if (inject && source == "Destroyed")
                    b.DeploymentChanged += (change, _, _) => { if (change == DeploymentChange.Destroyed) throw fault; };
                if (inject && source == "FactCommitted")
                    b.FactCommitted += f => { if (f.Kind == BattleFactKind.Destroyed) throw fault; };
                b.Start();
                int reported = 0;
                for (int i = 0; i < 500 && guard.Life > 0; i++)
                {
                    try { b.Step(); }
                    catch (InvalidOperationException ex) when (ex == fault) { reported++; }
                    trace.Frame();
                }
                Assert.That(guard.Life, Is.Zero);
                Assert.That(reported, Is.EqualTo(inject ? 1 : 0));
                Assert.That(b.DeploymentAt(0), Is.Null);
                Assert.That(guard.Occupant, Is.Null);
                Assert.That(b.Runners.Single().HeldAt, Is.EqualTo(-1));
                Assert.That(facts.Single(f => f.Kind == BattleFactKind.Destroyed).Tick, Is.EqualTo(b.Tick));
                Assert.That(receipt.Owner.QuoteWithdraw(receipt.Previous).Issue, Is.EqualTo(TradeIssue.InvalidReceipt));
                var balance = b.Balance;
                Assert.That(b.Actions.Withdraw(0).Accepted, Is.False);
                Assert.That(b.Balance, Is.EqualTo(balance));
                Assert.That(b.Actions.Deploy(0, Roster.Guard).Accepted);
                b.Step();
                trace.Frame();
                return (output.ToString(), facts);
            }

            var control = Run(false);
            var actual = Run(true);
            Assert.That(actual.frames, Is.EqualTo(control.frames));
            Assert.That(actual.facts, Is.EqualTo(control.facts));
        }

        [Test]
        public void WithdrawalPublishesItsFactOnceEvenWhenTheLegacyCallbackFails()
        {
            var b = new Battle(new Stage(Road().Current));
            Assert.That(b.Deploy(0, Roster.Guard));
            var facts = new List<BattleFact>();
            b.FactCommitted += facts.Add;
            var expected = b.QuoteWithdraw(0).Trade.Value;
            var fault = new InvalidOperationException("withdrawal");
            b.DeploymentChanged += (change, _, _) =>
            {
                if (change == DeploymentChange.Withdrawn) throw fault;
            };
            Assert.That(Assert.Throws<InvalidOperationException>(() => b.Actions.Withdraw(0)), Is.SameAs(fault));
            Assert.That(facts.Single().Kind, Is.EqualTo(BattleFactKind.Withdrawn));
            Assert.That(b.Withdraw(0), Is.False);
            Assert.That(b.Balance, Is.EqualTo(expected.BalanceAfter));
            b.Reset();
            Assert.That(b.Deploy(0, Roster.Guard));
            Assert.That(facts.Select(f => f.Kind), Is.EqualTo(new[]
                { BattleFactKind.Withdrawn, BattleFactKind.Reset, BattleFactKind.Deployed }));
        }

        [Test]
        public void FirstFailureWinsAcrossChannelsAndDoesNotContaminateTheNextOperation()
        {
            var b = new Battle(new Stage(Road().Current));
            Assert.That(b.Deploy(1, Roster.Watch));
            var first = new InvalidOperationException("shot");
            var order = new List<string>();
            b.Shot += (_, _) => order.Add("first subscriber");
            b.Shot += (_, _) => throw first;
            b.Shot += (_, _) => order.Add("after failed shot");
            b.Hit += (_, _, _) => { order.Add("hit"); throw new InvalidOperationException("hit"); };
            b.FactCommitted += f =>
            {
                if (f.Kind != BattleFactKind.Hit) return;
                order.Add("fact");
                throw new InvalidOperationException("fact");
            };
            b.FactCommitted += f => { if (f.Kind == BattleFactKind.Hit) order.Add("after failed fact"); };
            b.Start();
            var error = Assert.Throws<InvalidOperationException>(() =>
            {
                for (int i = 0; i < 500 && b.State == Phase.Running; i++) b.Step();
            });
            Assert.That(error, Is.SameAs(first));
            // A multicast exception still stops that invocation. Later channels run at their normal boundaries.
            Assert.That(order, Is.EqualTo(new[] { "first subscriber", "hit", "fact" }));
            Assert.That(b.Withdraw(1));
            b.Reset();
            Assert.That(b.Actions.ConfirmStart().Accepted);
            b.Step();
            Assert.That(b.Tick, Is.EqualTo(1));
        }

        [Test]
        public void InternalFailureIsNotMaskedByAnEarlierObserverFailure()
        {
            var b = new Battle(Duel());
            Assert.That(b.Deploy(0, Roster.Guard));
            var guard = b.DeploymentAt(0);
            var quote = b.QuoteWithdraw(0).Trade.Value;
            bool corrupted = false;
            b.Hit += (_, target, _) =>
            {
                if (target != guard || target.Life != 0) return;
                // Deliberately break the invariant used by RemoveDestroyed through the test-only friend assembly.
                corrupted = quote.Owner.Forfeit(quote.Previous);
                throw new ApplicationException("observer");
            };
            b.Start();
            Assert.Throws<InvalidOperationException>(() =>
            {
                for (int i = 0; i < 500 && b.State == Phase.Running; i++) b.Step();
            });
            Assert.That(corrupted);
            b.Reset();
            Assert.That(b.Deploy(0, Roster.Guard));
        }
    }
}
