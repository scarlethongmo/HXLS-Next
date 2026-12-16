using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Hxls.Content
{
    public enum RouteIssue { None, Outside, Repeated, Gap, NoSpace }

    // A draft may have an empty path or just an inlet. All other v1 rules still apply.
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
        public bool IsPlayable => Route.Count >= 2;

        public StageDraft(string id, string title, int width, int height, IEnumerable<int> route = null,
            int waveSize = 8, int spawnInterval = 40, int travelTicks = 16, int health = 3)
        {
            if (id == null || id.Length > 96 || !Regex.IsMatch(id, @"\A[a-z][a-z0-9_.-]*:[a-z][a-z0-9_.-]*\z"))
                throw new InvalidDataException("id must be a namespace:slug (max 96 characters)");
            if (string.IsNullOrWhiteSpace(title) || title.Length > MaxTitle)
                throw new InvalidDataException($"title must contain 1 to {MaxTitle} characters");
            Id = id;
            Title = title;
            Width = InRange(width, "width", MaxSize, MinSize);
            Height = InRange(height, "height", MaxSize, MinSize);
            WaveSize = InRange(waveSize, "waveSize", MaxWave);
            SpawnInterval = InRange(spawnInterval, "spawnInterval", MaxInterval);
            TravelTicks = InRange(travelTicks, "travelTicks", MaxTravel);
            Health = InRange(health, "health", MaxHealth);
            var path = new List<int>();
            var seen = new HashSet<int>();
            foreach (int cell in route ?? Array.Empty<int>())
            {
                var issue = CheckNext(path, seen, cell);
                if (issue != RouteIssue.None)
                    throw new InvalidDataException($"route[{path.Count}] (cell {cell}): {issue}");
                path.Add(cell);
                seen.Add(cell);
            }
            Route = path.AsReadOnly();
        }

        private static int InRange(int value, string key, int max, int min = 1)
        {
            if (value < min || value > max)
                throw new InvalidDataException($"{key} must be an integer in [{min}, {max}]");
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
            new StageDraft(Id, Title, Width, Height, route, WaveSize, SpawnInterval, TravelTicks, Health);

        public StageDraft WithSettings(string title, int waveSize, int spawnInterval, int travelTicks, int health) =>
            new StageDraft(Id, title, Width, Height, Route, waveSize, spawnInterval, travelTicks, health);

        public StageDraft CopyAs(string id) =>
            new StageDraft(id, Title, Width, Height, Route, WaveSize, SpawnInterval, TravelTicks, Health);

        public string ToJson() => new JObject
        {
            ["formatVersion"] = 1, ["id"] = Id, ["title"] = Title, ["width"] = Width,
            ["height"] = Height, ["route"] = new JArray(Route), ["waveSize"] = WaveSize,
            ["spawnInterval"] = SpawnInterval, ["travelTicks"] = TravelTicks, ["health"] = Health
        }.ToString(Formatting.Indented);

        public static bool TryParse(string json, out StageDraft draft)
        {
            try
            {
                draft = Parse(json);
                return true;
            }
            catch (Exception e) when (e is JsonException || e is InvalidDataException)
            {
                draft = null;
                return false;
            }
        }

        public static StageDraft Parse(string json)
        {
            using var reader = new JsonTextReader(new StringReader(json))
            {
                DateParseHandling = DateParseHandling.None, MaxDepth = 8
            };
            var obj = JObject.Load(reader, new JsonLoadSettings
            {
                DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error
            });
            if (reader.Read()) throw new InvalidDataException("Unexpected data following stage");
            if (obj.Count != 10) throw new InvalidDataException("Expected the 10 fields of formatVersion 1");
            int Number(string key)
            {
                if (obj[key]?.Type != JTokenType.Integer || !int.TryParse(obj[key].ToString(), out var value))
                    throw new InvalidDataException($"{key} must be an integer");
                return value;
            }
            string Text(string key) => obj[key]?.Type == JTokenType.String ? (string)obj[key] : "";
            if (Number("formatVersion") != 1) throw new InvalidDataException("Expected formatVersion 1");
            if (!(obj["route"] is JArray cells) || cells.Count > MaxSize * MaxSize - 2)
                throw new InvalidDataException("Expected a bounded route array");
            var route = new List<int>();
            foreach (var token in cells)
            {
                if (token.Type != JTokenType.Integer || !int.TryParse(token.ToString(), out var cell))
                    throw new InvalidDataException($"route[{route.Count}] must be an integer");
                route.Add(cell);
            }
            return new StageDraft(Text("id"), Text("title"), Number("width"), Number("height"), route,
                Number("waveSize"), Number("spawnInterval"), Number("travelTicks"), Number("health"));
        }
    }
}
