using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Hxls.Content
{
    // A validated, immutable snapshot. Authoring tools can discard a failed import.
    public sealed class Stage
    {
        public string Id { get; }
        public string Title { get; }
        public int Width { get; }
        public int Height { get; }
        public IReadOnlyList<int> Route { get; }
        public int WaveSize { get; }
        public int SpawnInterval { get; }
        public int TravelTicks { get; }
        public int Health { get; }

        private Stage(JObject obj)
        {
            int Number(string key, int min, int max)
            {
                var token = obj[key];
                if (token?.Type != JTokenType.Integer || !int.TryParse(token.ToString(), out var value)
                    || value < min || value > max)
                    throw new InvalidDataException($"{key} must be an integer in [{min}, {max}]");
                return value;
            }

            Number("formatVersion", 1, 1);
            Id = obj["id"]?.Type == JTokenType.String ? (string)obj["id"] : "";
            if (!Regex.IsMatch(Id, @"\A[a-z][a-z0-9_.-]*:[a-z][a-z0-9_.-]*\z") || Id.Length > 96)
                throw new InvalidDataException("id must be a namespace:slug (max 96 characters)");
            Title = obj["title"]?.Type == JTokenType.String ? (string)obj["title"] : "";
            if (string.IsNullOrWhiteSpace(Title) || Title.Length > 48)
                throw new InvalidDataException("title must contain 1 to 48 characters");
            Width = Number("width", 2, 32);
            Height = Number("height", 2, 32);
            WaveSize = Number("waveSize", 1, 100);
            SpawnInterval = Number("spawnInterval", 1, 300);
            TravelTicks = Number("travelTicks", 1, 120);
            Health = Number("health", 1, 100);
            if (!(obj["route"] is JArray cells) || cells.Count < 2 || cells.Count > Width * Height - 2)
                throw new InvalidDataException("route needs two or more cells and must leave two build sites");
            var path = new List<int>();
            var seen = new HashSet<int>();
            foreach (var token in cells)
            {
                if (token.Type != JTokenType.Integer || !int.TryParse(token.ToString(), out var cell)
                    || cell < 0 || cell >= Width * Height || !seen.Add(cell))
                    throw new InvalidDataException($"route[{path.Count}] is outside the grid or repeated");
                if (path.Count > 0)
                {
                    var prev = path[path.Count - 1];
                    var distance = Math.Abs(cell % Width - prev % Width) + Math.Abs(cell / Width - prev / Width);
                    if (distance != 1)
                        throw new InvalidDataException($"route[{path.Count}] must join the previous cell by an edge");
                }
                path.Add(cell);
            }
            Route = path.AsReadOnly();
            if (obj.Count != 10)
                throw new InvalidDataException("Unexpected stage fields for formatVersion 1");
        }

        public static Stage Parse(string json)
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
            return new Stage(obj);
        }
    }
}
