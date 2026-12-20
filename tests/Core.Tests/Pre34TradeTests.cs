using System.Linq;
using Hxls.Content;
using Hxls.Simulation;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using static Hxls.Tests.Pre34Pier;

namespace Hxls.Tests
{
    public class Pre34TradeTests
    {
        [Test]
        public void IncomeBoundaryAndPausedTrades()
        {
            var b = new Battle(Stage.Parse(Pier(Group(Raider)).ToString()));
            Assert.That(b.Balance, Is.EqualTo(400));
            Assert.That(b.Deploy(West, Roster.Beacon));
            Assert.That(b.Balance, Is.EqualTo(280));
            Assert.That(b.QuoteWithdraw(West).Trade.Value.Refund, Is.EqualTo(120));
            Assert.That(b.Withdraw(West));
            Assert.That(b.Balance, Is.EqualTo(400));
            Assert.That(b.Deploy(West, Roster.Beacon));
            var original = b.DeploymentAt(West);
            b.Start();
            Assert.That(b.QuoteWithdraw(West).Trade.Value.Refund, Is.EqualTo(60));
            Until(b, 29);
            Assert.That((b.Balance, b.NextIncomeTick), Is.EqualTo((280, 30L)));
            var prior = b.QuoteDeploy(West, Roster.Watch).Trade.Value;
            Assert.That(prior.BalanceAfter, Is.EqualTo(200));
            b.Step();
            Assert.That((b.Balance, b.NextIncomeTick), Is.EqualTo((290, 60L)));
            b.SetPaused(true);
            var position = b.Runners.Single().Position;
            for (int i = 0; i < 90; i++) b.Step();
            Assert.That((b.Tick, b.Balance, b.Runners.Single().Position), Is.EqualTo((30, 290, position)));
            var q = b.QuoteDeploy(West, Roster.Watch).Trade.Value;
            Assert.That((q.OldPrice, q.NewPrice, q.Refund, q.BalanceAfter), Is.EqualTo((120, 140, 60, 210)));
            Assert.That(b.Deploy(West, Roster.Watch));
            Assert.That(b.Balance, Is.EqualTo(210));
            var watch = b.DeploymentAt(West);
            Assert.That(watch.InstanceId, Is.Not.EqualTo(original.InstanceId));
            Assert.That(b.Withdraw(West));
            Assert.That(b.Balance, Is.EqualTo(280));
            Assert.That(b.Deploy(West, Roster.Watch));
            Assert.That(b.DeploymentAt(West).InstanceId, Is.Not.EqualTo(watch.InstanceId));
            b.SetPaused(false);
            Until(b, 59);
            Assert.That(b.Balance, Is.EqualTo(140));
            b.Step();
            Assert.That(b.Balance, Is.EqualTo(150));
        }

        [Test]
        public void FailurePreservesPendingShotAndTurnOrder()
        {
            var b = Run(Raider);
            foreach (int slot in new[] { West, Mid, East }) Assert.That(b.Deploy(slot, Roster.Beacon));
            b.Step();
            var tower = b.DeploymentAt(West);
            Assert.That(tower.Attack, Is.EqualTo(AttackPhase.Windup));
            var runner = b.Runners.Single();
            int changes = 0;
            b.DeploymentChanged += (_, _, _) => changes++;
            var quote = b.QuoteDeploy(West, Roster.Watch);
            Assert.That(quote.Allowed, Is.False);
            Assert.That(quote.Issue, Is.EqualTo(TradeIssue.InsufficientFunds));
            Assert.That(quote.Trade.Value.Shortfall, Is.EqualTo(40));
            Assert.That(b.Deploy(West, Roster.Watch), Is.False);
            Assert.That(b.QuoteDeploy(West, Roster.Beacon).Issue, Is.EqualTo(TradeIssue.SameDefender));
            Assert.That(b.Deploy(West, Roster.Beacon), Is.False);
            var unknown = Defender.Tower("qa:unknown", 100, 25);
            Assert.That(b.QuoteDeploy(West, unknown).Issue, Is.EqualTo(TradeIssue.UnknownDefender));
            Assert.That(b.Deploy(West, unknown), Is.False);
            Assert.That(b.DeploymentAt(West), Is.SameAs(tower));
            Assert.That(b.DeploymentOrder, Is.EqualTo(new[] { West, Mid, East }));
            Assert.That((changes, b.Balance, tower.Life, tower.ImpactTick, tower.ReadyTick),
                Is.EqualTo((0, 40, 8, 2, 17)));
            Assert.That(tower.Target, Is.SameAs(runner));
            Until(b, 3);
            Assert.That(runner.Life, Is.EqualTo(3));
        }

