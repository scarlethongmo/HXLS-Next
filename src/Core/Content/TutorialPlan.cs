using System.Text.RegularExpressions;

namespace Hxls.Content
{
    public enum TutorialEditIssue { None, Unavailable, InvalidId, InvalidNote }

    // Only the author-selected anchors and literal notes belong to the map.
    public sealed class TutorialPlan
    {
        public const int MaxNoteLength = 32;
        public const int MinimumOpeningBalance = 120;

        public string EntryId { get; }
        public string CoreId { get; }
        public string PlatformSiteId { get; }
        public string GroundSiteId { get; }
        public string Briefing { get; }
        public string Beacon { get; }
        public string Guard { get; }
        public string Block { get; }
        public string Summary { get; }

        private TutorialPlan(string entryId, string coreId, string platformSiteId, string groundSiteId,
            string briefing, string beacon, string guard, string block, string summary)
        {
            EntryId = entryId;
            CoreId = coreId;
            PlatformSiteId = platformSiteId;
            GroundSiteId = groundSiteId;
            Briefing = briefing;
            Beacon = beacon;
            Guard = guard;
            Block = block;
            Summary = summary;
        }

        private static bool ValidId(string id) =>
            id == null || Regex.IsMatch(id, @"\A[a-z][a-z0-9_-]{0,31}\z");

        private static bool ValidNote(string text)
        {
            if (text == null) return false;
            int count = 0;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                // Json.NET can replace an escaped lone surrogate with U+FFFD.
                if (++count > MaxNoteLength || char.IsControl(c) || c == '\u2028' || c == '\u2029' ||
                    c == '\ufffd' || char.IsLowSurrogate(c)) return false;
                if (char.IsHighSurrogate(c) && (++i == text.Length || !char.IsLowSurrogate(text[i]))) return false;
            }
            return true;
        }

        internal static TutorialEditIssue TryCreate(string entryId, string coreId,
            string platformSiteId, string groundSiteId, string briefing, string beacon,
            string guard, string block, string summary, out TutorialPlan plan, out string invalidField)
        {
            plan = null;
            invalidField = !ValidId(entryId) ? "tutorial.entry" :
                !ValidId(coreId) ? "tutorial.core" :
                !ValidId(platformSiteId) ? "tutorial.platform" :
                !ValidId(groundSiteId) ? "tutorial.ground" : null;
            if (invalidField != null) return TutorialEditIssue.InvalidId;
            invalidField = !ValidNote(briefing) ? "tutorial.briefing" :
                !ValidNote(beacon) ? "tutorial.beacon" :
                !ValidNote(guard) ? "tutorial.guard" :
                !ValidNote(block) ? "tutorial.block" :
                !ValidNote(summary) ? "tutorial.summary" : null;
            if (invalidField != null) return TutorialEditIssue.InvalidNote;
            plan = new TutorialPlan(entryId, coreId, platformSiteId, groundSiteId, briefing, beacon, guard, block, summary);
            return TutorialEditIssue.None;
        }

        internal bool SameAs(TutorialPlan other) => other != null &&
            EntryId == other.EntryId && CoreId == other.CoreId &&
            PlatformSiteId == other.PlatformSiteId && GroundSiteId == other.GroundSiteId &&
            Briefing == other.Briefing && Beacon == other.Beacon && Guard == other.Guard &&
            Block == other.Block && Summary == other.Summary;

        // Compare roles in the two authored snapshots, never array indices or suggested sites.
        // Preserve imported errors until an edit removes the object or would silently bind it.
        internal TutorialPlan AfterEdit(StageDraft before, StageDraft after)
        {
            string Point(string id, PointKind role)
            {
                var old = before.PointRole(id);
                var next = after.PointRole(id);
                return old != next && (next == null || old == role || next == role) ? null : id;
            }
            string Site(string id, SiteKind role)
            {
                var old = before.SiteRole(id);
                var next = after.SiteRole(id);
                return old != next && (next == null || old == role || next == role) ? null : id;
            }
            string entry = Point(EntryId, PointKind.Entrance), core = Point(CoreId, PointKind.Core);
            string platform = Site(PlatformSiteId, SiteKind.Platform), ground = Site(GroundSiteId, SiteKind.Ground);
            if (entry == EntryId && core == CoreId && platform == PlatformSiteId && ground == GroundSiteId)
                return this;
            return new TutorialPlan(entry, core, platform, ground, Briefing, Beacon, Guard, Block, Summary);
        }
    }
}
