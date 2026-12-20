using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Hxls.Content
{
    public enum DraftProblemCode
    {
        GridTooShort, MissingEntrance, MissingCore, DeadEnd, Unreachable, Cycle,
        TooManyRoutes, NoSite, UnknownReference, UnknownEnemy, EnemyRouteMismatch,
        InvalidPattern, InvalidGroup, InvalidJson, UnsupportedVersion, InvalidData, UnknownDefender,
        TutorialEntry, TutorialCore, TutorialPlatform, TutorialGround, TutorialEntryUnused, TutorialGroundUnused,
        TutorialBeaconUnavailable, TutorialGuardUnavailable, TutorialBalance, TriggerSite,
        MissingPack, PackVersionMismatch, PackDigestMismatch
    }

    // Object ids refer to the inspected snapshot. An unresolved id is only a ReferenceId.
    public sealed class DraftProblem
    {
        public DraftProblemCode Code { get; }
        public string PointId { get; }
        public string SiteId { get; }
        public string RoadId { get; }
        public string RouteId { get; }
        public string FieldPath { get; }
        public string ReferenceId { get; }
        public int ExpectedPackVersion { get; }
        public int WaveIndex { get; }
        public int GroupIndex { get; }

        internal DraftProblem(DraftProblemCode code, string pointId = null, string roadId = null,
            string routeId = null, string fieldPath = null, string referenceId = null,
            int waveIndex = -1, int groupIndex = -1, string siteId = null, int expectedPackVersion = 0)
        {
            Code = code;
            PointId = pointId;
            SiteId = siteId;
            RoadId = roadId;
            RouteId = routeId;
            FieldPath = fieldPath;
            ReferenceId = referenceId;
            ExpectedPackVersion = expectedPackVersion;
            WaveIndex = waveIndex;
            GroupIndex = groupIndex;
        }

        internal static InvalidDataException Invalid(string fieldPath, string message) =>
            new DraftProblem(DraftProblemCode.InvalidData, fieldPath: fieldPath).Error(message);

        internal static DraftProblem From(Exception error) => error.Data[typeof(DraftProblem)] as DraftProblem;

        // Preserve the exception type and message used by Parse and existing callers.
        internal InvalidDataException Error(string message) =>
            new InvalidDataException(message) { Data = { [typeof(DraftProblem)] = this } };
    }

    public readonly struct RouteUse
    {
        public int WaveIndex { get; }
        public int GroupIndex { get; }

        internal RouteUse(int waveIndex, int groupIndex)
        {
            WaveIndex = waveIndex;
            GroupIndex = groupIndex;
        }
    }

    public static class DraftDiagnostics
    {
        public static IReadOnlyList<DraftProblem> Inspect(StageDraft draft)
        {
            if (draft == null) throw new ArgumentNullException(nameof(draft));
            var layout = LayoutProblems(draft);
            if (draft.Tutorial == null && draft.Triggers.Count == 0) return layout;

            var problems = new List<DraftProblem>(layout);
            if (draft.Tutorial != null) InspectTutorial(draft, problems);
            for (int i = 0; i < draft.Triggers.Count; i++)
            {
                var rule = draft.Triggers[i];
                if (rule.SiteId == null) continue;
                var role = draft.SiteRole(rule.SiteId);
                if (role.HasValue && (rule.Event != TriggerEvent.Blocked || role == SiteKind.Ground)) continue;
                problems.Add(new DraftProblem(DraftProblemCode.TriggerSite, fieldPath: $"triggers[{i}].site",
                    siteId: role.HasValue ? rule.SiteId : null, referenceId: role.HasValue ? null : rule.SiteId));
            }
            return problems.AsReadOnly();
        }

        private static IReadOnlyList<DraftProblem> LayoutProblems(StageDraft draft)
        {
            if (draft.LayoutReady) return Array.Empty<DraftProblem>();
            if (draft.Sketch != null) return draft.Sketch.Problems;
            return Array.AsReadOnly(new[] { draft.IsGrid
                ? new DraftProblem(DraftProblemCode.GridTooShort, fieldPath: "route")
                : new DraftProblem(DraftProblemCode.NoSite, fieldPath: "sites") });
        }

        private static void InspectTutorial(StageDraft draft, List<DraftProblem> problems)
        {
            var plan = draft.Tutorial;
            var network = draft.Network ?? draft.Sketch?.Preview;
            // Bind against authored objects only. Usage needs a compiled network.
            bool Point(string id, PointKind role, DraftProblemCode code, string path)
            {
                var actual = draft.PointRole(id);
                if (actual == role) return true;
                problems.Add(new DraftProblem(code, fieldPath: path,
                    pointId: actual.HasValue ? id : null, referenceId: actual.HasValue ? null : id));
                return false;
            }
            bool Site(string id, SiteKind role, DraftProblemCode code, string path)
            {
                var actual = draft.SiteRole(id);
                if (actual == role) return true;
                problems.Add(new DraftProblem(code, fieldPath: path,
                    siteId: actual.HasValue ? id : null, referenceId: actual.HasValue ? null : id));
                return false;
            }

            if (Point(plan.EntryId, PointKind.Entrance, DraftProblemCode.TutorialEntry, "tutorial.entry") &&
                network != null && !network.Waves[0].Groups.Any(g =>
                    network.Points[network.Routes[g.Route].Nodes[0]].Id == plan.EntryId))
                problems.Add(new DraftProblem(DraftProblemCode.TutorialEntryUnused,
                    pointId: plan.EntryId, fieldPath: "tutorial.entry"));

            Point(plan.CoreId, PointKind.Core, DraftProblemCode.TutorialCore, "tutorial.core");
            Site(plan.PlatformSiteId, SiteKind.Platform, DraftProblemCode.TutorialPlatform, "tutorial.platform");
            if (Site(plan.GroundSiteId, SiteKind.Ground, DraftProblemCode.TutorialGround, "tutorial.ground") &&
                network != null && !network.Waves.SelectMany(w => w.Groups).Select(g => g.Route).Distinct()
                    .Any(r => !network.Routes[r].IsAir &&
                        network.StopsOn(r).Any(stop => network.Sites[stop.Site].Id == plan.GroundSiteId)))
                problems.Add(new DraftProblem(DraftProblemCode.TutorialGroundUnused,
                    siteId: plan.GroundSiteId, fieldPath: "tutorial.ground"));

            if (!draft.Rules.Allows("base:beacon"))
                problems.Add(new DraftProblem(DraftProblemCode.TutorialBeaconUnavailable,
                    fieldPath: "rules.defenders", referenceId: "base:beacon"));
            if (!draft.Rules.Allows("base:guard"))
                problems.Add(new DraftProblem(DraftProblemCode.TutorialGuardUnavailable,
                    fieldPath: "rules.defenders", referenceId: "base:guard"));
            if (draft.Rules.InitialBalance < TutorialPlan.MinimumOpeningBalance)
                problems.Add(new DraftProblem(DraftProblemCode.TutorialBalance, fieldPath: "rules.initialBalance"));
        }

        public static IReadOnlyList<RouteUse> RouteUses(StageDraft draft, string routeId)
        {
            if (draft == null) throw new ArgumentNullException(nameof(draft));
            var plan = draft.Plan;
            if (plan == null) return Array.Empty<RouteUse>();
            var uses = new List<RouteUse>();
            for (int w = 0; w < plan.Waves.Count; w++)
            {
                var groups = plan.Waves[w].Groups;
                for (int g = 0; g < groups.Count; g++)
                    if (plan.Routes[groups[g].Route].Id == routeId) uses.Add(new RouteUse(w, g));
            }
            return uses.AsReadOnly();
        }
    }
}
