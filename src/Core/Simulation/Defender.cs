using System;
using System.Collections.Generic;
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
        public static readonly Defender Snare = Defender.Trap("base:snare", 60);
        public static readonly Defender Guard = Defender.Duelist("base:guard", 24, 5);
        public static readonly Defender Beacon = Defender.Tower("base:beacon", 205, Battle.Cooldown, 2);
        public static readonly Defender Watch = Defender.Tower("base:watch", 360, 30, 4, 10);

        private static readonly IReadOnlyList<Defender> Ground = Array.AsReadOnly(new[] { Snare, Guard });
        private static readonly IReadOnlyList<Defender> Platforms = Array.AsReadOnly(new[] { Beacon, Watch });

        public static IReadOnlyList<Defender> For(SiteKind terrain) =>
            terrain == SiteKind.Ground ? Ground : Platforms;
    }
}
