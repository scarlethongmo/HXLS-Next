using System.Collections.Generic;
using Hxls.Content;
using Hxls.Simulation;
using UnityEngine;

namespace Hxls.Player
{
    internal sealed partial class BoardView
    {
        private const string Sky = "72CAFF", Slate = "254459", Rim = "618399";
        private Transform[] vacant;
        private Transform reach;
        private readonly Dictionary<RoadRoute, int> sources = new Dictionary<RoadRoute, int>();

        private Vector3 World(MapPosition p) => new Vector3(
            p.X / (float)MapPosition.Scale - map.Width * .5f, 0, map.Height * .5f - p.Y / (float)MapPosition.Scale);

        private Vector3 Node(int index) => World(map.Network.Points[index].Position);

        private Vector3 Placement(int slot)
        {
            if (map.Network == null) return Center(slot);
            var site = map.Network.Sites[slot];
            return World(map.Network.SitePosition(slot)) + Vector3.up * (site.Kind == SiteKind.Ground ? .09f : .25f);
        }

        private static string LaneColor(int source) => source < 0 ? Teal : source % 2 == 0 ? Coral : Sky;
        private string RouteColor(RoadRoute route) => LaneColor(sources[route]);

        private Transform Disk(string name, Vector3 center, float width, float height, string color) =>
            Shape(name, PrimitiveType.Cylinder, center, new Vector3(width, height/2, width), color);

        private Transform Bar(string name, Vector3 a, Vector3 b, float width, float height, string color)
        {
            var bar = Shape(name, PrimitiveType.Cube, (a+b)/2, new Vector3(width, height, (b-a).magnitude), color);
            bar.rotation = Quaternion.LookRotation(b-a);
            return bar;
        }

