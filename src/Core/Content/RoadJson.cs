using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace Hxls.Content
{
    // Do not use reflection-based deserialization here. Player content must have the exact
    // field sets, integer types and local references that the simulation understands.
    internal static class RoadJson
    {
        private static JObject Fields(JToken token, params string[] keys)
        {
            if (!(token is JObject obj) || obj.Count != keys.Length || keys.Any(k => obj[k] == null))
                throw new InvalidDataException($"Expected fields {string.Join(", ", keys)} at {token.Path}");
            return obj;
        }

        private static string Text(JObject obj, string key)
        {
            if (obj[key]?.Type != JTokenType.String) throw new InvalidDataException($"Expected {key} string");
            return (string)obj[key];
        }

        private static int Int(JObject obj, string key)
        {
            var token = obj[key];
            if (token?.Type != JTokenType.Integer || !int.TryParse(token.ToString(), out var value))
                throw new InvalidDataException($"Expected integer at {obj.Path}.{key}");
            return value;
        }

        private static JArray Items(JObject obj, string key, int max)
        {
            if (!(obj[key] is JArray a) || a.Count == 0 || a.Count > max)
                throw new InvalidDataException($"Expected 1 to {max} entries in {obj.Path}.{key}");
            return a;
        }

        private sealed class Ids
        {
            private readonly Dictionary<string, int> index = new Dictionary<string, int>(StringComparer.Ordinal);

            public string Add(JObject obj)
            {
                string id = Text(obj, "id");
                if (id.Length > 32 || !Regex.IsMatch(id, @"\A[a-z][a-z0-9_-]*\z") || index.ContainsKey(id))
                    throw new InvalidDataException($"Invalid or duplicate id at {obj.Path}");
                index.Add(id, index.Count);
                return id;
            }

            public int Resolve(JToken token)
            {
                if (token.Type != JTokenType.String || !index.TryGetValue((string)token, out int i))
                    throw new InvalidDataException($"Unknown reference at {token.Path}");
                return i;
            }
        }

        public static RoadNetwork Read(JObject obj, int width, int height)
        {
            Fields(obj, "formatVersion", "id", "title", "width", "height", "travelTicks", "health",
                "points", "roads", "routes", "core", "sites", "waves");
            var pointIds = new Ids();
            var roadIds = new Ids();
            var routeIds = new Ids();
            var siteIds = new Ids();
            var points = new List<Waypoint>();
            foreach (var token in Items(obj, "points", RoadNetwork.MaxPoints))
            {
                var o = Fields(token, "id", "x", "y");
                int x = StageDraft.InRange(Int(o, "x"), "x", width * MapPosition.Scale - 50, 50);
                int y = StageDraft.InRange(Int(o, "y"), "y", height * MapPosition.Scale - 50, 50);
                points.Add(new Waypoint(pointIds.Add(o), new MapPosition(x, y)));
            }
            int core = pointIds.Resolve(obj["core"]);
            var roads = new List<Road>();
            foreach (var token in Items(obj, "roads", RoadNetwork.MaxRoads))
            {
                var o = Fields(token, "id", "from", "to");
                int from = pointIds.Resolve(o["from"]), to = pointIds.Resolve(o["to"]);
                if (from == to || roads.Any(r => r.From == from && r.To == to))
                    throw new InvalidDataException($"Empty or duplicate road at {o.Path}");
                roads.Add(new Road(roadIds.Add(o), from, to));
            }
            var routes = new List<RoadRoute>();
            var nodes = points.AsReadOnly();
            foreach (var token in Items(obj, "routes", 8))
            {
                var o = Fields(token, "id", "roads");
                var path = Items(o, "roads", RoadNetwork.MaxSteps).Select(roadIds.Resolve).ToArray();
                routes.Add(new RoadRoute(routeIds.Add(o), Array.AsReadOnly(path), roads, nodes, core));
            }
            if (routes.SelectMany(r => r.Roads).Distinct().Count() != roads.Count)
                throw new InvalidDataException("Every road must belong to a route");

            var sites = new List<DeploymentSite>();
            var used = new HashSet<int>(routes.SelectMany(r => r.Nodes));
            foreach (var token in Items(obj, "sites", 8))
            {
                if (!(token is JObject o)) throw new InvalidDataException("Expected deployment site");
                string kind = Text(o, "kind");
                bool platform = kind == "platform";
                if (!platform && kind != "block") throw new InvalidDataException($"Unknown site type at {o.Path}");
                Fields(o, "id", "kind", "point", platform ? "range" : "holdTicks");
                int at = pointIds.Resolve(o["point"]);
                if (at == core || routes.Any(r => r.Nodes[0] == at) || sites.Any(s => s.Point == at)
                    || platform == used.Contains(at))
                    throw new InvalidDataException($"Site {o.Path} needs a free platform point or an interior blocking node");
                sites.Add(new DeploymentSite(siteIds.Add(o), at, platform ? SiteKind.Platform : SiteKind.Block,
                    platform ? StageDraft.InRange(Int(o, "range"), "range", 800, 50) : 0,
                    platform ? 0 : StageDraft.InRange(Int(o, "holdTicks"), "holdTicks", 300)));
                used.Add(at);
            }
            if (used.Count != points.Count) throw new InvalidDataException("Unused point");

            var waves = new List<Wave>();
            foreach (var token in Items(obj, "waves", 8))
            {
                var o = Fields(token, "delay", "groups");
                var groups = new List<SpawnGroup>();
                foreach (var entry in Items(o, "groups", 4))
                {
                    var g = Fields(entry, "route", "count", "interval", "delay");
                    groups.Add(new SpawnGroup(routeIds.Resolve(g["route"]), Int(g, "count"),
                        Int(g, "interval"), Int(g, "delay")));
                }
                waves.Add(new Wave(Int(o, "delay"), groups.AsReadOnly()));
            }

            var network = new RoadNetwork(nodes, roads.AsReadOnly(), routes.AsReadOnly(),
                sites.AsReadOnly(), waves.AsReadOnly(), core);
            if (!network.Fits(nodes)) throw new InvalidDataException("Overlapping points or platform too close to road");
            return network;
        }

        public static JObject Write(StageDraft draft)
        {
            var n = draft.Network;
            string Point(int i) => n.Points[i].Id;
            JObject Site(DeploymentSite s)
            {
                bool platform = s.Kind == SiteKind.Platform;
                return new JObject
                {
                    ["id"] = s.Id, ["kind"] = platform ? "platform" : "block", ["point"] = Point(s.Point),
                    [platform ? "range" : "holdTicks"] = platform ? s.Range : s.HoldTicks
                };
            }
            return new JObject
            {
                ["formatVersion"] = 2, ["id"] = draft.Id, ["title"] = draft.Title,
                ["width"] = draft.Width, ["height"] = draft.Height, ["health"] = draft.Health,
                ["travelTicks"] = draft.TravelTicks, ["core"] = Point(n.Core),
                ["points"] = new JArray(n.Points.Select(p => new JObject
                    { ["id"] = p.Id, ["x"] = p.Position.X, ["y"] = p.Position.Y })),
                ["roads"] = new JArray(n.Roads.Select(r => new JObject
                    { ["id"] = r.Id, ["from"] = Point(r.From), ["to"] = Point(r.To) })),
                ["routes"] = new JArray(n.Routes.Select(r => new JObject
                    { ["id"] = r.Id, ["roads"] = new JArray(r.Roads.Select(i => n.Roads[i].Id)) })),
                ["sites"] = new JArray(n.Sites.Select(Site)),
                ["waves"] = new JArray(n.Waves.Select(w => new JObject
                {
                    ["delay"] = w.Delay,
                    ["groups"] = new JArray(w.Groups.Select(g => new JObject
                    {
                        ["route"] = n.Routes[g.Route].Id, ["count"] = g.Count,
                        ["interval"] = g.Interval, ["delay"] = g.Delay
                    }))
                }))
            };
        }
    }
}
