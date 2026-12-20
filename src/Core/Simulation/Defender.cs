using System;
using System.Collections.Generic;
using System.Linq;
using Hxls.Content;

namespace Hxls.Simulation
{
    public enum DefenderRole { Tower, Trap, Duelist }

    // Only the canonical roster entries can be purchased. The factories also describe
    // independent rules fixtures (e.g. historical maps with an exact 100-unit range).
    public sealed class Defender
    {
        public string Id { get; }
        public UnitStats Stats { get; }
        public DefenderRole Role { get; }
        public SiteKind Terrain => Role == DefenderRole.Tower ? SiteKind.Platform : SiteKind.Ground;
        public bool IsRanged => Role == DefenderRole.Tower;
        public bool CanHit(bool airborne) => Stats.CanAttack && (IsRanged || !airborne);
        public int Range => Stats.AttackRange;
        public int Interval => Stats.AttackIntervalTicks;
        public int HoldTicks { get; }
        public int BlockCapacity => Definition?.BlockCapacity ?? (IsRanged ? 0 : 1);
        public int BlockRange => Definition?.BlockRange ?? 0;
        public int AreaRadius => Definition?.AreaRadius ?? 0;
        internal DefenderDefinition Definition { get; }

        internal Defender(DefenderDefinition definition)
            : this(definition.Id, definition.Kind switch
            {
                DefenderKind.Tower => DefenderRole.Tower,
                DefenderKind.Duelist => DefenderRole.Duelist,
                DefenderKind.Trap => DefenderRole.Trap,
                _ => throw new ArgumentOutOfRangeException(nameof(definition))
            }, definition.Stats, definition.HoldTicks)
        {
            Definition = definition;
        }

        private Defender(string id, DefenderRole role, UnitStats stats, int duration = 0)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException(nameof(id));
            Id = id;
            Role = role;
            Stats = stats;
            HoldTicks = duration;
        }

        public static Defender Tower(string id, int range, int interval, int windup = 0, int health = 8) =>
            new Defender(id, DefenderRole.Tower, new UnitStats(health, 1,
                range > 0 ? range : throw new ArgumentOutOfRangeException(nameof(range)), 20, 0, interval, windup, false));

        public static Defender Trap(string id, int ticks, int health = 12) =>
            new Defender(id, DefenderRole.Trap, new UnitStats(health, 0, 0, 20, 0, 0, 0, false),
                ticks > 0 && ticks <= 300 ? ticks : throw new ArgumentOutOfRangeException(nameof(ticks)));

        public static Defender Duelist(string id, int interval, int windup = 0) =>
            new Defender(id, DefenderRole.Duelist, new UnitStats(10, 1, 0, 20, 0, interval, windup, false));
    }

    public static class Roster
    {
        private static IReadOnlyList<Defender> BuiltIns(SiteKind terrain) =>
            UnitCatalog.BuiltIn.Defenders.Where(d => d.Terrain == terrain)
                .Select(d => new Defender(d)).ToList().AsReadOnly();

        private static readonly IReadOnlyList<Defender> Ground = BuiltIns(SiteKind.Ground);
        private static readonly IReadOnlyList<Defender> Platforms = BuiltIns(SiteKind.Platform);

        public static readonly Defender Snare = Ground.Single(d => d.Id == "base:snare");
        public static readonly Defender Guard = Ground.Single(d => d.Id == "base:guard");
        public static readonly Defender Beacon = Platforms.Single(d => d.Id == "base:beacon");
        public static readonly Defender Watch = Platforms.Single(d => d.Id == "base:watch");

        public static IReadOnlyList<Defender> For(SiteKind terrain) =>
            terrain == SiteKind.Ground ? Ground : Platforms;
    }
}