        private void BuildHarbor(RoadNetwork net)
        {
            root.name = "Harbor • road network";
            var up = Vector3.up;
            Shape("Breakwater", PrimitiveType.Cube, -up*.65f,
                new Vector3(map.Width+.2f,.55f,map.Height+.2f), "132E45");
            Shape("Water", PrimitiveType.Cube, -up*.39f, new Vector3(map.Width,.1f,map.Height), "1C495D");
            // Small, deterministic wavelets sit below the piers and have no simulation role.
            for (int i = 0; i < map.Width * map.Height / 2; i++)
            {
                var at = new Vector3(((i*47+17)%101/100f-.5f)*(map.Width-.9f), -.33f,
                    ((i*73+8)%103/102f-.5f)*(map.Height-.6f));
                Shape("Ripple", PrimitiveType.Cube, at, new Vector3(.2f+i%5*.1f,.012f,.036f),
                    i%3 == 0 ? "34728A" : "2A5C72");
            }
            var entries = new Dictionary<int, int>();
            var owners = new Dictionary<int, int>();
            foreach (var route in net.Routes)
            {
                int entry = route.Nodes[0];
                if (!entries.ContainsKey(entry)) entries.Add(entry, entries.Count);
                int source = sources[route] = entries[entry];
                foreach (int road in route.Roads)
                    owners[road] = owners.TryGetValue(road, out int first) && first != source ? -1 : source;
            }
            var degrees = new int[net.Points.Count];
            for (int i = 0; i < net.Roads.Count; i++)
            {
                var road = net.Roads[i];
                degrees[road.From]++;
                degrees[road.To]++;
                var a = Node(road.From);
                var b = Node(road.To);
                var color = LaneColor(owners[i]);
                Bar("Pier", a-up*.19f, b-up*.19f, 1.02f, .35f, Slate);
                Bar("Kerb", a-up*.04f, b-up*.04f, 1.06f, .09f, Rim);
                Bar("Road", a, b, .92f, .06f, "28485B");
                Bar("Lane", a+up*.038f, b+up*.038f, .068f, .014f, color);
                float length = (b-a).magnitude;
                var along = (b-a).normalized;
                var side = Vector3.Cross(along, up);
                var crossings = new List<float>();
                for (int j = 0; j < net.Roads.Count; j++)
                {
                    if (!RoadGeometry.Crossing(net.Points, road, net.Roads[j], out float t)) continue;
                    crossings.Add(t);
                    if (j >= i) continue;
                    // Lift just the stripe and its border above the lower lane.
                    var center = Vector3.Lerp(a, b, t);
                    var span = along * Mathf.Min(.72f, length * Mathf.Min(t, 1-t));
                    Bar("Overpass", center-span+up*.062f, center+span+up*.062f, .33f, .048f, "142D40");
                    Bar("Stripe", center-span+up*.095f, center+span+up*.095f, .085f, .018f, color);
                }
                if (length < 1.25f) continue;
                float mark = .5f;
                bool Clear(float t) => !crossings.Exists(c => Mathf.Abs(c-t) * length < .8f);
                if (!Clear(mark))
                {
                    if (length < 2.4f) continue;
                    if (Clear(.72f)) mark = .72f;
                    else if (Clear(.28f)) mark = .28f;
                    else continue;
                }
                var mid = Vector3.Lerp(a, b, mark) + up*.054f;
                foreach (int sign in new[] { -1, 1 })
                {
                    Bar("Chevron", mid-along*.09f+side*(sign*.14f), mid+along*.09f, .068f, .024f, color);
                    Bar("Signal", mid-along*.24f+side*(sign*.49f), mid+along*.24f+side*(sign*.49f), .06f, .1f, color);
                }
            }
            var paved = new HashSet<int>();
            foreach (var path in net.Routes)
                foreach (int point in path.Nodes)
                    if (paved.Add(point))
                    {
                        var p = Node(point);
                        Disk("Pile", p-up*.19f, 1.03f, .35f, Slate);
                        Disk("Kerb", p-up*.04f, 1.05f, .08f, Rim);
                        Disk("Junction", p-up*.01f, .92f, .072f, "28485B");
                        if (point == net.Core) Landmark(p, "Harbor core", Teal);
                        else if (net.IsEntrance(point)) Landmark(p, "Inlet", RouteColor(path));
                        else if (degrees[point] > 2 && net.SiteAt(point) < 0)
                        {
                            Disk("Junction ring", p+up*.06f, .44f, .024f, Teal);
                            Disk("Junction centre", p+up*.08f, .26f, .023f, "142D40");
                        }
                        else Disk("Stud", p+up*.05f, .15f, .022f, "CAFCED");
                    }

            vacant = new Transform[net.Sites.Count];
            for (int i = 0; i < net.Sites.Count; i++)
            {
                var site = net.Sites[i];
                var p = Placement(i);
                bool ground = site.Kind == SiteKind.Ground;
                if (!ground)
                {
                    Disk("Platform", p-up*.35f, 1.16f, .7f, "182F43");
                    Disk("Tier", p-up*.15f, 1.22f, .12f, Rim);
                }
                Disk("Socket", p, ground ? .94f : 1.03f, .072f, Gold);
                Disk("Base", p+up*.036f, ground ? .78f : .90f, .04f, "263F4E");
                var mark = Shape("Available", PrimitiveType.Cube, p+up*.09f, new Vector3(.46f,.052f,.105f), Gold);
                Shape("Plus", PrimitiveType.Cube, p+up*.09f, new Vector3(.105f,.052f,.46f), Gold).SetParent(mark, true);
                vacant[i] = mark;
            }
            reach = new GameObject("Beacon reach").transform;
            reach.SetParent(root.transform, false);
            const int ticks = 48;
            for (int i = 0; i < ticks; i++)
            {
                float angle = i * (360f/ticks);
                var rotation = Quaternion.Euler(0, angle, 0);
                var dash = Shape("Range", PrimitiveType.Cube, rotation*Vector3.forward, new Vector3(.09f,.02f,.02f), Gold);
                dash.rotation = rotation;
                dash.SetParent(reach, true);
            }
            reach.gameObject.SetActive(false);
        }

