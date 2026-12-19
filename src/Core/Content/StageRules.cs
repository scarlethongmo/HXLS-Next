using System;
using System.Collections.Generic;
using System.Linq;

namespace Hxls.Content
{
    public enum StageRuleIssue
    {
        None, Unavailable, InvalidBalance, EmptyRoster, UnknownDefender, DuplicateDefender
    }

    // Only ids belong to the map. Combat definitions and prices live in Simulation.
    public sealed class StageRules
    {
        public const int MaxInitialBalance = 2400;
        public static StageRules Default { get; } = new StageRules(400,
            new[] { "base:snare", "base:guard", "base:beacon", "base:watch" });

        public int InitialBalance { get; }
        public IReadOnlyList<string> DefenderIds { get; }
        public bool IsDefault => this == Default;
        public bool Allows(string defenderId) => DefenderIds.Contains(defenderId);

        private StageRules(int initialBalance, string[] ids)
        {
            InitialBalance = initialBalance;
            DefenderIds = Array.AsReadOnly(ids);
        }

        internal static StageRuleIssue TryCreate(int balance, IEnumerable<string> ids,
            out StageRules rules, out int invalidIndex)
        {
            rules = null;
            invalidIndex = -1;
            if (balance < 0 || balance > MaxInitialBalance) return StageRuleIssue.InvalidBalance;
            if (ids == null) return StageRuleIssue.EmptyRoster;
            var selected = new HashSet<string>(StringComparer.Ordinal);
            foreach (var id in ids)
            {
                invalidIndex = selected.Count;
                if (!Default.Allows(id)) return StageRuleIssue.UnknownDefender;
                if (!selected.Add(id)) return StageRuleIssue.DuplicateDefender;
            }
            invalidIndex = -1;
            if (selected.Count == 0) return StageRuleIssue.EmptyRoster;
            rules = balance == Default.InitialBalance && selected.Count == Default.DefenderIds.Count
                ? Default : new StageRules(balance, Default.DefenderIds.Where(selected.Contains).ToArray());
            return StageRuleIssue.None;
        }
    }
}
