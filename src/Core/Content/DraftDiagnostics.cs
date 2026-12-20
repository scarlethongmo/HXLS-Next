using System;
using System.Collections.Generic;
using System.IO;

namespace Hxls.Content
{
    public enum DraftProblemCode
    {
        GridTooShort, MissingEntrance, MissingCore, DeadEnd, Unreachable, Cycle,
        TooManyRoutes, NoSite, UnknownReference, UnknownEnemy, EnemyRouteMismatch,
        InvalidPattern, InvalidGroup, InvalidJson, UnsupportedVersion, InvalidData, UnknownDefender
    }

    // Object ids refer to the inspected snapshot. An unresolved id is only a ReferenceId.
    public sealed class DraftProblem
    {
        public DraftProblemCode Code { get; }
        public string PointId { get; }
        public string RoadId { get; }
        public string RouteId { get; }
        public string FieldPath { get; }
        public string ReferenceId { get; }
        public int WaveIndex { get; }
        public int GroupIndex { get; }

        internal DraftProblem(DraftProblemCode code, string pointId = null, string roadId = null,
            string routeId = null, string fieldPath = null, string referenceId = null,
            int waveIndex = -1, int groupIndex = -1)
        {
            Code = code;
            PointId = pointId;
            RoadId = roadId;
            RouteId = routeId;
            FieldPath = fieldPath;
            ReferenceId = referenceId;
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
            if (draft.IsPlayable) return Array.Empty<DraftProblem>();
            if (draft.Sketch != null) return draft.Sketch.Problems;
            return Array.AsReadOnly(new[] { draft.IsGrid
                ? new DraftProblem(DraftProblemCode.GridTooShort, fieldPath: "route")
                : new DraftProblem(DraftProblemCode.NoSite, fieldPath: "sites") });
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
