using System;
using System.Collections.Generic;
using System.Linq;

namespace Hxls.Content
{
    public sealed class PackText
    {
        public string Label { get; }
        public string Json { get; }
        public string Sha256 { get; }

        public PackText(string label, string json, string sha256)
        {
            Label = label ?? "";
            Json = json;
            Sha256 = sha256;
        }
    }

    public sealed class PackIssue
    {
        public string Label { get; }
        public string Code { get; }
        public string FieldPath { get; }
        public string Message { get; }

        internal PackIssue(string label, string code, string fieldPath, string message)
        {
            Label = label;
            Code = code;
            FieldPath = fieldPath;
            Message = message;
        }
    }

    public sealed class PackReference
    {
        public string Id { get; }
        public int Version { get; }
        public string Sha256 { get; }

        internal PackReference(string id, int version, string sha256)
        {
            Id = id;
            Version = version;
            Sha256 = sha256;
        }
    }

    public enum DefenderKind { Tower, Duelist, Trap }

    public sealed class DefenderDefinition
    {
        public string Id { get; }
        public string NameZh { get; }
        public string NameEn { get; }
        public DefenderKind Kind { get; }
        public UnitStats Stats { get; }
        public int Price { get; }
        public int HoldTicks { get; }
        public int BlockCapacity { get; }
        public int BlockRange { get; }
        public int AreaRadius { get; }
        public SiteKind Terrain => Kind == DefenderKind.Tower ? SiteKind.Platform : SiteKind.Ground;

        internal DefenderDefinition(string id, string nameZh, string nameEn, DefenderKind kind,
            UnitStats stats, int price, int holdTicks = 0, int? blockCapacity = null,
            int blockRange = 0, int areaRadius = 0)
        {
            Id = id;
            NameZh = nameZh;
            NameEn = nameEn;
            Kind = kind;
            Stats = stats;
            Price = price;
            HoldTicks = holdTicks;
            BlockCapacity = blockCapacity ?? (kind == DefenderKind.Tower ? 0 : 1);
            BlockRange = blockRange;
            AreaRadius = areaRadius;
        }
    }

    // One immutable selection of providers for the lifetime of a map and its battles.
    public sealed class UnitCatalog
    {
        // Shared with the legacy compile-time Battle.Cooldown constant.
        public const int BeaconIntervalTicks = 17;
        public static UnitCatalog BuiltIn { get; } = new UnitCatalog(Array.AsReadOnly(new[]
        {
            new DefenderDefinition("base:snare", "迟滞陷阱", "Snare", DefenderKind.Trap,
                new UnitStats(12, 0, 0, 20, 0, 0, 0, false), 60, 60),
            new DefenderDefinition("base:guard", "决斗员", "Duelist", DefenderKind.Duelist,
                new UnitStats(10, 1, 0, 20, 0, 24, 5, false), 100),
            new DefenderDefinition("base:beacon", "信标塔", "Beacon", DefenderKind.Tower,
                new UnitStats(8, 1, 205, 20, 0, BeaconIntervalTicks, 2, false), 120),
            new DefenderDefinition("base:watch", "瞭望塔", "Watchtower", DefenderKind.Tower,
                new UnitStats(10, 1, 360, 20, 0, 30, 4, false), 140)
        }), EnemyCatalog.All, Array.Empty<PackDefinition>());

        public IReadOnlyList<PackReference> Packages { get; }
        public IReadOnlyList<DefenderDefinition> Defenders { get; }
        public IReadOnlyList<EnemyDefinition> Enemies { get; }
        private readonly Dictionary<string, DefenderDefinition> defendersById;
        private readonly Dictionary<string, EnemyDefinition> enemiesById;
        private readonly Dictionary<string, IReadOnlyList<PackReference>> dependencies;

        private UnitCatalog(IReadOnlyList<DefenderDefinition> defenders, IReadOnlyList<EnemyDefinition> enemies,
            IReadOnlyList<PackDefinition> packs)
        {
            Packages = Array.AsReadOnly(packs.Select(p => p.Reference).ToArray());
            Defenders = defenders;
            Enemies = enemies;
            defendersById = defenders.ToDictionary(d => d.Id, StringComparer.Ordinal);
            enemiesById = enemies.ToDictionary(e => e.Id, StringComparer.Ordinal);
            dependencies = packs.ToDictionary(p => p.Reference.Id, p => p.Dependencies, StringComparer.Ordinal);
        }

        public static UnitCatalog Load(IEnumerable<PackText> packs, out IReadOnlyList<PackIssue> issues) =>
            Load(packs, null, out issues);

        // A host may supply one release-owned pack alongside the user's packs.
        public static UnitCatalog Load(IEnumerable<PackText> packs, PackText bundled, out IReadOnlyList<PackIssue> issues)
        {
            if (packs == null) throw new ArgumentNullException(nameof(packs));
            var accepted = PackLoader.Resolve(packs, bundled, out issues);
            if (accepted.Count == 0) return BuiltIn;
            return new UnitCatalog(
                Array.AsReadOnly(BuiltIn.Defenders.Concat(accepted.SelectMany(p => p.Defenders)).ToArray()),
                Array.AsReadOnly(BuiltIn.Enemies.Concat(accepted.SelectMany(p => p.Enemies)).ToArray()), accepted);
        }

        public bool TryGetDefender(string id, out DefenderDefinition value) =>
            defendersById.TryGetValue(id ?? "", out value);

        public bool TryGetEnemy(string id, out EnemyDefinition value) =>
            enemiesById.TryGetValue(id ?? "", out value);

        public IReadOnlyList<PackReference> Requirements(IEnumerable<string> unitIds)
        {
            if (unitIds == null) throw new ArgumentNullException(nameof(unitIds));
            var required = new HashSet<string>(StringComparer.Ordinal);
            void Include(string provider)
            {
                if (!required.Add(provider)) return;
                foreach (var dependency in dependencies[provider]) Include(dependency.Id);
            }

            foreach (string id in unitIds)
            {
                if (!TryGetDefender(id, out _) && !TryGetEnemy(id, out _))
                    throw new ArgumentException($"Unknown unit id: {id}", nameof(unitIds));
                if (!id.StartsWith("base:", StringComparison.Ordinal)) Include(id.Substring(0, id.IndexOf(':')));
            }
            return Array.AsReadOnly(Packages.Where(p => required.Contains(p.Id)).ToArray());
        }
    }
}
