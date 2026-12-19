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

        internal static MapPosition Between(MapPosition a, MapPosition b, int distance, int length) =>
            length == 0 ? a : new MapPosition(a.X + (b.X - a.X) * distance / length,
                a.Y + (b.Y - a.Y) * distance / length);

        // Round to the nearest hundredth once per road. No platform-specific sqrt or floats.
        internal int Distance(MapPosition other) => RoundedLength(X - other.X, Y - other.Y);

        internal static int RoundedLength(int dx, int dy)
        {
            long square = (long)dx * dx + (long)dy * dy;
            int lo = 0, hi = Math.Abs(dx) + Math.Abs(dy) + 1;
            while (lo + 1 < hi)
            {
                int mid = (lo + hi) / 2;
                if ((long)mid * mid <= square) lo = mid;
                else hi = mid;
            }
            return square - (long)lo * lo > lo ? hi : lo;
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
        public string Name { get; }
        public IReadOnlyList<int> Roads { get; }
        public IReadOnlyList<int> Nodes { get; }
        public IReadOnlyList<int> Offsets { get; }
        public AirPath Air { get; }
        public bool IsAir => Air != null;
        internal string EntryId => points[Nodes[0]].Id;
        public int Length => Offsets[Offsets.Count - 1];
        private readonly IReadOnlyList<Waypoint> points;

        internal RoadRoute(string id, IReadOnlyList<int> path, IReadOnlyList<Road> roads,
            IReadOnlyList<Waypoint> points, int core, string name = null)
        {
            Name = name ?? id;
            Id = id;
            Roads = path;
            this.points = points;
            int[] nodes = new int[path.Count + 1], offsets = new int[nodes.Length];
            nodes[0] = roads[path[0]].From;
            for (int i = 0; i < path.Count; i++)
            {
                var road = roads[path[i]];
                if (road.From != nodes[i] || road.From == core)
                    throw new DraftProblem(DraftProblemCode.InvalidData, roadId: road.Id, fieldPath: $"roads[{i}]")
                        .Error($"Route {id} cannot continue onto road {road.Id}");
                nodes[i + 1] = road.To;
                offsets[i + 1] = offsets[i] + points[road.From].Position.Distance(points[road.To].Position);
            }
            if (nodes[path.Count] != core)
                throw new DraftProblem(DraftProblemCode.InvalidData, roadId: roads[path[path.Count - 1]].Id,
                    fieldPath: $"roads[{path.Count - 1}]").Error($"Route {id} must end at the core");
            Nodes = Array.AsReadOnly(nodes);
            Offsets = Array.AsReadOnly(offsets);
        }

        internal RoadRoute(string id, string name, int entry, int core, IReadOnlyList<Waypoint> points,
            IReadOnlyList<MapPosition> controls)
        {
            if (entry < 0 || core < 0 || entry == core) throw new InvalidDataException("Invalid air route endpoints");
            this.points = points;
            Id = id;
            Name = name;
            Air = new AirPath(points[entry].Position, points[core].Position, controls);
            Roads = Array.Empty<int>();
            Nodes = Array.AsReadOnly(new[] { entry, core });
            Offsets = Array.AsReadOnly(new[] { 0, Air.Length });
        }

        public int TravelTime(int travelTicks) => TravelTime(Length, travelTicks);

        public static int TravelTime(int length, int travelTicks) =>
            (length * travelTicks + MapPosition.Scale - 1) / MapPosition.Scale;

        // Use the chord around the runner for a gradual change of formation direction at corners.
        // Longitudinal progress and interception points stay on the authored centerline.
        public MapPosition PositionAt(int distance, int lateral)
        {
            var center = PositionAt(distance);
            if (lateral == 0) return center;
            int at = Math.Max(0, Math.Min(distance, Length));
            var a = PositionAt(at - SpawnGroup.Lane);
            var b = PositionAt(at + SpawnGroup.Lane);
            if (a.DistanceSquared(b) == 0) a = center; // A bounded route may double back.
            int span = a.Distance(b);
            if (span == 0) return center;
            return new MapPosition(center.X - (b.Y - a.Y) * lateral / span,
                center.Y + (b.X - a.X) * lateral / span);
        }

        public MapPosition PositionAt(int distance)
        {
            if (IsAir) return Air.PositionAt(distance);
            if (distance <= 0) return points[Nodes[0]].Position;
            if (distance >= Length) return points[Nodes[Nodes.Count - 1]].Position;
            int i = 0;
            while (distance >= Offsets[i + 1]) i++;
            var a = points[Nodes[i]].Position;
            var b = points[Nodes[i + 1]].Position;
            int along = distance - Offsets[i], length = Offsets[i + 1] - Offsets[i];
            return MapPosition.Between(a, b, along, length);
        }
    }

    public enum SiteKind { Ground, Platform }

    // Immutable route snapshots. References are resolved once to indices within this document.
    public sealed partial class RoadNetwork
    {
        public const int MaxGroupSize = 25, MaxDelay = 900, MaxPoints = 48, MaxRoads = 48, MaxSteps = 48;
        public const int MaxRoutes = 8, MaxGroups = 4, MaxSites = 8;
        public const int PlatformClearance = 75, MarkerSpacing = 100;
        public IReadOnlyList<Waypoint> Points { get; }
        public IReadOnlyList<Road> Roads { get; }
        public IReadOnlyList<int> Entrances { get; }
        public RoadPlan Plan { get; }
        public IReadOnlyList<RoadRoute> Routes => Plan.Routes;
        public IReadOnlyList<DeploymentSite> Sites { get; }
        public IReadOnlyList<Wave> Waves => Plan.Waves;
        public int Core { get; }
        public int UnitCount { get; }

        internal RoadNetwork(IReadOnlyList<Waypoint> points, IReadOnlyList<Road> roads,
            RoadPlan plan, IReadOnlyList<DeploymentSite> sites, int core, IReadOnlyList<int> entrances)
        {
            Points = points;
            Roads = roads;
            Entrances = entrances;
            Plan = plan;
            Sites = sites;
            Core = core;
            UnitCount = Waves.Sum(w => w.Count);
        }

        public int SiteAt(int point)
        {
            if (point < 0) return -1;
            for (int i = 0; i < Sites.Count; i++)
                if (Sites[i].Point == point) return i;
            return -1;
        }

        public int EntranceIndex(int point)
        {
            for (int i = 0; i < Entrances.Count; i++)
                if (Entrances[i] == point) return i;
            return -1;
        }

        public bool IsEntrance(int point) => EntranceIndex(point) >= 0;

        // A stand needs room beside the road. Compare squared distances without rounding a projection.
        internal static bool NearRoad(MapPosition p, MapPosition a, MapPosition b)
        {
            long dx = b.X - a.X, dy = b.Y - a.Y, x = p.X - a.X, y = p.Y - a.Y;
            long dot = x * dx + y * dy, length2 = dx * dx + dy * dy;
            const int clearance2 = PlatformClearance * PlatformClearance;
            if (dot <= 0) return p.DistanceSquared(a) < clearance2;
            if (dot >= length2) return p.DistanceSquared(b) < clearance2;
            long cross = x * dy - y * dx;
            return cross * cross < clearance2 * length2;
        }

        // Both editable graphs and authored routes use these checks, including after a road moves.
        internal static RouteIssue CheckLayout(IReadOnlyList<Waypoint> points, IReadOnlyList<Road> roads,
            IReadOnlyList<DeploymentSite> sites, Func<int, bool> endpoint)
        {
            if (sites.Count > MaxSites) return RouteIssue.SiteLimit;
            var markers = new bool[points.Count];
            foreach (var site in sites)
            {
                if (site.OnRoad)
                {
                    if (site.Kind != SiteKind.Ground || site.Road >= roads.Count ||
                        site.Along <= 0 || site.Along >= DeploymentSite.AlongScale) return RouteIssue.GroundAnchor;
                    continue;
                }
                if (markers[site.Point]) return RouteIssue.SiteOccupied;
                markers[site.Point] = true;
                bool platform = site.Kind == SiteKind.Platform;
                if (endpoint(site.Point)) return platform ? RouteIssue.PlatformLinked : RouteIssue.GroundAnchor;
            }
            for (int i = 0; i < points.Count; i++)
            {
                markers[i] |= endpoint(i);
                for (int j = 0; j < i; j++)
                {
                    int square = points[i].Position.DistanceSquared(points[j].Position);
                    if (square < 50 * 50) return RouteIssue.Overlap;
                    if (square < MarkerSpacing * MarkerSpacing && markers[i] && markers[j])
                        return endpoint(i) && endpoint(j) ? RouteIssue.Overlap : RouteIssue.MarkerSpacing;
                }
            }
            // Sliding past a plain bend is legal at any distance. Only other
            // deployments and road endpoints reserve a full tile of space.
            for (int i = 0; i < sites.Count; i++)
            {
                var site = sites[i];
                if (site.OnRoad)
                {
                    var pos = site.Position(points, roads);
                    for (int j = 0; j < points.Count; j++)
                        if (markers[j] && pos.DistanceSquared(points[j].Position) < MarkerSpacing * MarkerSpacing)
                            return RouteIssue.MarkerSpacing;
                    for (int j = 0; j < i; j++)
                        if (sites[j].OnRoad && pos.DistanceSquared(sites[j].Position(points, roads)) < MarkerSpacing * MarkerSpacing)
                            return RouteIssue.MarkerSpacing;
                    continue;
                }
                if (site.Kind != SiteKind.Platform) continue;
                foreach (var road in roads)
                {
                    if (road.From == site.Point || road.To == site.Point) return RouteIssue.PlatformLinked;
                    if (NearRoad(points[site.Point].Position, points[road.From].Position, points[road.To].Position))
                        return RouteIssue.Clearance;
                }
            }
            return RouteIssue.None;
        }

        internal bool Fits(IReadOnlyList<Waypoint> points) =>
            CheckLayout(points, Roads, Sites, i => i == Core || IsEntrance(i)) == RouteIssue.None;

        private bool IsProtected(int i) => i == Core || IsEntrance(i) ||
            Sites.Any(s => s.Point == i && s.Kind == SiteKind.Platform);

        internal RoadNetwork Move(int index, MapPosition to, out RouteIssue issue)
        {
            var points = Points.ToArray();
            points[index] = new Waypoint(points[index].Id, to);
            issue = CheckLayout(points, Roads, Sites, i => i == Core || IsEntrance(i));
            if (issue != RouteIssue.None) return null;
            var updated = Array.AsReadOnly(points);
            return new RoadNetwork(updated, Roads, Plan.Rebind(updated, Roads, Core, r => r.Roads), Sites, Core, Entrances);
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
            int left = Points[segment.From].Position.Distance(at);
            int right = at.Distance(Points[segment.To].Position);
            var sites = Sites.Select(s => s.Split(road, Roads.Count, bend, left, right)).ToList();
            return Reconnect(points.AsReadOnly(), roads.AsReadOnly(), sites.AsReadOnly(), Core, Split, out next);
        }

        // Only collapse ordinary bends. Entrances, objectives, stands, forks and merges keep their identity.
        internal RouteIssue RemoveBend(int point, out RoadNetwork next)
        {
            next = null;
            if (point < 0 || point >= Points.Count) return RouteIssue.Outside;
            if (IsProtected(point)) return RouteIssue.Protected;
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
            int left = Points[from].Position.Distance(Points[point].Position);
            int right = Points[point].Position.Distance(Points[to].Position);
            int RoadIndex(int i) => i > after ? i - 1 : i;
            DeploymentSite Rebase(DeploymentSite site)
            {
                if (site.Point == point || site.Road == before || site.Road == after)
                {
                    int distance = site.Road == before ? site.DistanceAlong(left)
                        : site.Road == after ? left + site.DistanceAlong(right) : left;
                    return site.On(RoadIndex(before), DeploymentSite.Fraction(distance, left + right));
                }
                return site.OnRoad ? site.On(RoadIndex(site.Road), site.Along) : site.At(Shift(site.Point));
            }
            var sites = Sites.Select(Rebase).ToList();
            return Reconnect(points.AsReadOnly(), roads.AsReadOnly(), sites.AsReadOnly(), Shift(Core),
                r => r.Roads.Where(i => i != after).Select(RoadIndex), out next);
        }

        internal RouteIssue WithSites(IReadOnlyList<Waypoint> points, IReadOnlyList<Road> roads,
            IReadOnlyList<DeploymentSite> sites, int core, out RoadNetwork next) =>
            Reconnect(points, roads, sites, core, r => r.Roads, out next);

        private RouteIssue Reconnect(IReadOnlyList<Waypoint> points, IReadOnlyList<Road> roads,
            IReadOnlyList<DeploymentSite> sites, int core, Func<RoadRoute, IEnumerable<int>> update, out RoadNetwork next)
        {
            var indices = Enumerable.Range(0, points.Count).ToDictionary(i => points[i].Id);
            var entrances = Entrances.Select(i => indices[Points[i].Id]).ToList().AsReadOnly();
            var candidate = new RoadNetwork(points, roads, Plan.Rebind(points, roads, core, update), sites, core, entrances);
            var issue = CheckLayout(points, roads, sites, i => i == core || candidate.IsEntrance(i));
            next = issue == RouteIssue.None ? candidate : null;
            return issue;
        }

        internal RoadNetwork WithSiteValues(IReadOnlyList<DeploymentSite> sites) =>
            new RoadNetwork(Points, Roads, Plan, sites, Core, Entrances);

        internal RoadNetwork WithPlan(RoadPlan plan) =>
            new RoadNetwork(Points, Roads, plan, Sites, Core, Entrances);

        internal RoadNetwork WithGroup(int wave, int group, int count, int interval, int delay)
        {
            var waves = Waves.ToArray();
            var groups = waves[wave].Groups.ToArray();
            groups[group] = groups[group].WithSettings(groups[group].Route, count, interval, delay);
            waves[wave] = new Wave(waves[wave].Delay, Array.AsReadOnly(groups));
            return WithPlan(new RoadPlan(Routes, Array.AsReadOnly(waves), Plan.IsCustom));
        }
    }
}