        private Transform BuildWatchtower(Vector3 at)
        {
            var mast = Disk("Watchtower", at + Vector3.up * .42f, .35f, .84f, "132D44");
            Disk("Gallery", at + Vector3.up * .79f, .76f, .14f, Sky).SetParent(mast, true);
            Disk("Lantern", at + Vector3.up * 1.02f, .41f, .34f, "E4FAFF").SetParent(mast, true);
            Disk("Roof", at + Vector3.up * 1.23f, .65f, .12f, Sky).SetParent(mast, true);
            return mast;
        }

        private Transform BuildGuard(Vector3 at)
        {
            var up = Vector3.up;
            var guard = Disk("Duelist", at + up * .34f, .43f, .60f, "105E68");
            Disk("Helm", at + up * .80f, .49f, .37f, Teal).SetParent(guard, true);
            Shape("Visor", PrimitiveType.Cube, at + new Vector3(0,.81f,-.22f),
                new Vector3(.32f,.11f,.10f), "0A263B").SetParent(guard, true);
            Shape("Shield", PrimitiveType.Cube, at + new Vector3(-.25f,.44f,-.2f),
                new Vector3(.33f,.50f,.10f), Gold).SetParent(guard, true);
            Bar("Blade", at + new Vector3(.26f,.34f,0), at + new Vector3(.48f,1.03f,0),
                .08f, .08f, "D8FBFF").SetParent(guard, true);
            return guard;
        }

        private Transform BuildBarrier(Vector3 at)
        {
            var trap = new GameObject("Snare").transform;
            trap.SetParent(root.transform, false);
            trap.position = at;
            foreach (int sign in new[] { -1, 1 })
            {
                var side = at + Vector3.forward * (.36f * sign);
                Shape("Bollard", PrimitiveType.Cube, side+Vector3.up*.31f,
                    new Vector3(.17f,.58f,.17f), "102D41").SetParent(trap, true);
                Shape("Signal", PrimitiveType.Cube, side+Vector3.up*.64f,
                    new Vector3(.18f,.095f,.18f), Gold).SetParent(trap, true);
            }
            Shape("Stop", PrimitiveType.Cube, at + Vector3.up*.23f,
                new Vector3(.106f,.18f,.73f), Gold).SetParent(trap, true);
            return trap;
        }

        private int PickSite(Vector2 cursor)
        {
            int picked = -1;
            float best = .62f * PixelsPerTile;
            for (int i = 0; i < vacant.Length; i++)
            {
                Vector2 a = ScreenPoint(i);
                Vector2 top = camera.WorldToScreenPoint(Placement(i)+Vector3.up*(deployedModels.ContainsKey(i) ? .93f : .12f));
                Vector2 axis = top-a;
                float t = Mathf.Clamp01(Vector2.Dot(cursor-a,axis)/Mathf.Max(.001f,axis.sqrMagnitude));
                float distance = Vector2.Distance(cursor, a+axis*t);
                if (distance >= best) continue;
                picked = i;
                best = distance;
            }
            return picked;
        }

        private void ShowSite(int slot, Defender preview)
        {
            highlight.gameObject.SetActive(slot >= 0);
            var unit = preview ?? battle.UnitAt(slot);
            bool show = slot >= 0 && map.Network.Sites[slot].Kind == SiteKind.Platform &&
                unit?.Role == DefenderRole.Tower;
            reach.gameObject.SetActive(show);
            if (slot < 0) return;
            highlight.position = Placement(slot);
            if (!show) return;
            reach.position = World(map.Network.SitePosition(slot)) + Vector3.up * .11f;
            float radius = unit.Range / (float)MapPosition.Scale;
            reach.localScale = new Vector3(radius, 1, radius);
        }
    }
}
