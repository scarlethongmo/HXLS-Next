using System;
using System.Collections.Generic;
using System.Linq;

namespace Hxls.Content
{
    public enum SpawnPattern { Single, Pairs, Alternating, Scatter }

    // One enemy. Tick is relative to wave start. Lateral uses hundredths of a tile.
    public readonly struct Departure
    {
        public readonly int Route, Tick, Lateral;

        public readonly EnemyDefinition Enemy;
        public string EnemyId => Enemy?.Id;

        internal Departure(int route, int tick, int lateral, EnemyDefinition enemy)
        {
            Enemy = enemy;
            Route = route;
            Tick = tick;
            Lateral = lateral;
        }
    }

    public readonly struct SpawnGroup
    {
        public const int MaxSeed = 9999, Lane = 25;
        public readonly int Route, Count, Interval, Delay, Seed;
        public readonly SpawnPattern Pattern;
        public readonly EnemyDefinition Enemy;
        public string EnemyId => Enemy?.Id;
        public int LastSpawn => At(Count - 1).Tick;
        public int MaxJitter => Pattern == SpawnPattern.Scatter ? Interval / 3 : 0;
        public bool UsesRows => Pattern == SpawnPattern.Pairs || Pattern == SpawnPattern.Alternating;
        public int Rows => Pattern switch
        {
            SpawnPattern.Pairs => Count / 2,
            SpawnPattern.Alternating => Count * 2 / 3,
            _ => Count
        };
        public int MaxRows => Pattern switch
        {
            SpawnPattern.Pairs => RoadNetwork.MaxGroupSize / 2,
            SpawnPattern.Alternating => RoadNetwork.MaxGroupSize * 2 / 3,
            _ => RoadNetwork.MaxGroupSize
        };

        // Count is always an enemy total in JSON and in the battle. Row controls never
        // produce a partial pair. The last row of an alternating group may be a single.
        public int CountForRows(int rows)
        {
            if (rows < 1 || rows > MaxRows) throw new ArgumentOutOfRangeException(nameof(rows));
            return Pattern switch
            {
                SpawnPattern.Pairs => rows * 2,
                SpawnPattern.Alternating => rows + (rows + 1) / 2,
                _ => rows
            };
        }

        internal static bool ValidCount(SpawnPattern pattern, int count) =>
            count >= 1 && count <= RoadNetwork.MaxGroupSize && (pattern switch
            {
                SpawnPattern.Single or SpawnPattern.Scatter => true,
                SpawnPattern.Pairs => count % 2 == 0,
                SpawnPattern.Alternating => count % 3 != 1,
                _ => false
            });

        internal static SpawnGroup DefaultFor(IReadOnlyList<RoadRoute> routes, int route, int delay) =>
            new SpawnGroup(route, 2, 72, delay, EnemyCatalog.DefaultFor(routes[route].IsAir));

        internal SpawnGroup(int route, int count, int interval, int delay, EnemyDefinition enemy,
            SpawnPattern pattern = SpawnPattern.Single, int seed = 0)
        {
            Enemy = enemy ?? throw new ArgumentNullException(nameof(enemy));
            if (!ValidCount(pattern, count)) throw DraftProblem.Invalid("count", $"Invalid count for {pattern}");
            if (pattern == SpawnPattern.Scatter ? seed < 1 || seed > MaxSeed : seed != 0)
                throw DraftProblem.Invalid("seed", $"Invalid seed for {pattern}");
            Route = route;
            Count = count;
            Interval = StageDraft.InRange(interval, "interval", StageDraft.MaxInterval);
            Delay = StageDraft.InRange(delay, "delay", RoadNetwork.MaxDelay, 0);
            Pattern = pattern;
            Seed = seed;
        }

        internal SpawnGroup WithSettings(int route, int count, int interval, int delay, EnemyDefinition enemy = null) =>
            new SpawnGroup(route, count, interval, delay, enemy ?? Enemy, Pattern, Seed);

        // A preset replaces only the shape and its initial size. Keep route, delay and tempo.
        public SpawnGroup Preset(SpawnPattern pattern)
        {
            int count = pattern switch
            {
                SpawnPattern.Single => 5,
                SpawnPattern.Pairs => 6,
                SpawnPattern.Alternating => 5,
                SpawnPattern.Scatter => 8,
                _ => throw new ArgumentOutOfRangeException(nameof(pattern))
            };
            return new SpawnGroup(Route, count, Interval, Delay, Enemy, pattern, pattern == SpawnPattern.Scatter ? 1 : 0);
        }

        // Stable indexed noise. The first departure stays on the drag handle.
        // Jitter is bounded by one third of an interval, so departures cannot swap order.
        private static int Sample(uint value, int radius)
        {
            unchecked
            {
                value = value * 1664525u + 1013904223u;
                value = (value ^ (value >> 16)) * 1664525u + 1013904223u;
            }
            return (int)((value >> 8) % (2 * radius + 1)) - radius;
        }

        public Departure At(int index)
        {
            if (index < 0 || index >= Count) throw new ArgumentOutOfRangeException(nameof(index));
            int row = index, side = 0, jitter = 0;
            switch (Pattern)
            {
                case SpawnPattern.Pairs:
                    row = index / 2;
                    side = index % 2 == 0 ? -Lane : Lane;
                    break;
                case SpawnPattern.Alternating:
                    row = index / 3 * 2 + (index % 3 == 2 ? 1 : 0);
                    side = (index % 3) switch { 0 => -Lane, 1 => Lane, _ => 0 };
                    break;
                case SpawnPattern.Scatter:
                    uint key = (uint)(Seed * 64 + index * 2);
                    if (index != 0) jitter = Sample(key, MaxJitter);
                    side = Sample(key + 1, Lane);
                    break;
            }
            return new Departure(Route, Delay + row * Interval + jitter, side, Enemy);
        }
    }

    public sealed class Wave
    {
        public int Delay { get; }
        public IReadOnlyList<SpawnGroup> Groups { get; }
        public IReadOnlyList<Departure> Departures { get; }
        public int Count => Departures.Count;

        internal Wave(int delay, IReadOnlyList<SpawnGroup> groups)
        {
            Delay = StageDraft.InRange(delay, "wave delay", RoadNetwork.MaxDelay, 0, "delay");
            Groups = groups;
            var schedule = new List<Departure>();
            foreach (var group in groups)
                for (int i = 0; i < group.Count; i++) schedule.Add(group.At(i));
            // Stable ordering retains group order on ties, then left before right.
            Departures = Array.AsReadOnly(schedule.OrderBy(d => d.Tick).ToArray());
        }
    }
}
