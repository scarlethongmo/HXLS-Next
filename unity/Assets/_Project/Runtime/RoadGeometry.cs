using System.Collections.Generic;
using Hxls.Content;

namespace Hxls.Player
{
    // Drawing and picking share the same definition of an overpass. Never infer
    // connectivity here. Endpoints, collinear roads and near misses are excluded.
    internal static class RoadGeometry
    {
        public static bool Crossing(IReadOnlyList<Waypoint> points, Road first, Road second, out float fraction)
        {
            fraction = 0;
            var a = points[first.From].Position;
            var b = points[first.To].Position;
            var c = points[second.From].Position;
            var d = points[second.To].Position;
            int x = b.X - a.X, y = b.Y - a.Y, u = d.X - c.X, v = d.Y - c.Y;
            int cross = x * v - y * u;
            if (cross == 0) return false;
            int left = (c.X - a.X) * v - (c.Y - a.Y) * u;
            int right = (c.X - a.X) * y - (c.Y - a.Y) * x;
            bool Interior(int value) => cross > 0 ? value > 0 && value < cross : value < 0 && value > cross;
            if (!Interior(left) || !Interior(right)) return false;
            fraction = (float)left / cross;
            return true;
        }
    }
}
