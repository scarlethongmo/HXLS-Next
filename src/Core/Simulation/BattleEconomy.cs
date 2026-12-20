using System;
using System.Collections.Generic;
using Hxls.Content;

namespace Hxls.Simulation
{
    public enum TradeIssue
    {
        None, BattleEnded, UnknownDefender, InvalidReceipt, SameDefender, InsufficientFunds,
        StaleQuote, ActionFailed
    }

    // One purchase, even when several defenders share the same definition.
    public sealed class DefenderReceipt
    {
        public string DefenderId { get; }
        internal int RunningRefund => Paid / 2;
        // Full price paid for this instance. Any refund on the previous one is separate.
        public int Paid { get; }

        internal DefenderReceipt(string defenderId, int paid)
        {
            DefenderId = defenderId;
            Paid = paid;
        }
    }

    public readonly struct TradeQuote
    {
        internal readonly BattleEconomy Owner;
        internal readonly long Revision;
        private readonly TradeIssue issue;
        public readonly DefenderReceipt Previous;
        public readonly string NewDefenderId;
        public readonly int NewPrice, Refund, BalanceBefore, BalanceAfter;
        public int OldPrice => Previous?.Paid ?? 0;
        public TradeIssue Issue => Owner == null ? TradeIssue.StaleQuote : issue;
        public int Shortfall => Issue == TradeIssue.InsufficientFunds ? NewPrice - Refund - BalanceBefore : 0;
        // Positive credits, negative debits. At the cap a nominal refund can yield zero credit.
        public int BalanceDelta => BalanceAfter - BalanceBefore;

        internal TradeQuote(BattleEconomy owner, long revision, DefenderReceipt previous, string newId,
            int price, int refund, TradeIssue issue)
        {
            Owner = owner;
            Revision = revision;
            Previous = previous;
            NewDefenderId = newId;
            NewPrice = price;
            Refund = refund;
            this.issue = issue;
            BalanceBefore = owner.Balance;
            BalanceAfter = issue == TradeIssue.None
                ? Math.Min(BattleEconomy.BalanceCap, BalanceBefore + refund - price)
                : BalanceBefore;
        }
    }

    // Owned by one Battle. Only money and outstanding receipts live here, never sites or combat state.
    public sealed class BattleEconomy
    {
        public const int InitialBalance = 400, BalanceCap = StageRules.MaxInitialBalance;
        public const int IncomeInterval = Battle.TickRate, IncomeAmount = 10;
        public int Balance { get; private set; }
        public int CompletedTicks { get; private set; }
        public long NextIncomeTick => (CompletedTicks / IncomeInterval + 1L) * IncomeInterval;

        private readonly int startingBalance;
        private readonly UnitCatalog catalog;

        public BattleEconomy() : this(StageRules.Default, UnitCatalog.BuiltIn) { }

        internal BattleEconomy(StageRules rules, UnitCatalog catalog)
        {
            this.catalog = catalog;
            Balance = startingBalance = rules.InitialBalance;
        }

        private readonly HashSet<DefenderReceipt> receipts = new HashSet<DefenderReceipt>();
        private Phase phase = Phase.Planning;
        private bool Ended => phase == Phase.Victory || phase == Phase.Defeat;
        private long revision;
        private bool applying;

        public static bool TryGetPrice(string defenderId, out int price) =>
            TryGetPrice(UnitCatalog.BuiltIn, defenderId, out price);

        private static bool TryGetPrice(UnitCatalog catalog, string defenderId, out int price)
        {
            bool known = catalog.TryGetDefender(defenderId, out var definition);
            price = definition?.Price ?? 0;
            return known;
        }

        // Sync(State, Tick) at Start and after completed steps, including wave delays and the final step.
        // Pausing leaves Tick unchanged. A batch pays only for newly crossed boundaries, even at the cap.
        public void Sync(Phase state, int completedTicks)
        {
            EnsureIdle();
            if (Ended || state == Phase.Planning || completedTicks < CompletedTicks) return;
            if (state == phase && completedTicks == CompletedTicks) return;
            if (state != Phase.Running && state != Phase.Victory && state != Phase.Defeat)
                throw new ArgumentOutOfRangeException(nameof(state));

            int periods = completedTicks / IncomeInterval - CompletedTicks / IncomeInterval;
            Balance = (int)Math.Min(BalanceCap, Balance + (long)periods * IncomeAmount);
            CompletedTicks = completedTicks;
            phase = state;
            revision++;
        }

        public void Reset()
        {
            EnsureIdle();
            receipts.Clear();
            Balance = startingBalance;
            CompletedTicks = 0;
            phase = Phase.Planning;
            revision++;
        }

        // Pass the actual receipt at the site. Only an empty site has no current receipt.
        public TradeQuote QuoteDeploy(string defenderId, DefenderReceipt current = null) =>
            Quote(current, defenderId, false);

        public TradeQuote QuoteWithdraw(DefenderReceipt current) => Quote(current, null, true);

        private TradeQuote Quote(DefenderReceipt current, string newId, bool withdraw)
        {
            bool known = TryGetPrice(catalog, newId, out int price);
            var issue = TradeIssue.None;
            int refund = 0;
            if (Ended) issue = TradeIssue.BattleEnded;
            else if (!withdraw && !known) issue = TradeIssue.UnknownDefender;
            else if ((withdraw || current != null) && !receipts.Contains(current)) issue = TradeIssue.InvalidReceipt;
            else if (current?.DefenderId == newId) issue = TradeIssue.SameDefender;
            else
            {
                if (current != null) refund = phase == Phase.Planning ? current.Paid : current.RunningRefund;
                if (Balance + refund < price) issue = TradeIssue.InsufficientFunds;
            }
            return new TradeQuote(this, revision, current, newId, price, refund, issue);
        }

        // The synchronous action installs the new receipt (null for withdrawal) or returns false
        // without changing the deployment. Never call back into economy writes during this action.
        public TradeIssue Commit(TradeQuote quote, Func<DefenderReceipt, bool> tryApply)
        {
            EnsureIdle();
            if (Ended) return TradeIssue.BattleEnded;
            if (quote.Owner != this || quote.Revision != revision) return TradeIssue.StaleQuote;
            if (quote.Issue != TradeIssue.None) return quote.Issue;
            if (tryApply == null) return TradeIssue.ActionFailed;

            var next = quote.NewDefenderId == null ? null : new DefenderReceipt(quote.NewDefenderId, quote.NewPrice);
            applying = true;
            try
            {
                if (!tryApply(next)) return TradeIssue.ActionFailed;
            }
            finally { applying = false; }

            if (quote.Previous != null) receipts.Remove(quote.Previous);
            if (next != null) receipts.Add(next);
            Balance = quote.BalanceAfter;
            revision++;
            return TradeIssue.None;
        }

        // On death Battle discards the receipt without giving the player any money.
        public bool Forfeit(DefenderReceipt receipt)
        {
            EnsureIdle();
            if (!receipts.Remove(receipt)) return false;
            revision++;
            return true;
        }

        private void EnsureIdle()
        {
            if (applying) throw new InvalidOperationException("Cannot change the economy during a trade.");
        }
    }
}
