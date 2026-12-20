using System;
using System.Collections.Generic;
using System.Linq;

namespace Hxls.Content
{
    public enum PointKind { Waypoint, Entrance, Core }
    public enum SketchIssue { None, MissingEntrance, MissingCore, Unreachable, DeadEnd, Cycle, TooManyRoutes, NoSite }

    // Omitted sites request recommendations. An explicit empty list is a manual draft.
    // Preview generation never writes inferred paths, sites or groups into the document.
    public sealed class RoadSketch
    {
        internal static readonly RoadSketch Empty = new RoadSketch(Array.Empty<Waypoint>(), Array.Empty<Road>(),
            Array.Empty<int>(), -1, 0, 0);

        public IReadOnlyList<Waypoint> Points { get; }
        public IReadOnlyList<Road> Roads { get; }
        public IReadOnlyList<int> Entrances { get; }
        public int Core { get; }
        public bool AutomaticSites { get; }
        public IReadOnlyList<DeploymentSite> Sites { get; }
        internal IReadOnlyList<DraftProblem> Problems { get; }
        public SketchIssue Issue { get; }
        public int ProblemPoint { get; }
        public RoadNetwork Preview { get; }
        public RoadPlan Plan { get; }
        public bool AutomaticPlan => Plan?.IsCustom != true;

        public bool IsPlatform(int point)
        {
            for (int i = 0; i < Sites.Count; i++)
                if (Sites[i].Point == point && Sites[i].Kind == SiteKind.Platform) return true;
            return false;
        }

        // Index references, ids and map bounds are checked at input (RoadJson or DraftEditor).
        internal static RouteIssue Create(List<Waypoint> points, List<Road> roads, List<int> entrances,
            int core, int width, int height, out RoadSketch sketch, List<DeploymentSite> sites = null, RoadPlan plan = null)
        {
            sketch = null;
            if (points.Count > RoadNetwork.MaxPoints || roads.Count > RoadNetwork.MaxRoads ||
                entrances.Count > RoadNetwork.MaxRoutes) return RouteIssue.NoSpace;
            if (entrances.Contains(core) || entrances.Distinct().Count() != entrances.Count)
                return RouteIssue.Repeated;
            if (roads.Any(r => r.From == r.To) ||
                roads.Select(r => (r.From, r.To)).Distinct().Count() != roads.Count) return RouteIssue.Repeated;
            if (roads.Any(r => r.From == core || entrances.Contains(r.To))) return RouteIssue.Direction;
            var issue = RoadNetwork.CheckLayout(points, roads, (IReadOnlyList<DeploymentSite>)sites ?? Array.Empty<DeploymentSite>(),
                i => i == core || entrances.Contains(i));
            if (issue != RouteIssue.None) return issue;
            sketch = new RoadSketch(points.AsReadOnly(), roads.AsReadOnly(), entrances.AsReadOnly(), core, width, height,
                sites?.AsReadOnly(), plan);
            return RouteIssue.None;
        }

        private RoadSketch(IReadOnlyList<Waypoint> points, IReadOnlyList<Road> roads, IReadOnlyList<int> entrances,
            int core, int width, int height, IReadOnlyList<DeploymentSite> sites = null, RoadPlan plan = null)
        {
            AutomaticSites = sites == null;
            Sites = sites ?? Array.Empty<DeploymentSite>();
            Points = points;
            Roads = roads;
            Entrances = entrances;
            Core = core;
            var problems = new List<DraftProblem>();
            Issue = Compile(width, height, ref plan, out var preview, out int problem, problems);
            Problems = problems.AsReadOnly();
            Plan = plan;
            ProblemPoint = problem;
            Preview = preview;
        }

        internal RoadSketch WithPlan(RoadPlan plan, int width, int height) =>
            new RoadSketch(Points, Roads, Entrances, Core, width, height, AutomaticSites ? null : Sites, plan);

        // Updating an existing manual site cannot change reachability, routes,
        // group timing or whether the sketch has at least one authored site.
        internal RoadSketch(RoadSketch source, IReadOnlyList<DeploymentSite> sites)
        {
            Points = source.Points;
            Roads = source.Roads;
            Entrances = source.Entrances;
            Core = source.Core;
            AutomaticSites = false;
            Sites = sites;
            Problems = source.Problems;
            Issue = source.Issue;
            ProblemPoint = source.ProblemPoint;
            Plan = source.Plan;
            Preview = source.Preview?.WithSiteValues(sites);
        }

