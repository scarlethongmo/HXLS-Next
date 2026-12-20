using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Hxls.Content
{
    public enum RouteIssue { None, Outside, Repeated, Gap, NoSpace, Overlap, Protected, HasCore, Direction,
        GroundAnchor, PlatformLinked, SiteLimit, SiteOccupied, Clearance, MarkerSpacing, RoadInUse }

    // A draft can be a grid path, a fully authored road stage, or a work-in-progress road sketch.
    // Each edit creates a new value, so a running game can safely share an older one.
    public sealed class StageDraft
    {
        public const int MinSize = 2, MaxSize = 32, MaxTitle = 48;
        public const int MaxWave = 100, MaxInterval = 300, MaxTravel = 120, MaxHealth = 100;
        public string Id { get; }
        public string Title { get; }
        public int Width { get; }
        public int Height { get; }
        public IReadOnlyList<int> Route { get; }
        public int WaveSize { get; }
        public int SpawnInterval { get; }
        public int TravelTicks { get; }
        public int Health { get; }
        public UnitCatalog Catalog { get; }
        public StageRules Rules { get; }
        public TutorialPlan Tutorial { get; }
        public IReadOnlyList<TriggerRule> Triggers { get; }
        public RoadNetwork Network { get; }
        public RoadSketch Sketch { get; }
        public RoadPlan Plan => Network?.Plan ?? Sketch?.Plan;
        public bool IsGrid => Network == null && Sketch == null;
        public bool IsPlayable => LayoutReady && DraftDiagnostics.Inspect(this).Count == 0;
        internal bool LayoutReady => Network != null ? Network.Sites.Count > 0 : Sketch?.Preview != null || Route.Count >= 2;
        // Only authored sites belong to an edit. Suggested sites live in the compiled preview.
        public IReadOnlyList<DeploymentSite> Sites => Network?.Sites ?? Sketch?.Sites ?? Array.Empty<DeploymentSite>();
        public MapPosition SitePosition(int index) => Sites[index].Position(
            Network?.Points ?? Sketch.Points, Network?.Roads ?? Sketch.Roads);
        public int UnitCount => Network?.UnitCount ?? Sketch?.Preview?.UnitCount ?? WaveSize;

        public static StageDraft BlankRoads(string id, string title, int width, int height) =>
            new StageDraft(id, title, width, height, 16, 3, null, RoadSketch.Empty);

        public StageDraft(string id, string title, int width, int height, IEnumerable<int> route = null,
            int waveSize = 8, int spawnInterval = 40, int travelTicks = 16, int health = 3)
            : this(UnitCatalog.BuiltIn, id, title, width, height, route, waveSize, spawnInterval, travelTicks, health) { }

        private StageDraft(UnitCatalog catalog, string id, string title, int width, int height, IEnumerable<int> route,
            int waveSize, int spawnInterval, int travelTicks, int health)
            : this(id, title, width, height, travelTicks, health, null, catalog: catalog)
        {
            WaveSize = InRange(waveSize, "waveSize", MaxWave);
            SpawnInterval = InRange(spawnInterval, "spawnInterval", MaxInterval);
            var path = new List<int>();
            var seen = new HashSet<int>();
            foreach (int cell in route ?? Array.Empty<int>())
            {
                var issue = CheckNext(path, seen, cell);
                if (issue != RouteIssue.None)
                    throw DraftProblem.Invalid($"route[{path.Count}]", $"route[{path.Count}] (cell {cell}): {issue}");
                path.Add(cell);
                seen.Add(cell);
            }
            Route = path.AsReadOnly();
        }

        private StageDraft(string id, string title, int width, int height, int travelTicks, int health,
            RoadNetwork network, RoadSketch sketch = null, StageRules rules = null,
            TutorialPlan tutorial = null, IReadOnlyList<TriggerRule> triggers = null,
            UnitCatalog catalog = null, StageDraft previous = null)
        {
            if (id == null || id.Length > 96 || !Regex.IsMatch(id, @"\A[a-z][a-z0-9_.-]*:[a-z][a-z0-9_.-]*\z"))
                throw DraftProblem.Invalid("id", "id must be a namespace:slug (max 96 characters)");
            if (string.IsNullOrWhiteSpace(title) || title.Length > MaxTitle)
                throw DraftProblem.Invalid("title", $"title must contain 1 to {MaxTitle} characters");
            Id = id;
            Title = title;
            Width = InRange(width, "width", MaxSize, MinSize);
            Height = InRange(height, "height", MaxSize, MinSize);
            TravelTicks = InRange(travelTicks, "travelTicks", MaxTravel);
            Health = InRange(health, "health", MaxHealth);
            Catalog = previous?.Catalog ?? catalog ?? UnitCatalog.BuiltIn;
            Rules = rules ?? StageRules.Default;
            Network = network;
            Sketch = sketch;
            Triggers = previous?.Triggers ?? triggers ?? Array.Empty<TriggerRule>();
            Tutorial = previous?.Tutorial?.AfterEdit(previous, this) ?? tutorial;
            Route = Array.Empty<int>();
        }

        internal static int InRange(int value, string key, int max, int min = 1, string fieldPath = null)
        {
            if (value < min || value > max)
                throw DraftProblem.Invalid(fieldPath ?? key, $"{key} must be an integer in [{min}, {max}]");
            return value;
        }

        internal RouteIssue CheckNext(List<int> path, HashSet<int> seen, int cell)
        {
            if (cell < 0 || cell >= Width * Height) return RouteIssue.Outside;
            if (seen.Contains(cell)) return RouteIssue.Repeated;
            if (path.Count >= Width * Height - 2) return RouteIssue.NoSpace;
            if (path.Count > 0)
            {
                int prev = path[path.Count - 1];
                int distance = Math.Abs(cell % Width - prev % Width) + Math.Abs(cell / Width - prev / Width);
                if (distance != 1) return RouteIssue.Gap;
            }
            return RouteIssue.None;
        }

        public StageDraft WithRoute(IEnumerable<int> route) =>
            !IsGrid ? throw new InvalidOperationException("Use waypoint editing for road maps") :
            new StageDraft(Catalog, Id, Title, Width, Height, route, WaveSize, SpawnInterval, TravelTicks, Health);

        public StageDraft WithSettings(string title, int waveSize, int spawnInterval, int travelTicks, int health) =>
            !IsGrid ? throw new InvalidOperationException("Use road settings for road maps") :
            new StageDraft(Catalog, Id, title, Width, Height, Route, waveSize, spawnInterval, travelTicks, health);

        internal PointKind? PointRole(string id)
        {
            if (id == null) return null;
            var points = Network?.Points ?? Sketch.Points;
            for (int i = 0; i < points.Count; i++)
            {
                if (points[i].Id != id) continue;
                if (i == (Network?.Core ?? Sketch.Core)) return PointKind.Core;
                return (Network?.Entrances ?? Sketch.Entrances).Contains(i) ? PointKind.Entrance : PointKind.Waypoint;
            }
            return null;
        }

        internal SiteKind? SiteRole(string id)
        {
            if (id != null)
                for (int i = 0; i < Sites.Count; i++)
                    if (Sites[i].Id == id) return Sites[i].Kind;
            return null;
        }

        internal StageDraft WithTriggers(IReadOnlyList<TriggerRule> triggers) =>
            new StageDraft(Id, Title, Width, Height, TravelTicks, Health, Network, Sketch, Rules, Tutorial, triggers, Catalog);

        internal StageDraft WithTutorial(TutorialPlan tutorial) =>
            new StageDraft(Id, Title, Width, Height, TravelTicks, Health, Network, Sketch, Rules, tutorial, Triggers, Catalog);

        internal StageDraft WithNetwork(RoadNetwork network, string title, int travelTicks, int health) =>
            new StageDraft(Id, title, Width, Height, travelTicks, health, network, rules: Rules, previous: this);

        internal StageDraft WithSketch(RoadSketch sketch, string title, int travelTicks, int health) =>
            new StageDraft(Id, title, Width, Height, travelTicks, health, null, sketch, Rules, previous: this);

        internal StageDraft WithRules(StageRules rules) =>
            new StageDraft(Id, Title, Width, Height, TravelTicks, Health, Network, Sketch, rules, Tutorial, Triggers, Catalog);

        internal IReadOnlyList<PackReference> RequiredPackages => Catalog.Requirements(Rules.DefenderIds.Concat(
            Plan?.Waves.SelectMany(w => w.Groups).Select(g => g.EnemyId) ?? Enumerable.Empty<string>()));

        public StageDraft WithCatalog(UnitCatalog catalog)
        {
            if (catalog == null) throw new ArgumentNullException(nameof(catalog));
            if (catalog == Catalog) return this;
            if (RequiredPackages.Count != 0)
                throw new InvalidOperationException("Cannot rebind a draft referencing external units.");
            return CopyAs(Id, Title, catalog);
        }

        public StageDraft CopyAs(string id) => CopyAs(id, Title);

        public StageDraft CopyAs(string id, string title) => CopyAs(id, title, Catalog);

        private StageDraft CopyAs(string id, string title, UnitCatalog catalog) =>
            !IsGrid ? new StageDraft(id, title, Width, Height, TravelTicks, Health, Network, Sketch, Rules, Tutorial, Triggers, catalog) :
            new StageDraft(catalog, id, title, Width, Height, Route, WaveSize, SpawnInterval, TravelTicks, Health);

        public string ToJson() => !IsGrid ? RoadJson.Write(this).ToString(Formatting.Indented) : new JObject
        {
            ["formatVersion"] = 1, ["id"] = Id, ["title"] = Title, ["width"] = Width,
            ["height"] = Height, ["route"] = new JArray(Route), ["waveSize"] = WaveSize,
            ["spawnInterval"] = SpawnInterval, ["travelTicks"] = TravelTicks, ["health"] = Health
        }.ToString(Formatting.Indented);

        public static bool TryParse(string json, out StageDraft draft) => TryParse(json, out draft, out _);

        public static bool TryParse(string json, out StageDraft draft, out int sourceVersion) =>
            TryParse(json ?? throw new ArgumentNullException(nameof(json)), out draft, out sourceVersion, out _);

        public static bool TryParse(string json, out StageDraft draft, out int sourceVersion, out DraftProblem problem) =>
            TryParse(json, UnitCatalog.BuiltIn, out draft, out sourceVersion, out problem);

        public static bool TryParse(string json, UnitCatalog catalog, out StageDraft draft, out int sourceVersion,
            out DraftProblem problem)
        {
            try
            {
                draft = Parse(json ?? string.Empty, catalog, out sourceVersion);
                problem = null;
                return true;
            }
            catch (Exception e) when (e is JsonException || e is InvalidDataException)
            {
                problem = DraftProblem.From(e) ?? (e is JsonException
                    ? JsonProblem((e as JsonReaderException)?.Path)
                    : new DraftProblem(DraftProblemCode.InvalidData));
                draft = null;
                sourceVersion = 0;
                return false;
            }
        }

        private static DraftProblem JsonProblem(string path)
        {
            // Syntax failures can occur before a token tree exists.
            var match = Regex.Match(path ?? "", @"^waves\[(\d+)\](?:\.groups\[(\d+)\])?");
            int wave = int.TryParse(match.Groups[1].Value, out var w) ? w : -1;
            int group = int.TryParse(match.Groups[2].Value, out var g) ? g : -1;
            return new DraftProblem(DraftProblemCode.InvalidJson, fieldPath: string.IsNullOrEmpty(path) ? null : path,
                waveIndex: wave, groupIndex: group);
        }

        public static StageDraft Parse(string json) => Parse(json, UnitCatalog.BuiltIn);

        public static StageDraft Parse(string json, UnitCatalog catalog) => Parse(json, catalog, out _);

        // A failed value read can leave TokenType at the previous property name.
        // Count only successfully read keys. JObject still rejects duplicates elsewhere.
        private sealed class StageReader : JsonTextReader
        {
            private readonly HashSet<string> sections = new HashSet<string>(StringComparer.Ordinal);
            private HashSet<string> fields;
            private bool readingRows;

            public StageReader(string json) : base(new StringReader(json))
            {
                DateParseHandling = DateParseHandling.None;
                MaxDepth = 8;
            }

            public override bool Read()
            {
                if (!base.Read()) return false;
                if (readingRows && Depth == 2 && TokenType == JsonToken.StartObject)
                    fields = new HashSet<string>(StringComparer.Ordinal);
                if (TokenType != JsonToken.PropertyName) return true;
                string key = (string)Value;
                if (Depth == 1)
                {
                    fields = null;
                    readingRows = key == "triggers" || key == "requires";
                    if (key != "rules" && key != "tutorial" && !readingRows) return true;
                    if (!sections.Add(key)) throw DraftProblem.Invalid(Path, $"Duplicate field at {Path}");
                    if (!readingRows) fields = new HashSet<string>(StringComparer.Ordinal);
                }
                else if (Depth == (readingRows ? 3 : 2) && fields != null && !fields.Add(key))
                    throw DraftProblem.Invalid(Path, $"Duplicate field at {Path}");
                return true;
            }
        }

        private static StageDraft Parse(string json, UnitCatalog catalog, out int sourceVersion)
        {
            if (catalog == null) throw new ArgumentNullException(nameof(catalog));
            using var reader = new StageReader(json);
            var obj = JObject.Load(reader, new JsonLoadSettings
            {
                DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error
            });
            if (reader.Read()) throw JsonProblem(reader.Path).Error("Unexpected data following stage");
            int Number(string key)
            {
                if (obj[key]?.Type != JTokenType.Integer || !int.TryParse(obj[key].ToString(), out var value))
                    throw DraftProblem.Invalid(key, $"{key} must be an integer");
                return value;
            }
            string Text(string key) => obj[key]?.Type == JTokenType.String ? (string)obj[key] : "";
            int version = Number("formatVersion");
            sourceVersion = version;
            if (version >= 1 && version <= 7 && obj.ContainsKey("rules"))
                throw DraftProblem.Invalid("rules", "Stage rules require formatVersion 8");
            if (version >= 1 && version <= 8 && obj.ContainsKey("tutorial"))
                throw DraftProblem.Invalid("tutorial", "Tutorial requires formatVersion 9");
            if (version >= 1 && version <= 9 && obj.ContainsKey("triggers"))
                throw DraftProblem.Invalid("triggers", "Triggers require formatVersion 10");
            if (version >= 1 && version <= 10 && obj.ContainsKey("requires"))
                throw DraftProblem.Invalid("requires", "Package references require formatVersion 11");
            // A version-only bump to v10 is still an unsupported format.
            if ((version >= 2 && version <= 9) || (version == 10 && obj.ContainsKey("triggers")) || version == 11)
            {
                int width = InRange(Number("width"), "width", MaxSize, MinSize);
                int height = InRange(Number("height"), "height", MaxSize, MinSize);
                // Legacy files resolve only built-ins. An editor may still select installed units after opening.
                var definitions = version == 11 ? catalog : UnitCatalog.BuiltIn;
                var required = version == 11 ? RoadJson.ReadRequirements(obj, catalog) : null;
                var rules = version >= 8 ? RoadJson.ReadRules(obj, definitions) : StageRules.Default;
                var tutorial = version == 9 || obj.ContainsKey("tutorial") ? RoadJson.ReadTutorial(obj) : null;
                var triggers = version >= 10 ? RoadJson.ReadTriggers(obj) : null;
                bool sketch = Text("draftType") == "sketch";
                var draft = new StageDraft(Text("id"), Text("title"), width, height, Number("travelTicks"), Number("health"),
                    sketch ? null : RoadJson.Read(obj, width, height, definitions),
                    sketch ? RoadJson.ReadSketch(obj, width, height, definitions) : null, rules, tutorial, triggers, catalog);
                if (required != null) RoadJson.CheckRequirements(obj, draft, required);
                return draft;
            }
            if (version != 1)
                throw new DraftProblem(DraftProblemCode.UnsupportedVersion, fieldPath: "formatVersion")
                    .Error("Unsupported formatVersion");
            if (obj.Count != 10) throw new InvalidDataException("Expected the 10 fields of formatVersion 1");
            if (!(obj["route"] is JArray cells) || cells.Count > MaxSize * MaxSize - 2)
                throw DraftProblem.Invalid("route", "Expected a bounded route array");
            var route = new List<int>();
            foreach (var token in cells)
            {
                if (token.Type != JTokenType.Integer || !int.TryParse(token.ToString(), out var cell))
                    throw DraftProblem.Invalid(token.Path, $"route[{route.Count}] must be an integer");
                route.Add(cell);
            }
            return new StageDraft(catalog, Text("id"), Text("title"), Number("width"), Number("height"), route,
                Number("waveSize"), Number("spawnInterval"), Number("travelTicks"), Number("health"));
        }
    }
}
