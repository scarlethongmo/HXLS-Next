using System.Collections.Generic;
using Hxls.Content;

namespace Hxls.Simulation
{
    public sealed partial class Battle
    {
        private readonly Runner[] occupied;
        private readonly IReadOnlyList<RoadStop>[] routeStops;
        private int waveSpawned;
        public int WaveIndex { get; private set; }
        public int WaveStartTick { get; private set; }
        public int Blocks { get; private set; }

        // The selected indices in v2 address authored sites, never row-major grid cells.
        public bool ToggleSite(int site)
        {
            if (State != Phase.Planning || Map.Network == null || site < 0 || site >= occupied.Length)
                return false;
            if (!towers.Remove(site)) towers.Add(site);
            return true;
        }

        private void StepRoads(RoadNetwork n)
        {
            var wave = n.Waves[WaveIndex];
            // Authored group order breaks simultaneous spawn ties, independent of point/road storage order.
            foreach (var group in wave.Groups)
            {
                int elapsed = Tick - WaveStartTick - group.Delay;
                if (elapsed < 0 || elapsed % group.Interval != 0 || elapsed / group.Interval >= group.Count)
                    continue;
                runners.Add(new Runner(++Spawned, n.Routes[group.Route], routeStops[group.Route]));
                waveSpawned++;
            }

            foreach (int slot in towers)
            {
                var site = n.Sites[slot];
                if (site.Kind != SiteKind.Platform || Tick < ready[slot]) continue;
                var origin = n.Points[site.Point].Position;
                foreach (var target in runners)
                {
                    if (target.Life == 0) continue;
                    var point = target.Route.PositionAt(target.RoadProgress / Map.TravelTicks);
                    if (origin.DistanceSquared(point) > site.Range * site.Range) continue;
                    ready[slot] = Tick + Cooldown;
                    if (--target.Life == 0) Defeated++;
                    Shot?.Invoke(slot, target);
                    break;
                }
            }

            // Release all dead/expired occupants before resolving arrivals in spawn order.
            for (int slot = 0; slot < occupied.Length; slot++)
            {
                var held = occupied[slot];
                if (held == null || (held.Life > 0 && held.ReleaseTick > Tick)) continue;
                held.HeldAt = -1;
                occupied[slot] = null;
            }
            foreach (var unit in runners)
            {
                if (unit.Life == 0 || unit.HeldAt >= 0) continue;
                AdvanceOnRoute(n, unit);
                if (unit.RoadProgress >= unit.Route.Length * Map.TravelTicks) Health--;
            }
            for (int i = runners.Count - 1; i >= 0; i--)
                if (runners[i].Life == 0 || runners[i].RoadProgress >= runners[i].Route.Length * Map.TravelTicks)
                    runners.RemoveAt(i);

            Tick++;
            if (Health <= 0) State = Phase.Defeat;
            else if (waveSpawned == wave.Count && runners.Count == 0)
            {
                if (WaveIndex + 1 == n.Waves.Count) State = Phase.Victory;
                else
                {
                    WaveIndex++;
                    waveSpawned = 0;
                    WaveStartTick = Tick + n.Waves[WaveIndex].Delay;
                }
            }
        }

        private void AdvanceOnRoute(RoadNetwork network, Runner unit)
        {
            unit.RoadProgress += MapPosition.Scale;
            // Cross every stop in order, even when a fast runner skips over
            // the exact position. A busy or undeployed block costs no time.
            while (unit.NextStop < unit.Stops.Count &&
                   unit.RoadProgress >= unit.Stops[unit.NextStop].Distance * Map.TravelTicks)
            {
                var stop = unit.Stops[unit.NextStop++];
                int slot = stop.Site;
                if (occupied[slot] != null || !towers.Contains(slot)) continue;
                unit.RoadProgress = stop.Distance * Map.TravelTicks;
                occupied[slot] = unit;
                unit.HeldAt = slot;
                unit.ReleaseTick = Tick + network.Sites[slot].HoldTicks + 1;
                Blocks++;
                break;
            }
        }
    }
}