        private SketchIssue Compile(int width, int height, ref RoadPlan plan, out RoadNetwork preview, out int problem,
            List<DraftProblem> problems)
        {
            preview = null;
            problem = -1;
            if (Entrances.Count == 0) problems.Add(new DraftProblem(DraftProblemCode.MissingEntrance));
            if (Core < 0) problems.Add(new DraftProblem(DraftProblemCode.MissingCore));
            if (problems.Count > 0) return Entrances.Count == 0 ? SketchIssue.MissingEntrance : SketchIssue.MissingCore;

            // A flight connects its own entrance directly to the core without
            // creating any walkable links or making a broken ground branch valid.
            var flightEntries = plan?.Routes.Where(r => r.IsAir).Select(r => r.Nodes[0]).ToArray()
                ?? Array.Empty<int>();
            // Every non-platform point must lie on an entrance-to-core path. Check
            // every component before enumerating paths, even disconnected cycles.
            var outgoing = new List<int>[Points.Count];
            var incoming = new int[Points.Count];
            for (int i = 0; i < Points.Count; i++) outgoing[i] = new List<int>();
            for (int i = 0; i < Roads.Count; i++)
            {
                outgoing[Roads[i].From].Add(i);
                incoming[Roads[i].To]++;
            }
            // Placing a separate takeoff point must not discard the suggested
            // ground groups. Keep them available while that entry awaits a flight,
            // but still require every entry to be connected before playtesting.
            var pending = new List<int>();
            var issue = SketchIssue.None;
            for (int i = 0; i < Points.Count; i++)
            {
                if (i == Core || outgoing[i].Count != 0 || IsPlatform(i) || flightEntries.Contains(i)) continue;
                if (plan == null && Roads.Count > 0 && Entrances.Contains(i))
                {
                    pending.Add(i);
                    continue;
                }
                if (problem < 0) problem = i;
                issue = SketchIssue.DeadEnd;
                problems.Add(new DraftProblem(DraftProblemCode.DeadEnd, Points[i].Id));
            }
            for (int i = 0; i < Points.Count; i++)
            {
                if (incoming[i] != 0 || Entrances.Contains(i) || IsPlatform(i)) continue;
                // Isolated waypoints already appear as dead ends. A disconnected core
                // is secondary to a broken ground path, or served directly by air.
                if (i == Core && (flightEntries.Length > 0 || issue == SketchIssue.DeadEnd)) continue;
                if (i != Core && outgoing[i].Count == 0) continue;
                if (issue == SketchIssue.None) { issue = SketchIssue.Unreachable; problem = i; }
                problems.Add(new DraftProblem(DraftProblemCode.Unreachable, Points[i].Id));
            }

            foreach (int cycle in CyclePoints(outgoing, incoming))
            {
                if (issue == SketchIssue.None) { issue = SketchIssue.Cycle; problem = cycle; }
                problems.Add(new DraftProblem(DraftProblemCode.Cycle, Points[cycle].Id));
            }

            // Explicit itineraries need not enumerate all combinations of a branching graph.
            if (issue == SketchIssue.None && plan == null)
            {
                plan = TraceAll(outgoing);
                if (plan == null)
                {
                    issue = SketchIssue.TooManyRoutes;
                    problems.Add(new DraftProblem(DraftProblemCode.TooManyRoutes));
                }
            }
            foreach (int entry in pending)
            {
                if (issue == SketchIssue.None) { issue = SketchIssue.DeadEnd; problem = entry; }
                problems.Add(new DraftProblem(DraftProblemCode.DeadEnd, Points[entry].Id));
            }
            if (issue == SketchIssue.None) preview = BuildPreview(width, height, plan);
            if (preview == null && (issue == SketchIssue.None || (!AutomaticSites && Sites.Count == 0)))
            {
                problems.Add(new DraftProblem(DraftProblemCode.NoSite, fieldPath: "sites"));
                if (issue == SketchIssue.None) issue = SketchIssue.NoSite;
            }
            return issue;
        }

        private IEnumerable<int> CyclePoints(List<int>[] outgoing, int[] incoming)
        {
            // Peel all sources, including disconnected ones. Otherwise an unreachable
            // chain could be mistaken for a loop when collecting more than one issue.
            var queue = new Queue<int>();
            for (int i = 0; i < Points.Count; i++)
                if (incoming[i] == 0) queue.Enqueue(i);
            while (queue.Count > 0)
                foreach (int edge in outgoing[queue.Dequeue()])
                {
                    int next = Roads[edge].To;
                    if (--incoming[next] == 0) queue.Enqueue(next);
                }

            int first = Array.FindIndex(incoming, count => count > 0);
            if (first < 0) yield break;
            // Keep the original marker even if the first remaining point is downstream.
            for (int i = 0; i < Points.Count; i++)
                first = Roads.First(r => r.To == first && incoming[r.From] > 0).From;
            yield return first;

            // Only cyclic drafts need the reachability matrix (at most 48 points).
            // Report one member per strongly connected component, never its tail.
            var reaches = new bool[Points.Count, Points.Count];
            foreach (var road in Roads) reaches[road.From, road.To] = true;
            for (int k = 0; k < Points.Count; k++)
                for (int i = 0; i < Points.Count; i++)
                    if (reaches[i, k])
                        for (int j = 0; j < Points.Count; j++) reaches[i, j] |= reaches[k, j];

            for (int i = 0; i < Points.Count; i++)
            {
                if (!reaches[i, i] || (reaches[i, first] && reaches[first, i])) continue;
                bool reported = false;
                for (int j = 0; j < i; j++)
                    if (reaches[i, j] && reaches[j, i]) { reported = true; break; }
                if (!reported) yield return i;
            }
        }

