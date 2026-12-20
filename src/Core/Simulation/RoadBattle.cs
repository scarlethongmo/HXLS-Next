using System;
using System.Collections.Generic;
using Hxls.Content;

namespace Hxls.Simulation
{
    public sealed partial class Battle
    {
        private readonly IReadOnlyList<RoadStop>[] routeStops;
        private int waveSpawned;
        public int WaveIndex { get; private set; }
        public int WaveStartTick { get; private set; }
        public int Blocks { get; private set; }

        private void SpawnWave(RoadNetwork network)
        {
            var wave = network.Waves[WaveIndex];
            while (waveSpawned < wave.Count && wave.Departures[waveSpawned].Tick == Tick - WaveStartTick)
            {
                var spawn = wave.Departures[waveSpawned++];
                var route = network.Routes[spawn.Route];
                Spawn(new Runner(++lastInstance, ++Spawned, spawn.Enemy,
                    route.PositionAt(0, spawn.Lateral), route, routeStops[spawn.Route], spawn.Lateral));
            }
        }

        private void CheckWave()
        {
            var network = Map.Network;
            if (network == null)
            {
                if (Spawned != Map.WaveSize) return;
            }
            else if (waveSpawned != network.Waves[WaveIndex].Count) return;

            RecordFact(BattleFactKind.WaveCleared, Tick);
            if (network == null || WaveIndex + 1 == network.Waves.Count) State = Phase.Victory;
            else
            {
                WaveIndex++;
                waveSpawned = 0;
                WaveStartTick = Tick + network.Waves[WaveIndex].Delay;
            }
        }

        private void Release(Deployment defender)
        {
            for (int i = defender.Occupants.Count - 1; i >= 0; i--) Release(defender, defender.Occupants[i]);
        }

        private void Release(Deployment defender, Runner held)
        {
            defender.Drop(held);
            if (spatialRules && held.Life > 0)
            {
                held.Releases ??= new Runner.ReleaseBand[deployments.Length];
                int range = defender.Unit.BlockRange;
                held.Releases[defender.Slot] = new Runner.ReleaseBand
                {
                    FromPoint = range == 0,
                    Center = defender.Position,
                    Radius = range > 0 ? range + held.Stats.CollisionRadius : 0,
                    FarthestSquared = held.Position.DistanceSquared(defender.Position),
                    ExitAt = int.MaxValue
                };
            }
            if (held.Target == defender) held.EndAttack();
            if (defender.Target == held) defender.EndAttack();
        }

        private void Bind(Deployment defender, Runner unit)
        {
            bool first = defender.Occupants.Count == 0;
            defender.Hold(unit);
            bool duel = defender.Unit.Role == DefenderRole.Duelist;
            unit.ReleaseTick = duel ? int.MaxValue : Tick + defender.Unit.HoldTicks + 1;
            // Acquiring another opponent must never restart an existing windup.
            if (duel && first) defender.PrepareDuel(Tick);
            Blocks++;
            RecordFact(BattleFactKind.Blocked, Tick + 1, defender, unit);
        }

        private int FinishProgress(Runner runner) =>
            (runner.Route?.Length ?? (Map.Route.Count - 1) * MapPosition.Scale) * Map.TravelTicks;

        private bool Finished(Runner runner) => runner.ScaledProgress >= FinishProgress(runner);

        private void Move(Runner unit, bool checkStops)
        {
            unit.PreviousPosition = unit.Position;
            unit.LastAdvance = 0;
            if (unit.HeldAt >= 0 || (unit.Airborne && unit.Attack == AttackPhase.Windup)) return;

            int before = unit.ScaledProgress;
            unit.ScaledProgress = Math.Min(before + unit.Stats.MoveSpeed, FinishProgress(unit));
            if (unit.Route != null && !unit.Airborne && checkStops) Intercept(unit);
            unit.LastAdvance = unit.ScaledProgress - before;
            int distance = unit.ScaledProgress / Map.TravelTicks;
            unit.Position = unit.Route?.PositionAt(distance, unit.Lateral) ?? GridPosition(distance);
        }

        private void Intercept(Runner unit)
        {
            // Consume each occurrence even if empty or busy. A withdrawal or replacement
            // releases this arrival permanently. A later route revisit is a new arrival.
            while (unit.NextStop < unit.Stops.Count &&
                   unit.ScaledProgress >= unit.Stops[unit.NextStop].Distance * Map.TravelTicks)
            {
                var stop = unit.Stops[unit.NextStop++];
                var defender = deployments[stop.Site];
                if (defender == null || !defender.CanBlock(unit)) continue;
                // The authored stop pins the exact arc distance, consuming this move.
                unit.ScaledProgress = stop.Distance * Map.TravelTicks;
                Bind(defender, unit);
                break;
            }
        }
    }
}
