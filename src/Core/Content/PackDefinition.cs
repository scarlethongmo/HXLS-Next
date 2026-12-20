using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace Hxls.Content
{
    // A package enters resolution only after all of its definitions pass together.
    internal sealed class PackDefinition
    {
        public string Label { get; }
        public PackReference Reference { get; }
        public IReadOnlyList<PackReference> Dependencies { get; }
        public IReadOnlyList<DefenderDefinition> Defenders { get; }
        public IReadOnlyList<EnemyDefinition> Enemies { get; }

        public PackDefinition(PackText source, JObject root, string id, byte[] bytes)
        {
            Label = source.Label;
            if (!ValidDigest(source.Sha256))
                throw new PackError("InvalidDigest", "sha256", "Expected a lowercase SHA-256 digest.");
            using var sha = SHA256.Create();
            string digest = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
            if (source.Sha256 != digest)
                throw new PackError("DigestMismatch", "sha256", "Digest does not match the supplied JSON.");

            Fields(root, "formatVersion", "id", "version", "dependencies", "defenders", "enemies");
            int format = Number(root, "formatVersion");
            if (format is < 1 or > 2)
                throw new PackError("UnsupportedFormat", "formatVersion", "Expected package formatVersion 1 or 2.");
            Reference = new PackReference(id, Version(root), digest);

            var dependencies = Items(root, "dependencies");
            if (dependencies.Count > 15)
                throw new PackError("DependencyLimit", "dependencies", "At most 15 dependencies are allowed.");
            var refs = new List<PackReference>();
            foreach (var item in dependencies)
            {
                var row = Fields(item, "id", "version", "sha256");
                string target = PackageId(row);
                if (target == id) throw new PackError("SelfDependency", row["id"].Path, "Self dependency.");
                if (refs.Any(p => p.Id == target))
                    throw new PackError("DuplicateDependency", row["id"].Path, $"Duplicate dependency on {target}.");
                string hash = Text(row, "sha256");
                if (!ValidDigest(hash))
                    throw new PackError("InvalidDigest", row["sha256"].Path, "Expected a lowercase SHA-256 digest.");
                refs.Add(new PackReference(target, Version(row), hash));
            }
            Dependencies = refs.AsReadOnly();

            var defenders = Items(root, "defenders");
            var enemies = Items(root, "enemies");
            if (defenders.Count + enemies.Count is < 1 or > 8)
                throw new PackError("DefinitionCount", defenders.Count > 8 ? "defenders" : "enemies",
                    "Expected 1..8 units in total.");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            Defenders = defenders.Select(item => Defender(item, ids, format)).ToList().AsReadOnly();
            Enemies = enemies.Select(item => Enemy(item, ids, format)).ToList().AsReadOnly();
        }

        private static JObject Fields(JToken token, params string[] keys)
        {
            if (!(token is JObject row)) throw new PackError("InvalidType", token.Path, "Expected an object.");
            foreach (string key in keys)
                if (!row.ContainsKey(key))
                    throw new PackError("MissingField", row.Path.Length == 0 ? key : row.Path + "." + key,
                        "Missing required field.");
            if (row.Count != keys.Length)
            {
                var extra = row.Properties().First(p => !keys.Contains(p.Name));
                throw new PackError("UnknownField", extra.Path, "Unsupported field.");
            }
            return row;
        }

        private static JArray Items(JObject row, string key) => row[key] as JArray ??
            throw new PackError("InvalidType", key, "Expected an array.");

        private static string Text(JObject row, string key) => row[key]?.Type == JTokenType.String ? (string)row[key] :
            throw new PackError("InvalidType", row[key]?.Path ?? key, "Expected a string.");

        private static int Number(JObject row, string key) => row[key].Type switch
        {
            JTokenType.Integer => (int)row[key],
            JTokenType.Raw => throw new PackError("InvalidInteger", row[key].Path, "Expected a signed 32-bit integer."),
            _ => throw new PackError("InvalidType", row[key].Path, "Expected an integer.")
        };

        private static int Version(JObject row)
        {
            int version = Number(row, "version");
            return version > 0 ? version : throw new PackError("InvalidVersion", row["version"].Path,
                "Version must be positive.");
        }

        internal static bool ValidDigest(string value) =>
            value != null && Regex.IsMatch(value, @"\A[0-9a-f]{64}\z");

        private static bool ValidKey(string value) => Regex.IsMatch(value, @"\A[a-z][a-z0-9_-]{0,23}\z");

        internal static bool ValidPackageId(string id) =>
            id != null && ValidKey(id) && id != "base" && id != "local" && id != "examples";

        internal static string PackageId(JObject row)
        {
            if (!row.ContainsKey("id")) throw new PackError("MissingField", "id", "Missing package id.");
            string id = Text(row, "id");
            if (!ValidPackageId(id))
                throw new PackError("InvalidId", row["id"].Path, "Invalid or reserved package id.");
            return id;
        }

        private string Qualified(JObject row, string key)
        {
            string value = Text(row, key);
            string prefix = Reference.Id + ":";
            if (!value.StartsWith(prefix, StringComparison.Ordinal) || !ValidKey(value.Substring(prefix.Length)))
                throw new PackError("InvalidId", row[key].Path, $"Expected a {prefix} qualified key.");
            return value;
        }

        private string UnitId(JObject row, HashSet<string> ids)
        {
            string id = Qualified(row, "id");
            if (!ids.Add(id)) throw new PackError("DuplicateDefinition", row["id"].Path, $"Duplicate unit {id}.");
            return id;
        }

        private static string Name(JObject row, string key)
        {
            string name = Text(row, key);
            int count = 0;
            for (int i = 0; i < name.Length; i++)
            {
                if (++count > 32 || char.IsControl(name[i]) || char.IsLowSurrogate(name[i]) ||
                    (char.IsHighSurrogate(name[i]) && (++i == name.Length || !char.IsLowSurrogate(name[i]))))
                    throw new PackError("InvalidName", row[key].Path, "Expected 1..32 Unicode scalars without controls.");
            }
            return !string.IsNullOrWhiteSpace(name) ? name :
                throw new PackError("InvalidName", row[key].Path, "Expected a non-blank name.");
        }

        private static UnitStats Stats(JToken token)
        {
            var row = Fields(token, "health", "power", "range", "radius", "speed", "interval", "windup", "air");
            if (row["air"].Type != JTokenType.Boolean)
                throw new PackError("InvalidType", row["air"].Path, "Expected a boolean.");
            try
            {
                return new UnitStats(Number(row, "health"), Number(row, "power"), Number(row, "range"),
                    Number(row, "radius"), Number(row, "speed"), Number(row, "interval"), Number(row, "windup"),
                    (bool)row["air"]);
            }
            catch (ArgumentOutOfRangeException error)
            {
                string key = error.ParamName switch
                {
                    "maxHealth" => "health", "attackPower" => "power", "attackRange" => "range",
                    "collisionRadius" => "radius", "moveSpeed" => "speed", "attackIntervalTicks" => "interval",
                    "windupTicks" => "windup", _ => throw new InvalidOperationException("Unknown stat.", error)
                };
                throw new PackError("InvalidStats", row[key].Path, $"Invalid {key} for these unit stats.");
            }
        }

        private static int Bounded(JObject row, string key, int min, int max)
        {
            int value = Number(row, key);
            if (value < min || value > max)
                throw new PackError("InvalidStats", row[key].Path, $"Expected {key} in {min}..{max}.");
            return value;
        }

        private DefenderDefinition Defender(JToken item, HashSet<string> ids, int format)
        {
            var row = format == 1
                ? Fields(item, "id", "nameZh", "nameEn", "stats", "role", "price", "holdTicks")
                : Fields(item, "id", "nameZh", "nameEn", "stats", "role", "price", "holdTicks",
                    "blockCapacity", "blockRange", "areaRadius");
            string id = UnitId(row, ids);
            var kind = Text(row, "role") switch
            {
                "tower" => DefenderKind.Tower,
                "duelist" => DefenderKind.Duelist,
                "trap" => DefenderKind.Trap,
                _ => throw new PackError("InvalidRole", row["role"].Path, "Unsupported defender role.")
            };
            int price = Number(row, "price"), hold = Number(row, "holdTicks");
            if (price is < 1 or > StageRules.MaxInitialBalance)
                throw new PackError("InvalidPrice", row["price"].Path, "Price outside the purchase limits.");
            if (kind == DefenderKind.Trap ? hold < 1 || hold > 300 : hold != 0)
                throw new PackError("InvalidHold", row["holdTicks"].Path, "Only traps hold for 1..300 ticks.");
            var stats = Stats(row["stats"]);
            if (stats.IsAir) throw new PackError("InvalidStats", row["stats"]["air"].Path, "Defenders cannot fly.");
            if (stats.MoveSpeed != 0)
                throw new PackError("InvalidStats", row["stats"]["speed"].Path, "Defenders must be stationary.");
            if (stats.CanAttack != (kind != DefenderKind.Trap))
                throw new PackError("InvalidStats", row["stats"]["power"].Path, "Attack power incompatible with role.");
            if ((stats.AttackRange > 0) != (kind == DefenderKind.Tower))
                throw new PackError("InvalidStats", row["stats"]["range"].Path, "Only towers have positive range.");
            bool tower = kind == DefenderKind.Tower;
            return new DefenderDefinition(id, Name(row, "nameZh"), Name(row, "nameEn"), kind, stats, price, hold,
                format == 1 ? null : Bounded(row, "blockCapacity", tower ? 0 : 1, tower ? 0 : 8),
                format == 1 ? 0 : Bounded(row, "blockRange", 0, kind == DefenderKind.Duelist ? 800 : 0),
                format == 1 ? 0 : Bounded(row, "areaRadius", 0, tower ? 800 : 0));
        }

        private EnemyDefinition Enemy(JToken item, HashSet<string> ids, int format)
        {
            var row = format == 1
                ? Fields(item, "id", "nameZh", "nameEn", "stats", "groupId")
                : Fields(item, "id", "nameZh", "nameEn", "stats", "groupId", "blockCost");
            string id = UnitId(row, ids);
            var stats = Stats(row["stats"]);
            if (stats.MoveSpeed == 0)
                throw new PackError("InvalidStats", row["stats"]["speed"].Path, "Enemies must be able to move.");
            return new EnemyDefinition(id, Name(row, "nameZh"), Name(row, "nameEn"), stats, Qualified(row, "groupId"),
                format == 1 ? null : Bounded(row, "blockCost", 0, stats.IsAir ? 0 : 8));
        }
    }
}
