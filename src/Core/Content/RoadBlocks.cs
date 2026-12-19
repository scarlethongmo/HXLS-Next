using System;
using System.Collections.Generic;

namespace Hxls.Content
{
    // A ground site in a road's interior has no waypoint. Existing vertices can host
    // one shared ground site for all approaches, including old v2 "point" records.
    public readonly struct DeploymentSite
    {
        public const int AlongScale = 10000;
        public readonly string Id;
        public readonly SiteKind Kind;
        public readonly int Point;
        public readonly int Road, Along;
        public bool OnRoad => Road >= 0;

        internal DeploymentSite(string id, int point, SiteKind kind, int road = -1, int along = 0)
        {
            Id = id;
            Point = point;
            Kind = kind;
            Road = road;
            Along = along;
        }

        internal DeploymentSite At(int point) => new DeploymentSite(Id, point, Kind);

        internal DeploymentSite On(int road, int along) =>
            new DeploymentSite(Id, -1, SiteKind.Ground, road, along);

        // Use the same integer arclength and interpolation as a runner. This
        // makes the visible centre, a held target and range checks coincide.
        internal int DistanceAlong(int length) => length < 2 ? 0 :
            Math.Max(1, Math.Min(length - 1, (length * Along + AlongScale / 2) / AlongScale));

        public MapPosition Position(IReadOnlyList<Waypoint> points, IReadOnlyList<Road> roads)
        {
            if (!OnRoad) return points[Point].Position;
            var edge = roads[Road];
            var a = points[edge.From].Position;
            var b = points[edge.To].Position;
            int length = a.Distance(b);
            return MapPosition.Between(a, b, DistanceAlong(length), length);
        }

        internal static int Fraction(int distance, int length) =>
            (distance * AlongScale + length / 2) / length;

        // A change to the road itself carries its ground sites onto the two new
        // segments, preserving progress along their combined length.
        internal DeploymentSite Split(int first, int second, int joint, int left, int right)
        {
            if (Road != first || left == 0 || right == 0) return this;
            int distance = DistanceAlong(left + right);
            if (distance == left) return At(joint);
            return distance < left ? On(first, Fraction(distance, left)) : On(second, Fraction(distance - left, right));
        }
    }

    public readonly struct RoadStop
    {
        public readonly int Site, Distance;
        internal RoadStop(int site, int distance) { Site = site; Distance = distance; }
    }

    public sealed partial class RoadNetwork
    {
        public MapPosition SitePosition(int index) => Sites[index].Position(Points, Roads);

        // Walk occurrences, not distinct road IDs. Revisiting a segment can
        // visit its ground site again. All routes use the same physical site index.
        public IReadOnlyList<RoadStop> StopsOn(int routeIndex)
        {
            var path = Routes[routeIndex];
            if (path.IsAir) return Array.Empty<RoadStop>();
            var stops = new List<RoadStop>();
            for (int i = 0; i < path.Roads.Count; i++)
            {
                int start = path.Offsets[i], end = path.Offsets[i + 1];
                for (int slot = 0; slot < Sites.Count; slot++)
                {
                    var site = Sites[slot];
                    if (site.Kind != SiteKind.Ground) continue;
                    if (site.Road == path.Roads[i])
                        stops.Add(new RoadStop(slot, start + site.DistanceAlong(end - start)));
                    else if (site.Point == path.Nodes[i + 1])
                        stops.Add(new RoadStop(slot, end));
                }
            }
            stops.Sort((a, b) => a.Distance.CompareTo(b.Distance));
            return stops.AsReadOnly();
        }
    }
}