        [Test]
        public void RepeatedGuardDoesNotHealOrReleaseAndResetClearsPausedCombat()
        {
            var b = Run(Brute, Roster.Guard);
            Until(b, 280);
            var guard = b.DeploymentAt(Gate);
            var r = b.Runners.Single();
            b.SetPaused(true);
            Assert.That(b.Deploy(Gate, Roster.Guard), Is.False);
            Assert.That(b.DeploymentAt(Gate), Is.SameAs(guard));
            Assert.That(guard.Occupant, Is.SameAs(r));
            Assert.That((guard.Life, b.Balance), Is.EqualTo((7, 390)));
            b.Reset();
            Assert.That((b.State, b.IsPaused, b.Tick, b.Balance, b.NextIncomeTick),
                Is.EqualTo((Phase.Planning, false, 0, 400, 30L)));
            Assert.That((b.Spawned, b.Defeated, b.Blocks, b.Health), Is.EqualTo((0, 0, 0, 20)));
            Assert.That(b.DeploymentOrder, Is.Empty);
            Assert.That(b.Runners, Is.Empty);
            Assert.That(guard.Occupant, Is.Null);
            Assert.That(r.HeldAt, Is.EqualTo(-1));
            Assert.That(b.Deploy(Gate, Roster.Guard));
            Assert.That(b.DeploymentAt(Gate).Life, Is.EqualTo(10));
            Assert.That(b.QuoteWithdraw(Gate).Trade.Value.Refund, Is.EqualTo(100));
        }

        [Test]
        public void IdleWavesEarnIncomeAndReplacementCapsOnlyTheNetAmount()
        {
            var input = Pier(Group(Glider, delay: 900));
            var wave = input["waves"][0];
            wave["delay"] = 900;
            input["waves"] = new JArray(Enumerable.Range(0, 5).Select(_ => wave.DeepClone()));
            var b = new Battle(Stage.Parse(input.ToString()));
            Assert.That(b.Deploy(West, Roster.Beacon));
            b.Start();
            Until(b, 2159);
            Assert.That(b.WaveIndex, Is.EqualTo(1));
            Assert.That(b.Runners, Is.Empty);
            b.Step();
            Assert.That(b.Balance, Is.EqualTo(280 + 72 * 10));
            Until(b, 6359);
            Assert.That(b.Balance, Is.EqualTo(2390));
            Until(b, 6390);
            Assert.That(b.Balance, Is.EqualTo(2400));
            Assert.That(b.QuoteDeploy(West, Roster.Watch).Trade.Value.BalanceAfter, Is.EqualTo(2320));
            Assert.That(b.Deploy(West, Roster.Watch));
            Assert.That(b.Balance, Is.EqualTo(2320));
            Until(b, 6450);
            Assert.That(b.Withdraw(West));
            Assert.That(b.Balance, Is.EqualTo(2400));
        }

        [TestCase(1, Phase.Defeat)]
        [TestCase(2, Phase.Victory)]
        public void FinalStepPaysOnceThenFreezes(int health, Phase outcome)
        {
            var input = Pier(Group(Glider, delay: 10));
            input["health"] = health;
            var b = new Battle(Stage.Parse(input.ToString()));
            Assert.That(b.Deploy(Gate, Roster.Snare));
            b.Start();
            Until(b, 329);
            Assert.That(b.Balance, Is.EqualTo(440));
            b.Step();
            Assert.That(b.State, Is.EqualTo(outcome));
            Assert.That(b.QuoteWithdraw(Gate).Issue, Is.EqualTo(TradeIssue.BattleEnded));
            Assert.That(b.Withdraw(Gate), Is.False);
            Assert.That(b.Deploy(Gate, Roster.Guard), Is.False);
            Assert.That(b.Deploy(West, Roster.Watch), Is.False);
            for (int i = 0; i < 60; i++) b.Step();
            Assert.That((b.Tick, b.Balance, b.UnitAt(Gate)), Is.EqualTo((330, 450, Roster.Snare)));
            b.Reset();
            Assert.That((b.Health, b.Tick, b.State, b.Balance), Is.EqualTo((health, 0, Phase.Planning, 400)));
        }
    }
}