        private RoadPlan TraceAll(List<int>[] outgoing)
        {
            // DFS in declaration order. Every branch now reaches the core, so stopping at
            // the ninth path also bounds work for a chain of many diamonds.
            var routes = new List<RoadRoute>();
            var path = new List<int>();
            bool Trace(int node)
            {
                if (node == Core)
                {
                    if (routes.Count == RoadNetwork.MaxRoutes) return false;
                    routes.Add(new RoadRoute("path" + (routes.Count + 1), Array.AsReadOnly(path.ToArray()),
                        Roads, Points, Core));
                    return true;
                }
                foreach (int edge in outgoing[node])
                {
                    path.Add(edge);
                    if (!Trace(Roads[edge].To)) return false;
                    path.RemoveAt(path.Count - 1);
                }
                return true;
            }
            foreach (int entry in Entrances)
                if (!Trace(entry)) return null;
            return RoadPlan.Suggest(routes.AsReadOnly());
        }

        private RoadNetwork BuildPreview(int width, int height, RoadPlan plan)
        {
            var points = Points.ToList();
            var sites = Sites.ToList();
            if (AutomaticSites) Recommend(width, height, plan, points, sites);
            if (sites.Count == 0) return null;

            return new RoadNetwork(points.AsReadOnly(), Roads, plan, sites.AsReadOnly(), Core, Entrances);
        }

        private void Recommend(int width, int height, RoadPlan plan,
            List<Waypoint> points, List<DeploymentSite> sites)
        {
            var routes = plan.HasAir ? plan.Routes.Where(r => !r.IsAir).ToArray() : plan.Routes;
            var objective = Points[Core].Position;
            const int spacing2 = RoadNetwork.MarkerSpacing * RoadNetwork.MarkerSpacing;
            bool FreeMarker(MapPosition p) => p.DistanceSquared(objective) >= spacing2 &&
                Entrances.All(i => p.DistanceSquared(points[i].Position) >= spacing2) &&
                sites.All(s => p.DistanceSquared(s.Position(points, Roads)) >= spacing2);

            // Prefer a shared junction, breaking ties by distance to the core then point order.
            var anchor = Enumerable.Range(0, Points.Count)
                .Where(i => FreeMarker(Points[i].Position) && routes.Any(r => r.Nodes.Contains(i)))
                .OrderByDescending(i => routes.Count(r => r.Nodes.Contains(i)))
                .ThenBy(i => Points[i].Position.DistanceSquared(objective)).DefaultIfEmpty(-1).First();
            var ground = new DeploymentSite("gate", anchor, SiteKind.Ground);
            if (anchor >= 0) sites.Add(ground);
            else
            {
                // A direct entrance-to-core road has no intermediate vertices.
                // Suggest a legal midpoint without editing the author's drawing.
                int road = Enumerable.Range(0, Roads.Count)
                    .Where(i => routes.Any(r => r.Roads.Contains(i)) &&
                        FreeMarker(ground.On(i, DeploymentSite.AlongScale / 2).Position(points, Roads)))
                    .OrderByDescending(i => routes.Count(r => r.Roads.Contains(i)))
                    .DefaultIfEmpty(-1).First();
                if (road >= 0) sites.Add(ground.On(road, DeploymentSite.AlongScale / 2));
            }
            MapPosition? groundPosition = sites.Count == 0 ? null : sites[0].Position(points, Roads);

            // Pick up to two nearby off-road stands, in row-major order on equal scores.
            // The grid is only a search aid. No authored position is quantised here.
            for (int slot = 1; slot <= 2 && points.Count < RoadNetwork.MaxPoints; slot++)
            {
                var left = objective;
                var right = objective;
                if (routes.Count == 0)
                {
                    // With no ground anchor, spread platforms along the flights.
                    // Aim one tile either side, leaving the projected path visible.
                    var flight = plan.Routes[(slot - 1) % plan.Routes.Count];
                    int along = flight.Length * slot / 3;
                    left = flight.PositionAt(along, -MapPosition.Scale);
                    right = flight.PositionAt(along, MapPosition.Scale);
                }
                int best = int.MaxValue;
                MapPosition stand = default;
                for (int y = 50; y < height * MapPosition.Scale; y += MapPosition.Scale)
                    for (int x = 50; x < width * MapPosition.Scale; x += MapPosition.Scale)
                    {
                        var p = new MapPosition(x, y);
                        int score = Math.Min(p.DistanceSquared(left), p.DistanceSquared(right));
                        if (groundPosition.HasValue) score += p.DistanceSquared(groundPosition.Value);
                        if (score >= best || !FreeMarker(p)) continue;
                        if (Roads.Any(r => RoadNetwork.NearRoad(p, Points[r.From].Position, Points[r.To].Position))) continue;
                        stand = p;
                        best = score;
                    }
                if (best == int.MaxValue) break;
                int at = points.Count;
                points.Add(new Waypoint(RoadNetwork.FreshId("stand", points.Select(p => p.Id)), stand));
                sites.Add(new DeploymentSite("tower" + slot, at, SiteKind.Platform));
            }
        }
    }
}
