using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Hxls.Content
{
    // Coordinates run right/down from the upper left. The grid is an editor aid only.
    public readonly struct MapPosition
    {
        public const int Scale = 100;
        public readonly int X, Y;

        public MapPosition(int x, int y) { X = x; Y = y; }

        public int DistanceSquared(MapPosition other)
        {
            int dx = X - other.X, dy = Y - other.Y;
            return dx * dx + dy * dy;
        }

        // Round to the nearest hundredth once per road. No platform-specific sqrt or floats.
        internal int Distance(MapPosition other)
        {
            int square = DistanceSquared(other), lo = 0, hi = 2 * StageDraft.MaxSize * Scale;
            while (lo + 1 < hi)
            {
                int mid = (lo + hi) / 2;
                if (mid * mid <= square) lo = mid;
                else hi = mid;
            }
            return square - lo * lo > lo ? hi : lo;
        }
    }

    public readonly struct Waypoint
    {
        public readonly string Id;
        public readonly MapPosition Position;

        internal Waypoint(string id, MapPosition position) { Id = id; Position = position; }
    }

    public readonly struct Road
    {
        public readonly string Id;
        public readonly int From, To;

        internal Road(string id, int from, int to) { Id = id; From = from; To = to; }
    }

    // Ordered references are the routing decision. A visual crossing never creates a connection.
    public sealed class RoadRoute
    {
        public string Id { get; }
        public IReadOnlyList<int> Roads { get; }
        public IReadOnlyList<int> Nodes { get; }
        public IReadOnlyList<int> Offsets { get; }
        public int Length => Offsets[Offsets.Count - 1];
        private readonly IReadOnlyList<Waypoint> points;

        internal RoadRoute(string id, IReadOnlyList<int> path, IReadOnlyList<Road> roads,
            IReadOnlyList<Waypoint> points, int core)
        {
            Id = id;
            Roads = path;
            this.points = points;
            int[] nodes = new int[path.Count + 1], offsets = new int[nodes.Length];
            nodes[0] = roads[path[0]].From;
            for (int i = 0; i < path.Count; i++)
            {
                var road = roads[path[i]];
                if (road.From != nodes[i] || road.From == core)
                    throw new InvalidDataException($"Route {id} cannot continue onto road {road.Id}");
                nodes[i + 1] = road.To;
                offsets[i + 1] = offsets[i] + points[road.From].Position.Distance(points[road.To].Position);
            }
            if (nodes[path.Count] != core) throw new InvalidDataException($"Route {id} must end at the core");
            Nodes = Array.AsReadOnly(nodes);
            Offsets = Array.AsReadOnly(offsets);
        }

        public int TravelTime(int travelTicks) =>
            (Length * travelTicks + MapPosition.Scale - 1) / MapPosition.Scale;

        public MapPosition PositionAt(int distance)
        {
            if (distance <= 0) return points[Nodes[0]].Position;
            if (distance >= Length) return points[Nodes[Nodes.Count - 1]].Position;
            int i = 0;
            while (distance >= Offsets[i + 1]) i++;
            var a = points[Nodes[i]].Position;
            var b = points[Nodes[i + 1]].Position;
            int along = distance - Offsets[i], length = Offsets[i + 1] - Offsets[i];
            return new MapPosition(a.X + (b.X - a.X) * along / length, a.Y + (b.Y - a.Y) * along / length);
        }
    }

    public enum SiteKind { Block, Platform }

    public readonly struct DeploymentSite
    {
        public readonly string Id;
        public readonly SiteKind Kind;
        public readonly int Point, Range, HoldTicks;

        internal DeploymentSite(string id, int point, SiteKind kind, int range, int hold)
        {
            Id = id;
            Point = point;
            Kind = kind;
            Range = range;
            HoldTicks = hold;
        }
    }

    public readonly struct SpawnGroup
    {
        public readonly int Route, Count, Interval, Delay;
        public int LastSpawn => Delay + (Count - 1) * Interval;

        internal SpawnGroup(int route, int count, int interval, int delay)
        {
            Route = route;
            Count = StageDraft.InRange(count, "count", RoadNetwork.MaxGroupSize);
            Interval = StageDraft.InRange(interval, "interval", StageDraft.MaxInterval);
            Delay = StageDraft.InRange(delay, "delay", RoadNetwork.MaxDelay, 0);
        }
    }

    public sealed class Wave
    {
        public int Delay { get; }
        public IReadOnlyList<SpawnGroup> Groups { get; }
        public int Count { get; }

        internal Wave(int delay, IReadOnlyList<SpawnGroup> groups)
        {
            Delay = StageDraft.InRange(delay, "wave delay", RoadNetwork.MaxDelay, 0);
            Groups = groups;
            Count = groups.Sum(g => g.Count);
        }
    }

    // Immutable v2 snapshots. References are resolved once to indices within this document.
    public sealed class RoadNetwork
    {
        public const int MaxGroupSize = 25, MaxDelay = 900, MaxPoints = 48, MaxRoads = 48, MaxSteps = 48;
        public const int MaxRoutes = 8, MaxGroups = 4;
        public IReadOnlyList<Waypoint> Points { get; }
        public IReadOnlyList<Road> Roads { get; }
        public IReadOnlyList<RoadRoute> Routes { get; }
        public IReadOnlyList<DeploymentSite> Sites { get; }
        public IReadOnlyList<Wave> Waves { get; }
        public int Core { get; }
        public int UnitCount { get; }

        internal RoadNetwork(IReadOnlyList<Waypoint> points, IReadOnlyList<Road> roads,
            IReadOnlyList<RoadRoute> routes, IReadOnlyList<DeploymentSite> sites, IReadOnlyList<Wave> waves, int core)
        {
            Points = points;
            Roads = roads;
            Routes = routes;
            Sites = sites;
            Waves = waves;
            Core = core;
            UnitCount = waves.Sum(w => w.Count);
        }

        public int SiteAt(int point)
        {
            for (int i = 0; i < Sites.Count; i++)
                if (Sites[i].Point == point) return i;
            return -1;
        }

        public bool IsEntrance(int point) => Routes.Any(r => r.Nodes[0] == point);

        // A stand needs room beside the road. Compare squared distances without rounding a projection.
        internal static bool NearRoad(MapPosition p, MapPosition a, MapPosition b)
        {
            long dx = b.X - a.X, dy = b.Y - a.Y, x = p.X - a.X, y = p.Y - a.Y;
            long dot = x * dx + y * dy, length2 = dx * dx + dy * dy;
            const int clearance2 = 75 * 75;
            if (dot <= 0) return p.DistanceSquared(a) < clearance2;
            if (dot >= length2) return p.DistanceSquared(b) < clearance2;
            long cross = x * dy - y * dx;
            return cross * cross < clearance2 * length2;
        }

        internal static bool Spaced(IReadOnlyList<Waypoint> points, Func<int, bool> marker)
        {
            for (int i = 0; i < points.Count; i++)
                for (int j = 0; j < i; j++)
                {
                    int square = points[i].Position.DistanceSquared(points[j].Position);
                    if (square < 50 * 50) return false;
                    if (square < 100 * 100 && marker(i) && marker(j)) return false;
                }
            return true;
        }

        internal bool Fits(IReadOnlyList<Waypoint> points)
        {
            if (!Spaced(points, IsMarker)) return false;
            foreach (var site in Sites)
                if (site.Kind == SiteKind.Platform)
                    foreach (var road in Roads)
                        if (NearRoad(points[site.Point].Position, points[road.From].Position, points[road.To].Position))
                            return false;
            return true;
        }

        private bool IsMarker(int i) => i == Core || IsEntrance(i) || SiteAt(i) >= 0;

        internal RoadNetwork Move(int index, MapPosition to)
        {
            var points = Points.ToArray();
            points[index] = new Waypoint(points[index].Id, to);
            if (!Fits(points)) return null;
            var updated = Array.AsReadOnly(points);
            var routes = Routes.Select(r => new RoadRoute(r.Id, r.Roads, Roads, updated, Core)).ToArray();
            return new RoadNetwork(updated, Roads, Array.AsReadOnly(routes), Sites, Waves, Core);
        }

        internal static string FreshId(string prefix, IEnumerable<string> existing)
        {
            var used = new HashSet<string>(existing);
            for (int i = 1; ; i++)
            {
                string key = prefix + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (!used.Contains(key)) return key;
            }
        }

        // Split the physical road once. Expand every itinerary that references it, including revisits.
        internal RouteIssue InsertBend(int road, MapPosition at, out RoadNetwork next)
        {
            next = null;
            if (road < 0 || road >= Roads.Count) return RouteIssue.Outside;
            if (Points.Count == MaxPoints || Roads.Count == MaxRoads ||
                Routes.Any(r => r.Roads.Count + r.Roads.Count(i => i == road) > MaxSteps))
                return RouteIssue.NoSpace;
            var points = Points.ToList();
            int bend = points.Count;
            points.Add(new Waypoint(FreshId("bend", Points.Select(p => p.Id)), at));
            var roads = Roads.ToList();
            var segment = Roads[road];
            roads[road] = new Road(segment.Id, segment.From, bend);
            roads.Add(new Road(FreshId("link", Roads.Select(r => r.Id)), bend, segment.To));
            IEnumerable<int> Split(RoadRoute route)
            {
                foreach (int index in route.Roads)
                {
                    yield return index;
                    if (index == road) yield return Roads.Count;
                }
            }
            next = Reconnect(points.AsReadOnly(), roads.AsReadOnly(), Sites, Core, Split);
            return next == null ? RouteIssue.Overlap : RouteIssue.None;
        }

        // Only collapse ordinary bends. Entrances, objectives, stands, forks and merges keep their identity.
        internal RouteIssue RemoveBend(int point, out RoadNetwork next)
        {
            next = null;
            if (point < 0 || point >= Points.Count) return RouteIssue.Outside;
            if (IsMarker(point)) return RouteIssue.Protected;
            int before = -1, after = -1;
            for (int i = 0; i < Roads.Count; i++)
            {
                if (Roads[i].To == point)
                {
                    if (before >= 0) return RouteIssue.Protected;
                    before = i;
                }
                if (Roads[i].From == point)
                {
                    if (after >= 0) return RouteIssue.Protected;
                    after = i;
                }
            }
            if (before < 0 || after < 0) return RouteIssue.Protected;
            int from = Roads[before].From, to = Roads[after].To;
            if (from == to || Roads.Any(r => r.From == from && r.To == to)) return RouteIssue.Protected;

            int Shift(int i) => i > point ? i - 1 : i;
            var points = Points.ToList();
            points.RemoveAt(point);
            var roads = Roads.Select(r => new Road(r.Id, Shift(r.From), Shift(r.To == point ? to : r.To))).ToList();
            roads.RemoveAt(after);
            var sites = Sites.Select(s => new DeploymentSite(s.Id, Shift(s.Point), s.Kind, s.Range, s.HoldTicks)).ToList();
            next = Reconnect(points.AsReadOnly(), roads.AsReadOnly(), sites.AsReadOnly(), Shift(Core),
                r => r.Roads.Where(i => i != after).Select(i => i > after ? i - 1 : i));
            return next == null ? RouteIssue.Overlap : RouteIssue.None;
        }

        private RoadNetwork Reconnect(IReadOnlyList<Waypoint> points, IReadOnlyList<Road> roads,
            IReadOnlyList<DeploymentSite> sites, int core, Func<RoadRoute, IEnumerable<int>> update)
        {
            var routes = Routes.Select(r => new RoadRoute(r.Id, Array.AsReadOnly(update(r).ToArray()),
                roads, points, core)).ToList();
            var next = new RoadNetwork(points, roads, routes.AsReadOnly(), sites, Waves, core);
            return next.Fits(points) ? next : null;
        }

        internal RoadNetwork WithGroup(int wave, int group, int count, int interval, int delay)
        {
            var waves = Waves.ToArray();
            var groups = waves[wave].Groups.ToArray();
            groups[group] = new SpawnGroup(groups[group].Route, count, interval, delay);
            waves[wave] = new Wave(waves[wave].Delay, Array.AsReadOnly(groups));
            return new RoadNetwork(Points, Roads, Routes, Sites, Array.AsReadOnly(waves), Core);
        }
    }
}
