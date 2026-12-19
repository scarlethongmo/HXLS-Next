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

        private static JArray Items(JObject obj, string key, int max, int min = 1)
        {
            if (!(obj[key] is JArray a) || a.Count < min || a.Count > max)
                throw new InvalidDataException($"Expected {min} to {max} entries in {obj.Path}.{key}");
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

        private static List<Waypoint> Points(JObject obj, int width, int height, Ids pointIds, int min)
        {
            var points = new List<Waypoint>();
            foreach (var token in Items(obj, "points", RoadNetwork.MaxPoints, min))
            {
                var o = Fields(token, "id", "x", "y");
                int x = StageDraft.InRange(Int(o, "x"), "x", width * MapPosition.Scale - 50, 50);
                int y = StageDraft.InRange(Int(o, "y"), "y", height * MapPosition.Scale - 50, 50);
                points.Add(new Waypoint(pointIds.Add(o), new MapPosition(x, y)));
            }
            return points;
        }

        private static List<Road> Roads(JObject obj, Ids pointIds, Ids roadIds, int min)
        {
            var roads = new List<Road>();
            foreach (var token in Items(obj, "roads", RoadNetwork.MaxRoads, min))
            {
                var o = Fields(token, "id", "from", "to");
                int from = pointIds.Resolve(o["from"]), to = pointIds.Resolve(o["to"]);
                if (from == to || roads.Any(r => r.From == from && r.To == to))
                    throw new InvalidDataException($"Empty or duplicate road at {o.Path}");
                roads.Add(new Road(roadIds.Add(o), from, to));
            }
            return roads;
        }

        public static RoadSketch ReadSketch(JObject obj, int width, int height)
        {
            var keys = new[] { "formatVersion", "draftType", "id", "title", "width", "height", "travelTicks",
                "health", "points", "roads", "entrances", "core" };
            bool manual = obj.ContainsKey("sites");
            Fields(obj, manual ? keys.Append("sites").ToArray() : keys);
            var ids = new Ids();
            var points = Points(obj, width, height, ids, 0);
            var roadIds = new Ids();
            var roads = Roads(obj, ids, roadIds, 0);
            var entrances = Items(obj, "entrances", RoadNetwork.MaxRoutes, 0).Select(ids.Resolve).ToList();
            int core = obj["core"].Type == JTokenType.Null ? -1 : ids.Resolve(obj["core"]);
            var issue = RoadSketch.Create(points, roads, entrances, core, width, height, out var sketch,
                manual ? Sites(obj, ids, roadIds) : null);
            if (issue != RouteIssue.None) throw new InvalidDataException($"Invalid road sketch: {issue}");
            return sketch;
        }

        private static List<DeploymentSite> Sites(JObject obj, Ids pointIds, Ids roadIds)
        {
            var sites = new List<DeploymentSite>();
            var siteIds = new Ids();
            foreach (var token in Items(obj, "sites", RoadNetwork.MaxSites, 0))
            {
                if (!(token is JObject o)) throw new InvalidDataException("Expected deployment site");
                string kind = Text(o, "kind");
                bool platform = kind == "platform";
                if (!platform && kind != "block") throw new InvalidDataException($"Unknown site type at {o.Path}");
                if (!platform && o.ContainsKey("road"))
                {
                    Fields(o, "id", "kind", "road", "along", "holdTicks");
                    sites.Add(new DeploymentSite(siteIds.Add(o), -1, SiteKind.Block, 0,
                        StageDraft.InRange(Int(o, "holdTicks"), "holdTicks", DeploymentSite.MaxHold),
                        roadIds.Resolve(o["road"]),
                        StageDraft.InRange(Int(o, "along"), "along", DeploymentSite.AlongScale - 1)));
                    continue;
                }
                Fields(o, "id", "kind", "point", platform ? "range" : "holdTicks");
                int at = pointIds.Resolve(o["point"]);
                sites.Add(new DeploymentSite(siteIds.Add(o), at, platform ? SiteKind.Platform : SiteKind.Block,
                    platform ? StageDraft.InRange(Int(o, "range"), "range", DeploymentSite.MaxRange, DeploymentSite.MinRange) : 0,
                    platform ? 0 : StageDraft.InRange(Int(o, "holdTicks"), "holdTicks", DeploymentSite.MaxHold)));
            }
            return sites;
        }

        public static RoadNetwork Read(JObject obj, int width, int height)
        {
            Fields(obj, "formatVersion", "id", "title", "width", "height", "travelTicks", "health",
                "points", "roads", "routes", "core", "sites", "waves");
            var pointIds = new Ids();
            var roadIds = new Ids();
            var routeIds = new Ids();
            var points = Points(obj, width, height, pointIds, 1);
            int core = pointIds.Resolve(obj["core"]);
            var roads = Roads(obj, pointIds, roadIds, 1);
            var routes = new List<RoadRoute>();
            var nodes = points.AsReadOnly();
            foreach (var token in Items(obj, "routes", RoadNetwork.MaxRoutes))
            {
                var o = Fields(token, "id", "roads");
                var path = Items(o, "roads", RoadNetwork.MaxSteps).Select(roadIds.Resolve).ToArray();
                routes.Add(new RoadRoute(routeIds.Add(o), Array.AsReadOnly(path), roads, nodes, core));
            }
            if (routes.SelectMany(r => r.Roads).Distinct().Count() != roads.Count)
                throw new InvalidDataException("Every road must belong to a route");

            var sites = Sites(obj, pointIds, roadIds);
            var used = new HashSet<int>(routes.SelectMany(r => r.Nodes));
            foreach (var site in sites)
            {
                if (site.Kind == SiteKind.Platform)
                {
                    if (!used.Add(site.Point)) throw new InvalidDataException("A platform needs a separate point");
                }
                else if (!site.OnRoad && !used.Contains(site.Point)) throw new InvalidDataException("A block must be on a route");
            }
            if (used.Count != points.Count) throw new InvalidDataException("Unused point");

            var waves = new List<Wave>();
            foreach (var token in Items(obj, "waves", 8))
            {
                var o = Fields(token, "delay", "groups");
                var groups = new List<SpawnGroup>();
                foreach (var entry in Items(o, "groups", RoadNetwork.MaxGroups))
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
            var sketch = draft.Sketch;
            var points = n?.Points ?? sketch.Points;
            var roads = n?.Roads ?? sketch.Roads;
            string Point(int i) => points[i].Id;
            JObject Site(DeploymentSite s)
            {
                if (s.OnRoad)
                    return new JObject
                    {
                        ["id"] = s.Id, ["kind"] = "block", ["road"] = roads[s.Road].Id,
                        ["along"] = s.Along, ["holdTicks"] = s.HoldTicks
                    };
                bool platform = s.Kind == SiteKind.Platform;
                return new JObject
                {
                    ["id"] = s.Id, ["kind"] = platform ? "platform" : "block", ["point"] = Point(s.Point),
                    [platform ? "range" : "holdTicks"] = platform ? s.Range : s.HoldTicks
                };
            }
            int core = n?.Core ?? sketch.Core;
            var doc = new JObject
            {
                ["formatVersion"] = 2, ["id"] = draft.Id, ["title"] = draft.Title,
                ["width"] = draft.Width, ["height"] = draft.Height, ["health"] = draft.Health,
                ["travelTicks"] = draft.TravelTicks, ["core"] = core < 0 ? null : Point(core),
                ["points"] = new JArray(points.Select(p => new JObject
                    { ["id"] = p.Id, ["x"] = p.Position.X, ["y"] = p.Position.Y })),
                ["roads"] = new JArray(roads.Select(r => new JObject
                    { ["id"] = r.Id, ["from"] = Point(r.From), ["to"] = Point(r.To) }))
            };
            if (sketch != null)
            {
                doc["draftType"] = "sketch";
                doc["entrances"] = new JArray(sketch.Entrances.Select(Point));
                if (!sketch.AutomaticSites) doc["sites"] = new JArray(sketch.Sites.Select(Site));
                return doc;
            }
            doc["routes"] = new JArray(n.Routes.Select(r => new JObject
                { ["id"] = r.Id, ["roads"] = new JArray(r.Roads.Select(i => roads[i].Id)) }));
            doc["sites"] = new JArray(n.Sites.Select(Site));
            doc["waves"] = new JArray(n.Waves.Select(w => new JObject
            {
                ["delay"] = w.Delay,
                ["groups"] = new JArray(w.Groups.Select(g => new JObject
                {
                    ["route"] = n.Routes[g.Route].Id, ["count"] = g.Count,
                    ["interval"] = g.Interval, ["delay"] = g.Delay
                }))
            }));
            return doc;
        }
    }
}
