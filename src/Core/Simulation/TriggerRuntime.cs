using System;
using System.Collections.Generic;
using Hxls.Content;

namespace Hxls.Simulation
{
    // One immutable occurrence, not the reusable rule id. A delayed click cannot
    // acknowledge the next notice, a different match or a new run of the map.
    public sealed class TriggerNotice
    {
        public TriggerRule Rule { get; }
        public BattleFact Fact { get; }

        internal TriggerNotice(TriggerRule rule, BattleFact fact)
        {
            Rule = rule;
            Fact = fact;
        }
    }

    public sealed partial class Battle
    {
        // At most one occurrence per authored rule. Retain the ordered matches
        // for inspection, not a log of every combat event.
        private List<TriggerNotice> notices;
        private IReadOnlyList<TriggerNotice> matches;
        private bool[] fired;
        private int confirmed, holds;

        public IReadOnlyList<TriggerNotice> TriggerHistory => matches ?? Array.Empty<TriggerNotice>();
        public int PendingTriggerCount => TriggerHistory.Count - confirmed;
        public TriggerNotice PendingTrigger => PendingTriggerCount > 0 ? notices[confirmed] : null;
        public bool TriggerPaused => holds > 0;

        partial void OnFactCommitted(BattleFact fact)
        {
            if (Map.Triggers.Count == 0 || Tutorial != null) return;
            if (fact.Kind == BattleFactKind.Reset)
            {
                notices = null;
                matches = null;
                fired = null;
                confirmed = holds = 0;
                return;
            }
            // Victory and defeat win the entire batch, including any hits
            // and income that would otherwise freeze the final step.
            if (State == Phase.Victory || State == Phase.Defeat)
            {
                confirmed = TriggerHistory.Count;
                holds = 0;
                return;
            }
            if (TriggerHistory.Count == Map.Triggers.Count) return;
            TriggerEvent kind;
            switch (fact.Kind)
            {
                case BattleFactKind.Started: kind = TriggerEvent.Started; break;
                case BattleFactKind.Deployed: kind = TriggerEvent.Deployed; break;
                case BattleFactKind.Hit: kind = TriggerEvent.Hit; break;
                case BattleFactKind.Blocked: kind = TriggerEvent.Blocked; break;
                case BattleFactKind.Income: kind = TriggerEvent.Income; break;
                case BattleFactKind.Spawned: kind = TriggerEvent.Spawned; break;
                default: return;
            }
            for (int i = 0; i < Map.Triggers.Count; i++)
            {
                var rule = Map.Triggers[i];
                if (rule.Event != kind || (rule.SiteId != null && rule.SiteId != fact.SiteId) || fired?[i] == true)
                    continue;
                if (notices == null)
                {
                    notices = new List<TriggerNotice>(Map.Triggers.Count);
                    matches = notices.AsReadOnly();
                    fired = new bool[Map.Triggers.Count];
                }
                fired[i] = true;
                notices.Add(new TriggerNotice(rule, fact));
                if (rule.Pause) holds++;
            }
        }

        internal PlayerActionIssue ConfirmTrigger(PlayerActions source, TriggerNotice expected)
        {
            var issue = CheckAction(source);
            if (issue != PlayerActionIssue.None) return issue;
            if (expected == null || PendingTrigger != expected) return PlayerActionIssue.WrongTarget;
            if (expected.Rule.Pause) holds--;
            confirmed++;
            return PlayerActionIssue.None;
        }
    }
}
