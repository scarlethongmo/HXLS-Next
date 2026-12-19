using System;
using System.Collections.Generic;
using System.Linq;

namespace Hxls.Content
{
    public enum PointKind { Waypoint, Entrance, Core }
    public enum SketchIssue { None, MissingEntrance, MissingCore, Unreachable, DeadEnd, Cycle, TooManyRoutes, NoSite }

    // The saved graph owns only points, directed roads and endpoint roles. A preview never
    // writes inferred paths, sites or groups back into the document.
    public sealed class RoadSketch
    {
        internal static readonly RoadSketch Empty = new RoadSketch(Array.Empty<Waypoint>(), Array.Empty<Road>(),
            Array.Empty<int>(), -1, 0, 0);

        public IReadOnlyList<Waypoint> Points { get; }
        public IReadOnlyList<Road> Roads { get; }
        public IReadOnlyList<int> Entrances { get; }
        public int Core { get; }
        public SketchIssue Issue { get; }
        public int ProblemPoint { get; }
        public RoadNetwork Preview { get; }

        // Index references, ids and map bounds are checked at input (RoadJson or DraftEditor).
        internal static RouteIssue Create(List<Waypoint> points, List<Road> roads, List<int> entrances,
            int core, int width, int height, out RoadSketch sketch)
        {
            sketch = null;
            if (points.Count > RoadNetwork.MaxPoints || roads.Count > RoadNetwork.MaxRoads ||
                entrances.Count > RoadNetwork.MaxRoutes) return RouteIssue.NoSpace;
            if (entrances.Contains(core) || entrances.Distinct().Count() != entrances.Count)
                return RouteIssue.Repeated;
            if (roads.Any(r => r.From == r.To) ||
                roads.Select(r => (r.From, r.To)).Distinct().Count() != roads.Count) return RouteIssue.Repeated;
            if (roads.Any(r => r.From == core || entrances.Contains(r.To))) return RouteIssue.Direction;
            if (!RoadNetwork.Spaced(points, i => i == core || entrances.Contains(i))) return RouteIssue.Overlap;
            sketch = new RoadSketch(points.AsReadOnly(), roads.AsReadOnly(), entrances.AsReadOnly(), core, width, height);
            return RouteIssue.None;
        }

        private RoadSketch(IReadOnlyList<Waypoint> points, IReadOnlyList<Road> roads, IReadOnlyList<int> entrances,
            int core, int width, int height)
        {
            Points = points;
            Roads = roads;
            Entrances = entrances;
            Core = core;
            Issue = Compile(width, height, out var preview, out int problem);
            ProblemPoint = problem;
            Preview = preview;
        }

        private SketchIssue Compile(int width, int height, out RoadNetwork preview, out int problem)
        {
            preview = null;
            problem = -1;
            if (Entrances.Count == 0) return SketchIssue.MissingEntrance;
            if (Core < 0) return SketchIssue.MissingCore;

            // A sketch is playable if every node lies on an entrance-to-core path. Check
            // every component before enumerating paths, even disconnected cycles.
            var outgoing = new List<int>[Points.Count];
            var incoming = new int[Points.Count];
            for (int i = 0; i < Points.Count; i++) outgoing[i] = new List<int>();
            for (int i = 0; i < Roads.Count; i++)
            {
                outgoing[Roads[i].From].Add(i);
                incoming[Roads[i].To]++;
            }
            for (int i = 0; i < Points.Count; i++)
                if (i != Core && outgoing[i].Count == 0) { problem = i; return SketchIssue.DeadEnd; }
            for (int i = 0; i < Points.Count; i++)
                if (incoming[i] == 0 && !Entrances.Contains(i)) { problem = i; return SketchIssue.Unreachable; }

            var queue = new Queue<int>(Entrances);
            while (queue.Count > 0)
                foreach (int edge in outgoing[queue.Dequeue()])
                {
                    int next = Roads[edge].To;
                    if (--incoming[next] == 0) queue.Enqueue(next);
                }
            // Follow remaining predecessors into the loop so the highlighted point is on it.
            int cycle = Array.FindIndex(incoming, count => count > 0);
            if (cycle >= 0)
            {
                for (int i = 0; i < Points.Count; i++)
                    cycle = Roads.First(r => r.To == cycle && incoming[r.From] > 0).From;
                problem = cycle;
                return SketchIssue.Cycle;
            }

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
                if (!Trace(entry)) return SketchIssue.TooManyRoutes;

            preview = BuildPreview(width, height, routes.AsReadOnly());
            return preview == null ? SketchIssue.NoSite : SketchIssue.None;
        }

        private RoadNetwork BuildPreview(int width, int height, IReadOnlyList<RoadRoute> routes)
        {
            var points = Points.ToList();
            var sites = new List<DeploymentSite>();
            var objective = Points[Core].Position;
            bool FreeMarker(MapPosition p) => p.DistanceSquared(objective) >= 10000 &&
                Entrances.All(i => p.DistanceSquared(points[i].Position) >= 10000) &&
                sites.All(s => p.DistanceSquared(points[s.Point].Position) >= 10000);

            // Prefer a shared junction, breaking ties by distance to the core then point order.
            var gate = Enumerable.Range(0, Points.Count).Where(i => FreeMarker(Points[i].Position))
                .OrderByDescending(i => routes.Count(r => r.Nodes.Contains(i)))
                .ThenBy(i => Points[i].Position.DistanceSquared(objective)).DefaultIfEmpty(-1).First();
            if (gate >= 0) sites.Add(new DeploymentSite("gate", gate, SiteKind.Block, 0, 60));

            // Pick up to two nearby off-road stands, in row-major order on equal scores.
            // The grid is only a search aid. No authored position is quantised here.
            for (int slot = 1; slot <= 2 && points.Count < RoadNetwork.MaxPoints; slot++)
            {
                int best = int.MaxValue;
                MapPosition stand = default;
                for (int y = 50; y < height * MapPosition.Scale; y += MapPosition.Scale)
                    for (int x = 50; x < width * MapPosition.Scale; x += MapPosition.Scale)
                    {
                        var p = new MapPosition(x, y);
                        int score = p.DistanceSquared(objective);
                        if (gate >= 0) score += p.DistanceSquared(Points[gate].Position);
                        if (score >= best || !FreeMarker(p)) continue;
                        if (Roads.Any(r => RoadNetwork.NearRoad(p, Points[r.From].Position, Points[r.To].Position))) continue;
                        stand = p;
                        best = score;
                    }
                if (best == int.MaxValue) break;
                int at = points.Count;
                points.Add(new Waypoint(RoadNetwork.FreshId("stand", points.Select(p => p.Id)), stand));
                sites.Add(new DeploymentSite("tower" + slot, at, SiteKind.Platform, 360, 0));
            }
            if (sites.Count == 0) return null;

            var waves = new List<Wave>();
            for (int i = 0; i < routes.Count; i += RoadNetwork.MaxGroups)
            {
                var groups = new List<SpawnGroup>();
                for (int j = 0; j < RoadNetwork.MaxGroups && i + j < routes.Count; j++)
                    groups.Add(new SpawnGroup(i + j, 2, 72, j * 32));
                waves.Add(new Wave(i == 0 ? 0 : 30, groups.AsReadOnly()));
            }
            return new RoadNetwork(points.AsReadOnly(), Roads, routes, sites.AsReadOnly(), waves.AsReadOnly(), Core);
        }
    }
}
