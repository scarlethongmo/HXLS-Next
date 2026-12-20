using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Hxls.Content
{
    public enum TriggerEvent { Started, Deployed, Hit, Blocked, Income, Spawned }

    // Author input is validated as a complete ordered list before it enters a draft.
    public sealed class TriggerRule
    {
        public const int MaxRules = 16, MaxTextLength = 64;
        public string Id { get; }
        public TriggerEvent Event { get; }
        public string SiteId { get; }
        public string Text { get; }
        public bool Pause { get; }
        public bool Highlight { get; }

        public TriggerRule(string id, TriggerEvent kind, string siteId, string text, bool pause, bool highlight)
        {
            Id = id;
            Event = kind;
            SiteId = siteId;
            Text = text;
            Pause = pause;
            Highlight = highlight;
        }

        internal bool SameAs(TriggerRule other) => Id == other.Id && Event == other.Event &&
            SiteId == other.SiteId && Text == other.Text && Pause == other.Pause && Highlight == other.Highlight;

        private static bool ValidId(string id) =>
            id != null && Regex.IsMatch(id, @"\A[a-z][a-z0-9_-]{0,31}\z");

        private static bool ValidText(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            int count = 0;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                // Json.NET replaces escaped lone surrogates with U+FFFD.
                if (++count > MaxTextLength || char.IsControl(c) || c == '\ufffd' || char.IsLowSurrogate(c))
                    return false;
                if (char.IsHighSurrogate(c) && (++i == text.Length || !char.IsLowSurrogate(text[i]))) return false;
            }
            return true;
        }

        internal static bool TrySnapshot(IEnumerable<TriggerRule> rules,
            out IReadOnlyList<TriggerRule> snapshot, out string invalidField)
        {
            snapshot = null;
            invalidField = "triggers";
            if (rules == null) return false;
            var list = new List<TriggerRule>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var rule in rules)
            {
                if (list.Count == MaxRules) return false;
                string path = $"triggers[{list.Count}]";
                if (rule == null) { invalidField = path; return false; }
                bool canFilter = rule.Event == TriggerEvent.Deployed || rule.Event == TriggerEvent.Hit ||
                    rule.Event == TriggerEvent.Blocked;
                string field = !ValidId(rule.Id) || !ids.Add(rule.Id) ? "id" :
                    !Enum.IsDefined(typeof(TriggerEvent), rule.Event) ? "event" :
                    rule.SiteId != null && (!canFilter || !ValidId(rule.SiteId)) ? "site" :
                    !ValidText(rule.Text) ? "text" :
                    rule.Highlight && rule.SiteId == null ? "highlight" : null;
                if (field != null) { invalidField = path + "." + field; return false; }
                list.Add(rule);
            }
            snapshot = list.AsReadOnly();
            invalidField = null;
            return true;
        }
    }
}
