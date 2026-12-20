using System;
using System.Collections.Generic;
using System.Linq;

namespace Hxls.Content
{
    public enum StageRuleIssue
    {
        None, Unavailable, InvalidBalance, EmptyRoster, UnknownDefender, DuplicateDefender
    }

    // Installing packs must never expand a map's implicit roster.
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
            out StageRules rules, out int invalidIndex, UnitCatalog catalog = null)
        {
            rules = null;
            invalidIndex = -1;
            if (balance < 0 || balance > MaxInitialBalance) return StageRuleIssue.InvalidBalance;
            if (ids == null) return StageRuleIssue.EmptyRoster;
            catalog ??= UnitCatalog.BuiltIn;
            var selected = new HashSet<string>(StringComparer.Ordinal);
            foreach (var id in ids)
            {
                invalidIndex = selected.Count;
                if (!catalog.TryGetDefender(id, out _)) return StageRuleIssue.UnknownDefender;
                if (!selected.Add(id)) return StageRuleIssue.DuplicateDefender;
            }
            invalidIndex = -1;
            if (selected.Count == 0) return StageRuleIssue.EmptyRoster;
            rules = balance == Default.InitialBalance && selected.SetEquals(Default.DefenderIds)
                ? Default : new StageRules(balance, catalog.Defenders.Select(d => d.Id).Where(selected.Contains).ToArray());
            return StageRuleIssue.None;
        }
    }
}
