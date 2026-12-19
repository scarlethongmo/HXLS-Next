using System;
using System.Collections.Generic;
using Hxls.Content;

namespace Hxls.Simulation
{
    public enum DefenderRole { Tower, Trap, Duelist }

    // Immutable definitions are shared. Site selection, cooldown and opponents
    // are owned by a single Battle and never written back into the stage.
    public sealed class Defender
    {
        public string Id { get; }
        public DefenderRole Role { get; }
        public SiteKind Terrain => Role == DefenderRole.Tower ? SiteKind.Platform : SiteKind.Ground;
        public bool IsRanged => Role == DefenderRole.Tower;
        public bool CanHit(bool airborne) => IsRanged || (!airborne && Role == DefenderRole.Duelist);
        public int Range { get; }
        public int Interval { get; }
        public int HoldTicks { get; }

        private Defender(string id, DefenderRole role, int range, int interval, int duration)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException(nameof(id));
            Id = id;
            Role = role;
            Range = range;
            Interval = interval;
            HoldTicks = duration;
        }

        private static int Bounded(int value, string name, int limit) =>
            value > 0 && value <= limit ? value : throw new ArgumentOutOfRangeException(name);

        public static Defender Tower(string id, int range, int interval) =>
            new Defender(id, DefenderRole.Tower, Bounded(range, nameof(range), 800),
                Bounded(interval, nameof(interval), 300), 0);
        public static Defender Trap(string id, int ticks) =>
            new Defender(id, DefenderRole.Trap, 0, 0, Bounded(ticks, nameof(ticks), 300));
        public static Defender Duelist(string id, int interval) =>
            new Defender(id, DefenderRole.Duelist, 0, Bounded(interval, nameof(interval), 300), 0);
    }

    public static class Roster
    {
        public static readonly Defender Snare = Defender.Trap("base:snare", 60);
        public static readonly Defender Guard = Defender.Duelist("base:guard", 24);
        public static readonly Defender Beacon = Defender.Tower("base:beacon", 205, 17);
        public static readonly Defender Watch = Defender.Tower("base:watch", 360, 30);

        private static readonly IReadOnlyList<Defender> Ground = Array.AsReadOnly(new[] { Snare, Guard });
        private static readonly IReadOnlyList<Defender> Platforms = Array.AsReadOnly(new[] { Beacon, Watch });

        public static IReadOnlyList<Defender> For(SiteKind terrain) =>
            terrain == SiteKind.Ground ? Ground : Platforms;
    }
}
