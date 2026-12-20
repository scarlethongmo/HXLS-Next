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
            {
                string key = token is JObject row ? keys.FirstOrDefault(k => row[k] == null) ??
                    row.Properties().FirstOrDefault(p => !keys.Contains(p.Name))?.Name : null;
                throw Error(token, DraftProblemCode.InvalidData,
                    $"Expected fields {string.Join(", ", keys)} at {token.Path}", key: key);
            }
            return obj;
        }

        private static string Text(JObject obj, string key)
        {
            if (obj[key]?.Type != JTokenType.String)
                throw Error(obj, DraftProblemCode.InvalidData, $"Expected {key} string", key: key);
            return (string)obj[key];
        }

        private static int Int(JObject obj, string key)
        {
            var token = obj[key];
            if (token?.Type != JTokenType.Integer || !int.TryParse(token.ToString(), out var value))
                throw Error(obj, DraftProblemCode.InvalidData, $"Expected integer at {obj.Path}.{key}", key: key);
            return value;
        }

        private static int Bounded(JObject obj, string key, int max, int min = 1) =>
            StageDraft.InRange(Int(obj, key), key, max, min, obj[key].Path);

        private static JArray Items(JObject obj, string key, int max, int min = 1)
        {
            if (!(obj[key] is JArray a) || a.Count < min || a.Count > max)
                throw Error(obj, DraftProblemCode.InvalidData,
                    $"Expected {min} to {max} entries in {obj.Path}.{key}", key: key);
            return a;
        }

        // Only walk parents on rejection. Indices come from the input arrays, never exception text.
        private static InvalidDataException Error(JToken token, DraftProblemCode code, string message,
            string referenceId = null, string routeId = null, string key = null)
        {
            int wave = -1, group = -1;
            for (var item = token; item != null; item = item.Parent)
            {
                if (!(item.Parent is JArray array) || !(array.Parent is JProperty property)) continue;
                if (property.Name == "waves") wave = array.IndexOf(item);
                if (property.Name == "groups") group = array.IndexOf(item);
            }
            if (code == DraftProblemCode.InvalidData && wave >= 0)
                code = group >= 0 && (key == "pattern" || key == "seed")
                    ? DraftProblemCode.InvalidPattern : DraftProblemCode.InvalidGroup;
            string path = token.Path;
            if (key != null) path = token[key]?.Path ?? (path.Length == 0 ? key : path + "." + key);
            return new DraftProblem(code, routeId: routeId, fieldPath: path.Length == 0 ? null : path, referenceId: referenceId,
                waveIndex: wave, groupIndex: group).Error(message);
        }

        private sealed class Ids
        {
            private readonly Dictionary<string, int> index = new Dictionary<string, int>(StringComparer.Ordinal);

            public string Add(JObject obj)
            {
                string id = Text(obj, "id");
                if (id.Length > 32 || !Regex.IsMatch(id, @"\A[a-z][a-z0-9_-]*\z") || index.ContainsKey(id))
                    throw DraftProblem.Invalid(obj["id"].Path, $"Invalid or duplicate id at {obj.Path}");
                index.Add(id, index.Count);
                return id;
            }

            public int Resolve(JToken token)
            {
                if (token.Type != JTokenType.String || !index.TryGetValue((string)token, out int i))
                    throw Error(token, DraftProblemCode.UnknownReference, $"Unknown reference at {token.Path}",
                        token.Type == JTokenType.String ? (string)token : null);
                return i;
            }
        }

        private static List<Waypoint> Points(JObject obj, int width, int height, Ids pointIds, int min)
        {
            var points = new List<Waypoint>();
            foreach (var token in Items(obj, "points", RoadNetwork.MaxPoints, min))
            {
                var o = Fields(token, "id", "x", "y");
                int x = Bounded(o, "x", width * MapPosition.Scale - 50, 50);
                int y = Bounded(o, "y", height * MapPosition.Scale - 50, 50);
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
                    throw DraftProblem.Invalid(o.Path, $"Empty or duplicate road at {o.Path}");
                roads.Add(new Road(roadIds.Add(o), from, to));
            }
            return roads;
        }

        // Check the whole declaration before resolving any unit, so a missing pack
        // is not reported as the first unknown defender or enemy it would supply.
        public static IReadOnlyList<PackReference> ReadRequirements(JObject obj, UnitCatalog catalog)
        {
            var rows = Items(obj, "requires", 16);
            var declared = new List<PackReference>();
            foreach (var token in rows)
            {
                var row = Fields(token, "id", "version", "sha256");
                string id = Text(row, "id");
                if (!PackDefinition.ValidPackageId(id) ||
                    declared.Count > 0 && string.CompareOrdinal(declared[declared.Count - 1].Id, id) >= 0)
                    throw DraftProblem.Invalid(row["id"].Path, "Expected unique package ids in ordinal order");
                int version = Bounded(row, "version", int.MaxValue);
                string digest = Text(row, "sha256");
                if (!PackDefinition.ValidDigest(digest))
                    throw DraftProblem.Invalid(row["sha256"].Path, "Expected a lowercase SHA-256 digest");
                declared.Add(new PackReference(id, version, digest));
            }

            for (int i = 0; i < declared.Count; i++)
            {
                var expected = declared[i];
                var installed = catalog.Packages.FirstOrDefault(p => p.Id == expected.Id);
                InvalidDataException Reject(DraftProblemCode code) =>
                    new DraftProblem(code, fieldPath: rows[i].Path, referenceId: expected.Id,
                        expectedPackVersion: expected.Version)
                        .Error($"{code} at {rows[i].Path}: expected {expected.Id} version {expected.Version}");
                if (installed == null) throw Reject(DraftProblemCode.MissingPack);
                if (installed.Version != expected.Version) throw Reject(DraftProblemCode.PackVersionMismatch);
                if (installed.Sha256 != expected.Sha256) throw Reject(DraftProblemCode.PackDigestMismatch);
            }
            return declared;
        }

        public static void CheckRequirements(JObject obj, StageDraft draft, IReadOnlyList<PackReference> declared)
        {
            var used = draft.RequiredPackages;
            foreach (var pack in used)
            {
                if (declared.Any(p => p.Id == pack.Id)) continue;
                // Locate even an omitted transitive dependency at the original unit reference.
                var reference = obj["rules"]["defenders"].Concat(obj.SelectTokens("waves[*].groups[*].enemy"))
                    .First(t => draft.Catalog.Requirements(new[] { (string)t }).Any(p => p.Id == pack.Id));
                throw Error(reference, DraftProblemCode.UnknownReference,
                    $"Undeclared package {pack.Id} required by {reference.Path}", pack.Id);
            }
            for (int i = 0; i < declared.Count; i++)
                if (!used.Any(p => p.Id == declared[i].Id))
                    throw Error(obj["requires"][i], DraftProblemCode.InvalidData,
                        $"Unused package {declared[i].Id} at requires[{i}]", declared[i].Id);
        }

        public static StageRules ReadRules(JObject obj, UnitCatalog catalog)
        {
            if (!obj.ContainsKey("rules")) throw DraftProblem.Invalid("rules", "Missing stage rules");
            var row = Fields(obj["rules"], "initialBalance", "defenders");
            int balance = Bounded(row, "initialBalance", StageRules.MaxInitialBalance, 0);
            var ids = Items(row, "defenders", catalog.Defenders.Count);
            string Id(JToken token) => token.Type == JTokenType.String ? (string)token :
                throw DraftProblem.Invalid(token.Path, "Expected defender id string");
            var issue = StageRules.TryCreate(balance, ids.Select(Id), out var rules, out int index, catalog);
            if (issue == StageRuleIssue.UnknownDefender)
                throw Error(ids[index], DraftProblemCode.UnknownDefender,
                    $"Unknown defender at {ids[index].Path}", (string)ids[index]);
            if (issue != StageRuleIssue.None)
                throw DraftProblem.Invalid(ids[index].Path, $"Duplicate defender at {ids[index].Path}");
            return rules;
        }

        public static TutorialPlan ReadTutorial(JObject obj)
        {
            if (!obj.ContainsKey("tutorial")) throw DraftProblem.Invalid("tutorial", "Missing tutorial");
            var row = Fields(obj["tutorial"], "entry", "core", "platform", "ground",
                "briefing", "beacon", "guard", "block", "summary");
            string Anchor(string key) => row[key].Type == JTokenType.Null ? null : Text(row, key);
            var issue = TutorialPlan.TryCreate(Anchor("entry"), Anchor("core"), Anchor("platform"), Anchor("ground"),
                Text(row, "briefing"), Text(row, "beacon"), Text(row, "guard"), Text(row, "block"),
                Text(row, "summary"), out var plan, out var path);
            if (issue == TutorialEditIssue.InvalidId) throw DraftProblem.Invalid(path, $"Invalid local id at {path}");
            if (issue == TutorialEditIssue.InvalidNote)
                throw DraftProblem.Invalid(path, $"Expected up to {TutorialPlan.MaxNoteLength} Unicode scalars at {path} " +
                    "without controls, line separators, unpaired surrogates or U+FFFD");
            return plan;
        }

        public static IReadOnlyList<TriggerRule> ReadTriggers(JObject obj)
        {
            var rows = Items(obj, "triggers", TriggerRule.MaxRules, 0);
            if (!TriggerRule.TrySnapshot(rows.Select(ReadTrigger), out var rules, out var field))
                throw DraftProblem.Invalid(field, $"Invalid trigger at {field}");
            return rules;
        }

        private static TriggerRule ReadTrigger(JToken token)
        {
            var row = token is JObject item && item.ContainsKey("site")
                ? Fields(token, "id", "event", "site", "text", "pause", "highlight")
                : Fields(token, "id", "event", "text", "pause", "highlight");
            bool Flag(string key) => row[key].Type == JTokenType.Boolean ? (bool)row[key] :
                throw DraftProblem.Invalid(row[key].Path, $"Expected boolean at {row[key].Path}");
            var kind = Text(row, "event") switch
            {
                "started" => TriggerEvent.Started,
                "deployed" => TriggerEvent.Deployed,
                "hit" => TriggerEvent.Hit,
                "blocked" => TriggerEvent.Blocked,
                "income" => TriggerEvent.Income,
                "spawned" => TriggerEvent.Spawned,
                _ => throw DraftProblem.Invalid(row["event"].Path, "Unknown trigger event")
            };
            string site = row["site"] == null || row["site"].Type == JTokenType.Null ? null : Text(row, "site");
            return new TriggerRule(Text(row, "id"), kind, site, Text(row, "text"), Flag("pause"), Flag("highlight"));
        }

        private static string[] MapFields(JObject obj, int version, string[] keys)
        {
            if (version >= 8) keys = keys.Append("rules").ToArray();
            if (version == 9 || version >= 10 && obj.ContainsKey("tutorial")) keys = keys.Append("tutorial").ToArray();
            if (version >= 10) keys = keys.Append("triggers").ToArray();
            if (version == 11) keys = keys.Append("requires").ToArray();
            return keys;
        }

        public static RoadSketch ReadSketch(JObject obj, int width, int height, UnitCatalog catalog)
        {
            var keys = new[] { "formatVersion", "draftType", "id", "title", "width", "height", "travelTicks",
                "health", "points", "roads", "entrances", "core" };
            int version = Int(obj, "formatVersion");
            bool custom = version >= 8 ? obj.ContainsKey("routes") || obj.ContainsKey("waves") : version >= 4;
            keys = MapFields(obj, version, keys);
            if (custom) keys = keys.Concat(new[] { "routes", "waves" }).ToArray();
            bool manual = obj.ContainsKey("sites");
            Fields(obj, manual ? keys.Append("sites").ToArray() : keys);
            var ids = new Ids();
            var points = Points(obj, width, height, ids, 0);
            var roadIds = new Ids();
            var roads = Roads(obj, ids, roadIds, 0);
            var entrances = Items(obj, "entrances", RoadNetwork.MaxRoutes, 0).Select(ids.Resolve).ToList();
            int core = obj["core"].Type == JTokenType.Null ? -1 : ids.Resolve(obj["core"]);
            var issue = RoadSketch.Create(points, roads, entrances, core, width, height, out var sketch,
                manual ? Sites(obj, ids, roadIds) : null,
                custom ? ReadPlan(obj, points, roads, ids, roadIds, core, entrances, width, height, catalog) : null);
            if (issue != RouteIssue.None) throw new InvalidDataException($"Invalid road sketch: {issue}");
            return sketch;
        }

        private static List<DeploymentSite> Sites(JObject obj, Ids pointIds, Ids roadIds)
        {
            var sites = new List<DeploymentSite>();
            var siteIds = new Ids();
            bool legacy = Int(obj, "formatVersion") == 2;
            foreach (var token in Items(obj, "sites", RoadNetwork.MaxSites, 0))
            {
                if (!(token is JObject o)) throw DraftProblem.Invalid(token.Path, "Expected deployment site");
                string kind = Text(o, "kind");
                bool platform = kind == "platform";
                if (!platform && kind != (legacy ? "block" : "ground"))
                    throw DraftProblem.Invalid(o["kind"].Path, $"Unknown site type at {o.Path}");
                // v2 mixed combat stats into positions. Validate old input just
                // as strictly, then keep only the anchors for the current model.
                if (legacy)
                {
                    string field = platform ? "range" : "holdTicks";
                    Bounded(o, field, platform ? 800 : 300, platform ? 50 : 1);
                    o.Remove(field);
                }
                if (!platform && o.ContainsKey("road"))
                {
                    Fields(o, "id", "kind", "road", "along");
                    sites.Add(new DeploymentSite(siteIds.Add(o), -1, SiteKind.Ground, roadIds.Resolve(o["road"]),
                        Bounded(o, "along", DeploymentSite.AlongScale - 1)));
                    continue;
                }
                Fields(o, "id", "kind", "point");
                sites.Add(new DeploymentSite(siteIds.Add(o), pointIds.Resolve(o["point"]),
                    platform ? SiteKind.Platform : SiteKind.Ground));
            }
            return sites;
        }

        public static RoadNetwork Read(JObject obj, int width, int height, UnitCatalog catalog)
        {
            var keys = new[] { "formatVersion", "id", "title", "width", "height", "travelTicks", "health",
                "points", "roads", "routes", "core", "sites", "waves" };
            int version = Int(obj, "formatVersion");
            bool custom = version >= 8 ? obj.ContainsKey("entrances") : version >= 4;
            keys = MapFields(obj, version, keys);
            Fields(obj, custom ? keys.Append("entrances").ToArray() : keys);
            var pointIds = new Ids();
            var roadIds = new Ids();
            var points = Points(obj, width, height, pointIds, 1);
            int core = pointIds.Resolve(obj["core"]);
            var roads = Roads(obj, pointIds, roadIds, custom && version >= 6 ? 0 : 1);
            var entrances = custom ? Items(obj, "entrances", RoadNetwork.MaxRoutes).Select(pointIds.Resolve).ToList() : null;
            var plan = ReadPlan(obj, points, roads, pointIds, roadIds, core, entrances, width, height, catalog);
            entrances ??= plan.Routes.Select(r => r.Nodes[0]).Distinct().ToList();

            var sites = Sites(obj, pointIds, roadIds);
            var used = new HashSet<int>(roads.Select(r => r.From));
            used.UnionWith(roads.Select(r => r.To));
            if (custom)
            {
                var flightEntries = plan.Routes.Where(r => r.IsAir).Select(r => r.Nodes[0]).ToHashSet();
                ValidateNetwork(roads, entrances, core, flightEntries);
                used.UnionWith(flightEntries);
                used.Add(core);
            }
            for (int i = 0; i < sites.Count; i++)
            {
                var site = sites[i];
                if (site.Kind == SiteKind.Platform)
                {
                    if (!used.Add(site.Point))
                        throw DraftProblem.Invalid(obj["sites"][i]["point"].Path, "A platform needs a separate point");
                }
                else if (!site.OnRoad && !used.Contains(site.Point))
                    throw DraftProblem.Invalid(obj["sites"][i]["point"].Path, "A ground site must be on a road");
            }
            if (used.Count != points.Count)
            {
                int unused = Enumerable.Range(0, points.Count).First(i => !used.Contains(i));
                throw new DraftProblem(DraftProblemCode.InvalidData, pointId: points[unused].Id,
                    fieldPath: obj["points"][unused].Path).Error("Unused point");
            }

            var nodes = points.AsReadOnly();
            var network = new RoadNetwork(nodes, roads.AsReadOnly(), plan, sites.AsReadOnly(), core, entrances.AsReadOnly());
            if (!network.Fits(nodes)) throw new InvalidDataException("Overlapping points or platform too close to road");
            return network;
        }

        // In old networks, full route coverage guaranteed this. In v4 an unused
        // alternative is valid, but an isolated island or spur belongs in a sketch.
        private static void ValidateNetwork(List<Road> roads, List<int> entrances, int core, HashSet<int> flightEntries)
        {
            var reachable = new HashSet<int>(entrances);
            var towardCore = new HashSet<int> { core };
            bool changed;
            do
            {
                changed = false;
                foreach (var road in roads)
                {
                    if (reachable.Contains(road.From)) changed |= reachable.Add(road.To);
                    if (towardCore.Contains(road.To)) changed |= towardCore.Add(road.From);
                }
            } while (changed);
            if (entrances.Any(i => !towardCore.Contains(i) && !flightEntries.Contains(i)) ||
                roads.Any(r => r.From == core || !reachable.Contains(r.From) || !towardCore.Contains(r.To)))
                throw new InvalidDataException("Every network road must connect an entrance to the core");
        }

        private static RoadPlan ReadPlan(JObject obj, List<Waypoint> points, List<Road> roads,
            Ids pointIds, Ids roadIds, int core, List<int> entrances, int width, int height, UnitCatalog catalog)
        {
            bool custom = entrances != null;
            // A fixed network with inferred entrances keeps the v3 plan even with newer map fields.
            int version = custom ? Int(obj, "formatVersion") : 3;
            if (custom && (core < 0 || entrances.Contains(core) || entrances.Distinct().Count() != entrances.Count))
                throw DraftProblem.Invalid(core < 0 ? "core" : "entrances", "Invalid route entrances");
            var routeIds = new Ids();
            var nodes = points.AsReadOnly();
            var routes = new List<RoadRoute>();
            foreach (var token in Items(obj, "routes", RoadNetwork.MaxRoutes))
            {
                bool air = version >= 6 && token is JObject row && row.ContainsKey("air");
                var o = air ? Fields(token, "id", "name", "air") :
                    custom ? Fields(token, "id", "name", "roads") : Fields(token, "id", "roads");
                string id = routeIds.Add(o);
                string name = custom ? Text(o, "name") : id;
                if (!RoadPlan.ValidName(name) || routes.Any(r => r.Name == name))
                    throw DraftProblem.Invalid(o["name"]?.Path ?? o["id"].Path, $"Invalid route name at {o.Path}");
                RoadRoute route;
                if (air)
                {
                    var flight = Fields(o["air"], "entry", "controls");
                    int entry = pointIds.Resolve(flight["entry"]);
                    var controls = new List<MapPosition>();
                    foreach (var item in Items(flight, "controls", AirPath.MaxControls, 0))
                    {
                        var handle = Fields(item, "x", "y");
                        controls.Add(new MapPosition(
                            Bounded(handle, "x", width * MapPosition.Scale - 50, 50),
                            Bounded(handle, "y", height * MapPosition.Scale - 50, 50)));
                    }
                    try
                    {
                        route = new RoadRoute(id, name, entry, core, nodes, controls);
                    }
                    catch (InvalidDataException e)
                    {
                        throw DraftProblem.Invalid(flight["entry"].Path, e.Message);
                    }
                }
                else
                {
                    var path = Items(o, "roads", RoadNetwork.MaxSteps).Select(roadIds.Resolve).ToArray();
                    try
                    {
                        route = new RoadRoute(id, Array.AsReadOnly(path), roads, nodes, core, name);
                    }
                    catch (InvalidDataException e) when (DraftProblem.From(e) is DraftProblem step)
                    {
                        throw new DraftProblem(step.Code, roadId: step.RoadId, fieldPath: $"{o.Path}.{step.FieldPath}")
                            .Error(e.Message);
                    }
                }
                if (custom && !entrances.Contains(route.Nodes[0]))
                    throw DraftProblem.Invalid(air ? o["air"]["entry"].Path : o["roads"][0].Path,
                        $"Route {id} must start at an entrance");
                routes.Add(route);
            }
            if (!custom && routes.SelectMany(r => r.Roads).Distinct().Count() != roads.Count)
                throw DraftProblem.Invalid("roads", "Every road must belong to a route");

            var waves = new List<Wave>();
            foreach (var token in Items(obj, "waves", RoadPlan.MaxWaves))
            {
                var o = Fields(token, "delay", "groups");
                var groups = new List<SpawnGroup>();
                foreach (var entry in Items(o, "groups", RoadNetwork.MaxGroups))
                    groups.Add(ReadGroup(entry, routeIds, routes, version, catalog));
                int delay = Int(o, "delay");
                try
                {
                    waves.Add(new Wave(delay, groups.AsReadOnly()));
                }
                catch (InvalidDataException e)
                {
                    throw Error(o, DraftProblemCode.InvalidGroup, e.Message, key: DraftProblem.From(e)?.FieldPath);
                }
            }

            return new RoadPlan(routes.AsReadOnly(), waves.AsReadOnly(), custom);
        }

        private static SpawnGroup ReadGroup(JToken token, Ids routeIds, IReadOnlyList<RoadRoute> routes, int version,
            UnitCatalog catalog)
        {
            var pattern = SpawnPattern.Single;
            int seed = 0;
            JObject g;
            if (version < 5) g = Fields(token, "route", "count", "interval", "delay");
            else
            {
                if (!(token is JObject obj)) throw Error(token, DraftProblemCode.InvalidGroup, "Expected a group");
                pattern = Text(obj, "pattern") switch
                {
                    "single" => SpawnPattern.Single,
                    "pairs" => SpawnPattern.Pairs,
                    "alternating" => SpawnPattern.Alternating,
                    "scatter" => SpawnPattern.Scatter,
                    _ => throw Error(obj["pattern"], DraftProblemCode.InvalidPattern, $"Unknown pattern at {obj.Path}")
                };
                var keys = new[] { "route", "count", "interval", "delay", "pattern" };
                if (version >= 7) keys = keys.Append("enemy").ToArray();
                if (pattern == SpawnPattern.Scatter) keys = keys.Append("seed").ToArray();
                g = Fields(token, keys);
                if (pattern == SpawnPattern.Scatter) seed = Int(g, "seed");
            }

            int route = routeIds.Resolve(g["route"]);
            var path = routes[route];
            EnemyDefinition enemy;
            if (version < 7) enemy = EnemyCatalog.DefaultFor(path.IsAir);
            else if (!catalog.TryGetEnemy(Text(g, "enemy"), out enemy))
                throw Error(g["enemy"], DraftProblemCode.UnknownEnemy, $"Unknown enemy id at {g.Path}.enemy",
                    (string)g["enemy"], path.Id);
            if (enemy.Stats.IsAir != path.IsAir)
                throw Error(g["enemy"], DraftProblemCode.EnemyRouteMismatch,
                    $"Enemy {enemy.Id} cannot use {(path.IsAir ? "air" : "ground")} route {path.Id} at {g.Path}", routeId: path.Id);
            int count = Int(g, "count"), interval = Int(g, "interval"), delay = Int(g, "delay");
            try
            {
                return new SpawnGroup(route, count, interval, delay, enemy, pattern, seed);
            }
            catch (InvalidDataException e)
            {
                // Constructor checks own the ranges and the pattern-specific count rules.
                throw Error(g, DraftProblemCode.InvalidData, e.Message, routeId: path.Id,
                    key: DraftProblem.From(e)?.FieldPath);
            }
        }

        public static JObject Write(StageDraft draft)
        {
            var required = draft.RequiredPackages;
            var n = draft.Network;
            var sketch = draft.Sketch;
            var plan = draft.Plan;
            bool custom = plan?.IsCustom == true;
            // Older versions imply raider on roads and glider on flights. If any group
            // needs v7, write an explicit id on every group, including those defaults.
            var tutorial = draft.Tutorial;
            bool writeTriggers = required.Count != 0 || draft.Triggers.Count != 0;
            bool writeRules = writeTriggers || tutorial != null || !draft.Rules.IsDefault;
            int planVersion = !custom ? 3 : writeRules || plan.UsesNonDefaultEnemies ? 7 :
                plan.HasAir ? 6 : plan.UsesFormations ? 5 : 4;
            var points = n?.Points ?? sketch.Points;
            var roads = n?.Roads ?? sketch.Roads;
            string Point(int i) => points[i].Id;
            JObject Site(DeploymentSite s)
            {
                if (s.OnRoad)
                    return new JObject
                    {
                        ["id"] = s.Id, ["kind"] = "ground", ["road"] = roads[s.Road].Id,
                        ["along"] = s.Along
                    };
                bool platform = s.Kind == SiteKind.Platform;
                return new JObject
                {
                    ["id"] = s.Id, ["kind"] = platform ? "platform" : "ground", ["point"] = Point(s.Point)
                };
            }
            int core = n?.Core ?? sketch.Core;
            var doc = new JObject
            {
                ["formatVersion"] = required.Count != 0 ? 11 : writeTriggers ? 10 : tutorial != null ? 9 : writeRules ? 8 : planVersion,
                ["id"] = draft.Id, ["title"] = draft.Title,
                ["width"] = draft.Width, ["height"] = draft.Height, ["health"] = draft.Health,
                ["travelTicks"] = draft.TravelTicks, ["core"] = core < 0 ? null : Point(core),
                ["points"] = new JArray(points.Select(p => new JObject
                    { ["id"] = p.Id, ["x"] = p.Position.X, ["y"] = p.Position.Y })),
                ["roads"] = new JArray(roads.Select(r => new JObject
                    { ["id"] = r.Id, ["from"] = Point(r.From), ["to"] = Point(r.To) }))
            };
            if (required.Count != 0)
            {
                doc["requires"] = new JArray(required.Select(p => new JObject
                {
                    ["id"] = p.Id, ["version"] = p.Version, ["sha256"] = p.Sha256
                }));
            }
            if (writeRules)
            {
                doc["rules"] = new JObject
                {
                    ["initialBalance"] = draft.Rules.InitialBalance,
                    ["defenders"] = new JArray(draft.Rules.DefenderIds)
                };
            }
            if (tutorial != null)
            {
                doc["tutorial"] = new JObject
                {
                    ["entry"] = tutorial.EntryId, ["core"] = tutorial.CoreId,
                    ["platform"] = tutorial.PlatformSiteId, ["ground"] = tutorial.GroundSiteId,
                    ["briefing"] = tutorial.Briefing, ["beacon"] = tutorial.Beacon, ["guard"] = tutorial.Guard,
                    ["block"] = tutorial.Block, ["summary"] = tutorial.Summary
                };
            }
            if (writeTriggers)
            {
                doc["triggers"] = new JArray(draft.Triggers.Select(rule => new JObject
                {
                    ["id"] = rule.Id, ["event"] = rule.Event.ToString().ToLowerInvariant(),
                    ["site"] = rule.SiteId, ["text"] = rule.Text,
                    ["pause"] = rule.Pause, ["highlight"] = rule.Highlight
                }));
            }
            if (sketch != null)
            {
                doc["draftType"] = "sketch";
                doc["entrances"] = new JArray(sketch.Entrances.Select(Point));
                if (!sketch.AutomaticSites) doc["sites"] = new JArray(sketch.Sites.Select(Site));
                if (!custom) return doc;
            }
            else if (custom) doc["entrances"] = new JArray(n.Entrances.Select(Point));

            doc["routes"] = new JArray(plan.Routes.Select(r =>
            {
                var route = new JObject { ["id"] = r.Id };
                if (custom) route["name"] = r.Name;
                if (r.IsAir)
                    route["air"] = new JObject
                    {
                        ["entry"] = r.EntryId,
                        ["controls"] = new JArray(r.Air.Controls.Select(p => new JObject { ["x"] = p.X, ["y"] = p.Y }))
                    };
                else route["roads"] = new JArray(r.Roads.Select(i => roads[i].Id));
                return route;
            }));
            if (n != null) doc["sites"] = new JArray(n.Sites.Select(Site));
            JObject Group(SpawnGroup g)
            {
                var obj = new JObject
                {
                    ["route"] = plan.Routes[g.Route].Id, ["count"] = g.Count,
                    ["interval"] = g.Interval, ["delay"] = g.Delay
                };
                if (planVersion >= 7) obj["enemy"] = g.EnemyId;
                if (planVersion >= 5)
                    obj["pattern"] = g.Pattern switch
                    {
                        SpawnPattern.Single => "single",
                        SpawnPattern.Pairs => "pairs",
                        SpawnPattern.Alternating => "alternating",
                        SpawnPattern.Scatter => "scatter",
                        _ => throw new InvalidDataException("Unknown spawn pattern")
                    };
                if (g.Pattern == SpawnPattern.Scatter) obj["seed"] = g.Seed;
                return obj;
            }
            doc["waves"] = new JArray(plan.Waves.Select(w => new JObject
            {
                ["delay"] = w.Delay, ["groups"] = new JArray(w.Groups.Select(Group))
            }));
            return doc;
        }
    }
}
