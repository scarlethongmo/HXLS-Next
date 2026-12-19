using System;
using System.Collections.Generic;

namespace Hxls.Content
{
    public sealed class EnemyDefinition
    {
        public string Id { get; }
        public UnitStats Stats { get; }

        internal EnemyDefinition(string id, UnitStats stats)
        {
            Id = id;
            Stats = stats;
        }
    }

    // Only the stable id is stored in a group. Routes determine eligibility, never the loadout.
    public static class EnemyCatalog
    {
        //                                 HP, power, range, radius, speed, interval, windup, air
        public static readonly EnemyDefinition Raider = new EnemyDefinition("base:raider",
            new UnitStats(4, 1, 60, 20, UnitStats.NormalSpeed, 30, 6, false));
        public static readonly EnemyDefinition Brute = new EnemyDefinition("base:brute",
            new UnitStats(10, 3, 65, 25, 60, 45, 12, false));
        public static readonly EnemyDefinition Glider = new EnemyDefinition("base:glider",
            new UnitStats(4, 0, 0, 18, UnitStats.NormalSpeed, 0, 0, true));
        public static readonly EnemyDefinition Striker = new EnemyDefinition("base:striker",
            new UnitStats(5, 2, 200, 20, UnitStats.NormalSpeed, 45, 9, true));

        public static IReadOnlyList<EnemyDefinition> All { get; } =
            Array.AsReadOnly(new[] { Raider, Brute, Glider, Striker });

        public static EnemyDefinition DefaultFor(bool isAir) => isAir ? Glider : Raider;

        public static bool TryGet(string id, out EnemyDefinition enemy)
        {
            foreach (var candidate in All)
                if (candidate.Id == id)
                {
                    enemy = candidate;
                    return true;
                }
            enemy = null;
            return false;
        }
    }
}
