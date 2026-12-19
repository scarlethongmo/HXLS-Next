using Hxls.Content;
using Hxls.Simulation;

namespace Hxls.Tests
{
    // Preserve the actual G1 reference numbers alongside the current roster replays.
    // Towers struck immediately, and repeated interceptions could not break the gate.
    // Public placement, pricing, schedule, targeting and movement still run normally.
    internal static class HistoricalBattle
    {
        public static Battle Create(Stage stage) => new Battle(stage,
            Defender.Trap(Roster.Snare.Id, 60, UnitStats.HealthLimit),
            Defender.Duelist(Roster.Guard.Id, 24),
            Defender.Tower(Roster.Beacon.Id, 205, 17),
            Defender.Tower(Roster.Watch.Id, 360, 30));
    }
}
