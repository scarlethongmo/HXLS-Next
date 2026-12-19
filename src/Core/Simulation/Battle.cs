using System;
using System.Collections.Generic;
using System.Linq;
using Hxls.Content;

namespace Hxls.Simulation
{
    public enum Phase { Planning, Running, Victory, Defeat }

    public sealed class Runner
    {
        public int Id { get; }
        public int Progress { get; internal set; }
        public int Life { get; internal set; } = 4;
        public RoadRoute Route { get; }
        public bool Airborne => Route?.IsAir == true;
        public int Lateral { get; }
        public int HeldAt { get; internal set; } = -1;
        internal int ReleaseTick;
        internal readonly IReadOnlyList<RoadStop> Stops;
        internal int NextStop;
        // Hundredths of a tile multiplied by travelTicks. Retain the remainder between roads.
        public int RoadProgress { get; internal set; }

        internal Runner(int id, RoadRoute route = null, IReadOnlyList<RoadStop> stops = null, int lateral = 0)
        {
            Id = id;
            Route = route;
            Stops = stops;
            Lateral = lateral;
        }
    }

    public sealed partial class Battle
    {
        public const int TickRate = 30;
        public const int TowerLimit = 2;
        public const int Cooldown = 17;
        private readonly List<int> deploymentOrder = new List<int>();
        private readonly List<Runner> runners = new List<Runner>();
        private readonly int[] ready;
        public Stage Map { get; }
        public Phase State { get; private set; }
        public int Tick { get; private set; }
        public int Health { get; private set; }
        public int Spawned { get; private set; }
        public int Defeated { get; private set; }
        // Grid cell numbers in v1, site indices on a road network.
        public IReadOnlyList<int> DeploymentOrder { get; }
        public IReadOnlyList<int> Towers => DeploymentOrder; // Original grid API.
        public IReadOnlyList<Runner> Runners { get; }
        public event Action<int, Runner> Shot;

        public Battle(Stage map)
        {
            Map = map ?? throw new ArgumentNullException(nameof(map));
            Health = map.Health;
            ready = new int[map.Network?.Sites.Count ?? TowerLimit];
            if (map.Network != null)
            {
                defenders = new Defender[map.Network.Sites.Count];
                occupied = new Runner[map.Network.Sites.Count];
                routeStops = new IReadOnlyList<RoadStop>[map.Network.Routes.Count];
                for (int i = 0; i < routeStops.Length; i++) routeStops[i] = map.Network.StopsOn(i);
                WaveStartTick = map.Network.Waves[0].Delay;
            }
            DeploymentOrder = deploymentOrder.AsReadOnly();
            Runners = runners.AsReadOnly();
        }

        public bool ToggleTower(int cell)
        {
            if (Map.Network != null || State != Phase.Planning || cell < 0 || cell >= Map.Width * Map.Height
                || Map.Route.Contains(cell)) return false;
            if (deploymentOrder.Remove(cell)) return true;
            if (deploymentOrder.Count >= TowerLimit) return false;
            deploymentOrder.Add(cell);
            return true;
        }

        public void Start()
        {
            if (State == Phase.Planning) State = Phase.Running;
        }

        // Spawn, attack in placement order, resolve movement/leaks, then determine outcome.
        public void Step()
        {
            if (State != Phase.Running) return;
            if (Map.Network != null) { StepRoads(Map.Network); return; }
            if (Spawned < Map.WaveSize && Tick % Map.SpawnInterval == 0)
                runners.Add(new Runner(++Spawned));

            for (int i = 0; i < deploymentOrder.Count; i++)
            {
                if (Tick < ready[i]) continue;
                // Oldest living enemy in range wins ties. Each cell covers its eight neighbours.
                foreach (var target in runners)
                {
                    int cell = Map.Route[target.Progress / Map.TravelTicks];
                    if (target.Life == 0 || Math.Abs(deploymentOrder[i] % Map.Width - cell % Map.Width) > 1
                        || Math.Abs(deploymentOrder[i] / Map.Width - cell / Map.Width) > 1) continue;
                    ready[i] = Tick + Cooldown;
                    if (--target.Life == 0) Defeated++;
                    Shot?.Invoke(deploymentOrder[i], target);
                    break;
                }
            }

            int finish = (Map.Route.Count - 1) * Map.TravelTicks;
            for (int i = runners.Count - 1; i >= 0; i--)
            {
                var unit = runners[i];
                if (unit.Life > 0 && ++unit.Progress < finish) continue;
                if (unit.Life > 0) Health--;
                runners.RemoveAt(i);
            }
            Tick++;
            if (Health <= 0) State = Phase.Defeat;
            else if (Spawned == Map.WaveSize && runners.Count == 0) State = Phase.Victory;
        }
    }
}
