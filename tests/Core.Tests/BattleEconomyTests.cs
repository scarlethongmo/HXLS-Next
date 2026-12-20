using System;
using Hxls.Simulation;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed class BattleEconomyTests
    {
        private static DefenderReceipt Apply(BattleEconomy money, TradeQuote quote)
        {
            Assert.That(quote.Issue, Is.EqualTo(TradeIssue.None));
            int calls = 0;
            DefenderReceipt installed = null;
            var result = money.Commit(quote, next =>
            {
                Assert.That(money.Balance, Is.EqualTo(quote.BalanceBefore));
                calls++;
                installed = next;
                return true;
            });
            Assert.That((result, calls, money.Balance), Is.EqualTo((TradeIssue.None, 1, quote.BalanceAfter)));
            return installed;
        }

        private static void Reject(BattleEconomy money, TradeQuote quote, TradeIssue expected)
        {
            int before = money.Balance;
            var result = money.Commit(quote, _ => throw new AssertionException("Unexpected deployment change"));
            Assert.That((result, money.Balance), Is.EqualTo((expected, before)));
        }

        [TestCase("base:beacon", 120)]
        [TestCase("base:watch", 140)]
        [TestCase("base:snare", 60)]
        [TestCase("base:guard", 100)]
        public void StableIdsPriceEachNewPurchase(string id, int price)
        {
            var money = new BattleEconomy();
            Assert.That(BattleEconomy.TryGetPrice(id, out int listed));
            Assert.That(listed, Is.EqualTo(price));
            var quote = money.QuoteDeploy(id);
            Assert.That((quote.OldPrice, quote.Refund, quote.NewPrice, quote.BalanceDelta),
                Is.EqualTo((0, 0, price, -price)));
            var receipt = Apply(money, quote);
            Assert.That((receipt.DefenderId, receipt.Paid, money.Balance), Is.EqualTo((id, price, 400 - price)));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("base:Beacon")]
        [TestCase("base:beacon ")]
        [TestCase("other:watch")]
        public void UnknownIdCannotBuyOrSilentlyWithdraw(string id)
        {
            var money = new BattleEconomy();
            var old = Apply(money, money.QuoteDeploy(Roster.Beacon.Id));
            Assert.That(BattleEconomy.TryGetPrice(id, out int price), Is.False);
            Assert.That(price, Is.Zero);
            Reject(money, money.QuoteDeploy(id), TradeIssue.UnknownDefender);
            var quote = money.QuoteDeploy(id, old);
            Assert.That((quote.Refund, quote.BalanceDelta, quote.BalanceAfter), Is.EqualTo((0, 0, 280)));
            Reject(money, quote, TradeIssue.UnknownDefender);
            Reject(money, money.QuoteWithdraw(null), TradeIssue.InvalidReceipt);
            Apply(money, money.QuoteWithdraw(old));
            Assert.That(money.Balance, Is.EqualTo(400));
        }

        [Test]
        public void IncomeFollowsCompletedTicksAcrossTheFirstTwoBoundaries()
        {
            var money = new BattleEconomy();
            Assert.That((BattleEconomy.InitialBalance, BattleEconomy.BalanceCap, BattleEconomy.IncomeInterval,
                BattleEconomy.IncomeAmount), Is.EqualTo((400, 2400, 30, 10)));
            money.Sync(Phase.Planning, 60);
            Assert.That((money.Balance, money.CompletedTicks, money.NextIncomeTick), Is.EqualTo((400, 0, 30L)));
            Apply(money, money.QuoteDeploy(Roster.Beacon.Id));
            foreach (var (tick, balance, next) in new[]
            {
                (0, 280, 30L), (29, 280, 30L), (30, 290, 60L),
                (31, 290, 60L), (59, 290, 60L), (60, 300, 90L)
            })
            {
                money.Sync(Phase.Running, tick);
                money.Sync(Phase.Running, tick);
                Assert.That((money.CompletedTicks, money.Balance, money.NextIncomeTick),
                    Is.EqualTo((tick, balance, next)), $"tick {tick}");
            }
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(4)]
        [TestCase(37)]
        [TestCase(248)]
        public void BatchesAndWaveDelaysUseTheSameAbsoluteClock(int batch)
        {
            var money = new BattleEconomy();
            // Twinwake clears wave one at 203 and waits 45 ticks. Both 210 and 240 pay.
            for (int tick = 0; tick < 203; tick += batch) money.Sync(Phase.Running, tick);
            money.Sync(Phase.Running, 203);
            Assert.That((money.Balance, money.NextIncomeTick), Is.EqualTo((460, 210L)));
            for (int tick = 203; tick < 248; tick += batch) money.Sync(Phase.Running, tick);
            money.Sync(Phase.Running, 248);
            money.Sync(Phase.Running, 29);
            money.Sync(Phase.Running, 248);
            Assert.That((money.CompletedTicks, money.Balance, money.NextIncomeTick), Is.EqualTo((248, 480, 270L)));
        }

        [Test]
        public void PausedAtTickThirtyCanReplaceAndWithdrawWithoutAdvancingIncome()
        {
            var money = new BattleEconomy();
            var beacon = Apply(money, money.QuoteDeploy(Roster.Beacon.Id));
            money.Sync(Phase.Running, 30);
            var swap = money.QuoteDeploy(Roster.Watch.Id, beacon);
            Assert.That((swap.OldPrice, swap.Refund, swap.NewPrice, swap.BalanceBefore, swap.BalanceDelta,
                swap.BalanceAfter), Is.EqualTo((120, 60, 140, 290, -80, 210)));
            // A paused host supplies no new completed ticks. Repeated previews cannot reserve funds.
            for (int i = 0; i < 50; i++)
            {
                money.Sync(Phase.Running, 30);
                Assert.That(money.QuoteWithdraw(beacon).Refund, Is.EqualTo(60));
            }
            Assert.That(money.Balance, Is.EqualTo(290));
            var watch = Apply(money, swap);
            Assert.That(watch.Paid, Is.EqualTo(140));
            var sale = money.QuoteWithdraw(watch);
            Assert.That((sale.OldPrice, sale.Refund, sale.NewPrice, sale.BalanceDelta), Is.EqualTo((140, 70, 0, 70)));
            Assert.That(Apply(money, sale), Is.Null);
            Assert.That((money.Balance, money.NextIncomeTick), Is.EqualTo((280, 60L)));
            Reject(money, sale, TradeIssue.StaleQuote);
            Reject(money, money.QuoteWithdraw(watch), TradeIssue.InvalidReceipt);
            money.Sync(Phase.Running, 60);
            Assert.That(money.Balance, Is.EqualTo(290));
        }

        [Test]
        public void PlanningSwapRefundsInFullAndOnlyItsNewReceiptIsRedeemable()
        {
            var money = new BattleEconomy();
            var beacon = Apply(money, money.QuoteDeploy(Roster.Beacon.Id));
            var swap = money.QuoteDeploy(Roster.Watch.Id, beacon);
            Assert.That((swap.Refund, swap.BalanceDelta, swap.BalanceAfter), Is.EqualTo((120, -20, 260)));
            var watch = Apply(money, swap);
            Reject(money, money.QuoteWithdraw(beacon), TradeIssue.InvalidReceipt);
            Assert.That(money.QuoteWithdraw(watch).Refund, Is.EqualTo(140));
            Apply(money, money.QuoteWithdraw(watch));
            Assert.That(money.Balance, Is.EqualTo(400));
        }

        [Test]
        public void StartingEvenAtTickZeroInvalidatesFullRefundAndSameIdNeverReapplies()
        {
            var money = new BattleEconomy();
            var guard = Apply(money, money.QuoteDeploy(Roster.Guard.Id));
            string same = new string(guard.DefenderId.ToCharArray());
            Reject(money, money.QuoteDeploy(same, guard), TradeIssue.SameDefender);
            var full = money.QuoteWithdraw(guard);
            money.Sync(Phase.Running, 0);
            money.Sync(Phase.Planning, 0);
            Reject(money, full, TradeIssue.StaleQuote);
            var repeat = money.QuoteDeploy(same, guard);
            Assert.That((repeat.OldPrice, repeat.NewPrice, repeat.Refund, repeat.BalanceDelta),
                Is.EqualTo((100, 100, 0, 0)));
            Reject(money, repeat, TradeIssue.SameDefender);
            Apply(money, money.QuoteWithdraw(guard));
            Assert.That(money.Balance, Is.EqualTo(350));
        }

        [Test]
        public void ReplacementShortByTenKeepsTheOldReceiptUntilExactlyAffordable()
        {
            var money = new BattleEconomy();
            var old = Apply(money, money.QuoteDeploy(Roster.Beacon.Id));
            Apply(money, money.QuoteDeploy(Roster.Beacon.Id));
            Apply(money, money.QuoteDeploy(Roster.Guard.Id));
            money.Sync(Phase.Running, 30);
            var shortByTen = money.QuoteDeploy(Roster.Watch.Id, old);
            Assert.That((shortByTen.Refund, shortByTen.NewPrice, shortByTen.Shortfall, shortByTen.BalanceDelta,
                shortByTen.BalanceAfter), Is.EqualTo((60, 140, 10, 0, 70)));
            Reject(money, shortByTen, TradeIssue.InsufficientFunds);
            money.Sync(Phase.Running, 60);
            Reject(money, shortByTen, TradeIssue.StaleQuote);
            var exact = money.QuoteDeploy(Roster.Watch.Id, old);
            Assert.That((exact.Shortfall, exact.BalanceDelta), Is.EqualTo((0, -80)));
            var watch = Apply(money, exact);
            Assert.That(money.Balance, Is.Zero);
            Reject(money, money.QuoteDeploy(Roster.Watch.Id, watch), TradeIssue.SameDefender);
            Reject(money, money.QuoteDeploy(Roster.Snare.Id), TradeIssue.InsufficientFunds);
            Apply(money, money.QuoteWithdraw(watch));
            Assert.That(money.Balance, Is.EqualTo(70));
        }

        [Test]
        public void CapIsAppliedAfterNetSettlementAndMissedPaymentsNeverAccumulate()
        {
            var money = new BattleEconomy();
            var old = Apply(money, money.QuoteDeploy(Roster.Beacon.Id));
            money.Sync(Phase.Running, 6419);
            Assert.That((money.Balance, money.NextIncomeTick), Is.EqualTo((2400, 6420L)));
            var swap = money.QuoteDeploy(Roster.Watch.Id, old);
            Assert.That((swap.Refund, swap.BalanceDelta, swap.BalanceAfter), Is.EqualTo((60, -80, 2320)));
            var watch = Apply(money, swap);
            money.Sync(Phase.Running, 6419);
            Assert.That(money.Balance, Is.EqualTo(2320));
            money.Sync(Phase.Running, 6420);
            Assert.That(money.Balance, Is.EqualTo(2330));
            money.Sync(Phase.Running, 6600);
            var sale = money.QuoteWithdraw(watch);
            Assert.That((sale.BalanceBefore, sale.Refund, sale.BalanceDelta, sale.BalanceAfter),
                Is.EqualTo((2390, 70, 10, 2400)));
            Apply(money, sale);
            Reject(money, money.QuoteWithdraw(watch), TradeIssue.InvalidReceipt);
            money.Sync(Phase.Running, int.MaxValue);
            Assert.That((money.Balance, money.NextIncomeTick), Is.EqualTo((2400, 2147483670L)));
        }

        [Test]
        public void ZeroCreditAtTheCapStillConsumesTheReceiptAndExpiresOtherOffers()
        {
            var money = new BattleEconomy();
            var guard = Apply(money, money.QuoteDeploy(Roster.Guard.Id));
            money.Sync(Phase.Running, 6300);
            var pending = money.QuoteDeploy(Roster.Snare.Id);
            var sale = money.QuoteWithdraw(guard);
            Assert.That((sale.Refund, sale.BalanceDelta, sale.BalanceAfter), Is.EqualTo((50, 0, 2400)));
            Apply(money, sale);
            Reject(money, sale, TradeIssue.StaleQuote);
            Reject(money, pending, TradeIssue.StaleQuote);
            Reject(money, money.QuoteWithdraw(guard), TradeIssue.InvalidReceipt);
            Apply(money, money.QuoteDeploy(Roster.Snare.Id));
            Assert.That(money.Balance, Is.EqualTo(2340));
        }

        [Test]
        public void FailedActionDoesNotDebitCreditOrIssueAUsableReceipt()
        {
            var money = new BattleEconomy();
            var old = Apply(money, money.QuoteDeploy(Roster.Guard.Id));
            var swap = money.QuoteDeploy(Roster.Snare.Id, old);
            DefenderReceipt rejected = null;
            var declined = money.Commit(swap, next => { rejected = next; return false; });
            Assert.That(declined, Is.EqualTo(TradeIssue.ActionFailed));
            Assert.That(rejected, Is.Not.Null);
            Reject(money, money.QuoteWithdraw(rejected), TradeIssue.InvalidReceipt);
            Assert.That(money.Commit(money.QuoteWithdraw(old), _ => false), Is.EqualTo(TradeIssue.ActionFailed));
            var buy = money.QuoteDeploy(Roster.Watch.Id);
            Assert.That(money.Commit(buy, _ => false), Is.EqualTo(TradeIssue.ActionFailed));
            Assert.That(money.Commit(buy, null), Is.EqualTo(TradeIssue.ActionFailed));
            Assert.That(money.Balance, Is.EqualTo(300));
            var snare = Apply(money, swap);
            Assert.That(money.Balance, Is.EqualTo(340));
            Reject(money, swap, TradeIssue.StaleQuote);
            Apply(money, money.QuoteWithdraw(snare));
            Assert.That(money.Balance, Is.EqualTo(400));
        }

        [Test]
        public void ReentrantWriteCannotChargeTwiceAndTheGuardIsReleasedOnException()
        {
            var money = new BattleEconomy();
            var quote = money.QuoteDeploy(Roster.Guard.Id);
            Assert.Throws<InvalidOperationException>(() => money.Commit(quote, _ =>
                money.Commit(quote, _ => true) == TradeIssue.None));
            Assert.That(money.Balance, Is.EqualTo(400));
            Apply(money, quote);
            Assert.That(money.Balance, Is.EqualTo(300));
        }

        [Test]
        public void DeathCancelsOnlyTheLostPurchaseAndNeverRefunds()
        {
            var money = new BattleEconomy();
            var first = Apply(money, money.QuoteDeploy(Roster.Guard.Id));
            var second = Apply(money, money.QuoteDeploy(Roster.Guard.Id));
            money.Sync(Phase.Running, 1);
            var pending = money.QuoteWithdraw(first);
            Assert.That(money.Forfeit(first));
            Assert.That(money.Forfeit(first), Is.False);
            Assert.That(money.Balance, Is.EqualTo(200));
            Reject(money, pending, TradeIssue.StaleQuote);
            Reject(money, money.QuoteWithdraw(first), TradeIssue.InvalidReceipt);
            Reject(money, money.QuoteDeploy(Roster.Snare.Id, first), TradeIssue.InvalidReceipt);
            Apply(money, money.QuoteWithdraw(second));
            Assert.That(money.Balance, Is.EqualTo(250));
        }

        [TestCase(Phase.Victory)]
        [TestCase(Phase.Defeat)]
        public void FinalTickPaysOnceThenClosesAllTradesUntilReset(Phase result)
        {
            var money = new BattleEconomy();
            var old = Apply(money, money.QuoteDeploy(Roster.Beacon.Id));
            money.Sync(Phase.Running, 29);
            var pending = money.QuoteWithdraw(old);
            money.Sync(result, 30);
            money.Sync(result, 60);
            money.Sync(Phase.Running, 90);
            Assert.That((money.CompletedTicks, money.Balance), Is.EqualTo((30, 290)));
            Reject(money, pending, TradeIssue.BattleEnded);
            Reject(money, money.QuoteWithdraw(old), TradeIssue.BattleEnded);
            Reject(money, money.QuoteDeploy(Roster.Watch.Id, old), TradeIssue.BattleEnded);
            Reject(money, money.QuoteDeploy(Roster.Watch.Id), TradeIssue.BattleEnded);
            money.Reset();
            Assert.That((money.CompletedTicks, money.Balance, money.NextIncomeTick), Is.EqualTo((0, 400, 30L)));
            Reject(money, pending, TradeIssue.StaleQuote);
            Reject(money, money.QuoteWithdraw(old), TradeIssue.InvalidReceipt);
            var fresh = Apply(money, money.QuoteDeploy(Roster.Beacon.Id));
            Assert.That(money.QuoteWithdraw(fresh).Refund, Is.EqualTo(120));
        }

        [Test]
        public void MatchingBalancesDoNotReviveQuotesAcrossTicksPurchasesResetsOrBattles()
        {
            var a = new BattleEconomy();
            var b = new BattleEconomy();
            var original = a.QuoteDeploy(Roster.Snare.Id);
            Reject(b, original, TradeIssue.StaleQuote);
            Reject(a, default, TradeIssue.StaleQuote);
            var receipt = Apply(a, original);
            var other = Apply(b, b.QuoteDeploy(Roster.Snare.Id));
            Reject(b, a.QuoteWithdraw(receipt), TradeIssue.StaleQuote);
            Reject(b, b.QuoteWithdraw(receipt), TradeIssue.InvalidReceipt);
            Assert.That(b.Forfeit(receipt), Is.False);
            Apply(a, a.QuoteWithdraw(receipt));
            Reject(a, original, TradeIssue.StaleQuote);
            a.Reset();
            Reject(a, original, TradeIssue.StaleQuote);
            a.Sync(Phase.Running, 0);
            var preview = a.QuoteDeploy(Roster.Guard.Id);
            a.Sync(Phase.Running, 1);
            Reject(a, preview, TradeIssue.StaleQuote);
            a.Sync(Phase.Running, 90);
            Assert.That((b.Balance, b.NextIncomeTick), Is.EqualTo((340, 30L)));
            Apply(b, b.QuoteWithdraw(other));
            Assert.That((a.Balance, b.Balance), Is.EqualTo((430, 400)));
        }
    }
}
