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

        private readonly Defender[] defenders;
        public Defender UnitAt(int site) =>
            defenders != null && site >= 0 && site < defenders.Length ? defenders[site] : null;

        // Replacing a unit keeps its slot in the deterministic attack order.
        // Only explicitly withdrawing and redeploying changes that order.
        public bool Deploy(int site, Defender unit)
        {
            if (State != Phase.Planning || defenders == null || site < 0 || site >= defenders.Length ||
                unit == null || Map.Network.Sites[site].Kind != unit.Terrain || defenders[site] == unit)
                return false;
            if (defenders[site] == null) deploymentOrder.Add(site);
            defenders[site] = unit;
            return true;
        }

        public bool Withdraw(int site)
        {
            if (State != Phase.Planning || UnitAt(site) == null) return false;
            deploymentOrder.Remove(site);
            defenders[site] = null;
            return true;
        }

        private void Strike(int slot, Runner target)
        {
            ready[slot] = Tick + defenders[slot].Interval;
            if (--target.Life == 0) Defeated++;
            Shot?.Invoke(slot, target);
        }

        private void StepRoads(RoadNetwork n)
        {
            var wave = n.Waves[WaveIndex];
            // The compiled schedule keeps simultaneous enemies distinct, including pairs.
            while (waveSpawned < wave.Count && wave.Departures[waveSpawned].Tick == Tick - WaveStartTick)
            {
                var spawn = wave.Departures[waveSpawned++];
                runners.Add(new Runner(++Spawned, n.Routes[spawn.Route], routeStops[spawn.Route], spawn.Lateral));
            }

            foreach (int slot in deploymentOrder)
            {
                var defender = defenders[slot];
                if (defender.Role == DefenderRole.Trap || Tick < ready[slot]) continue;
                if (defender.Role == DefenderRole.Duelist)
                {
                    var rival = occupied[slot];
                    if (rival != null && rival.Life > 0 && defender.CanHit(rival.Airborne)) Strike(slot, rival);
                    continue;
                }
                var origin = n.SitePosition(slot);
                foreach (var target in runners)
                {
                    if (target.Life == 0 || !defender.CanHit(target.Airborne)) continue;
                    var point = target.Route.PositionAt(target.RoadProgress / Map.TravelTicks, target.Lateral);
                    if (origin.DistanceSquared(point) > defender.Range * defender.Range) continue;
                    Strike(slot, target);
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
                AdvanceOnRoute(unit);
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

        private void AdvanceOnRoute(Runner unit)
        {
            unit.RoadProgress += MapPosition.Scale;
            if (unit.Airborne) return;
            // Cross every stop in order, even when a fast runner skips over
            // the exact position. Pass occupied and empty sites without delay.
            while (unit.NextStop < unit.Stops.Count &&
                   unit.RoadProgress >= unit.Stops[unit.NextStop].Distance * Map.TravelTicks)
            {
                var stop = unit.Stops[unit.NextStop++];
                int slot = stop.Site;
                var defender = defenders[slot];
                if (occupied[slot] != null || defender == null) continue;
                unit.RoadProgress = stop.Distance * Map.TravelTicks;
                occupied[slot] = unit;
                unit.HeldAt = slot;
                if (defender.Role == DefenderRole.Duelist)
                {
                    // Duel starts here. First hit follows one full attack interval.
                    unit.ReleaseTick = int.MaxValue;
                    ready[slot] = Tick + defender.Interval;
                }
                else unit.ReleaseTick = Tick + defender.HoldTicks + 1;
                Blocks++;
                break;
            }
        }
    }
}
