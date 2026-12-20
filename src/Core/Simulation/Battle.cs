using System;
using System.Collections.Generic;
using Hxls.Content;

namespace Hxls.Simulation
{
    public enum Phase { Planning, Running, Victory, Defeat }

    public sealed partial class Battle
    {
        public const int TickRate = UnitStats.TicksPerSecond;
        public const int TowerLimit = 2;
        public const int Cooldown = UnitCatalog.BeaconIntervalTicks;
        private readonly List<Runner> runners = new List<Runner>();
        private bool busy, playerPaused;
        private long lastInstance;
        public Stage Map { get; }
        public PlayerActions Actions { get; private set; }
        public Phase State { get; private set; }
        public bool PlayerPaused => playerPaused;
        public bool IsPaused => PlayerPaused || Tutorial?.PausesClock == true || TriggerPaused;
        public int Tick { get; private set; }
        public int Health { get; private set; }
        public int Spawned { get; private set; }
        public int Defeated { get; private set; }
        public IReadOnlyList<Runner> Runners { get; }

        public Battle(Stage map) : this(map, requireOpeningIntel: false) { }

        public Battle(Stage map, bool requireOpeningIntel)
        {
            Map = map ?? throw new ArgumentNullException(nameof(map));
            if (requireOpeningIntel && map.Network == null)
                throw new ArgumentException("Opening intel requires a road network.", nameof(requireOpeningIntel));
            Actions = new PlayerActions(this, requireOpeningIntel);
            economy = new BattleEconomy(map.Rules, map.Catalog);
            ground = FilterRoster(SiteKind.Ground);
            platforms = FilterRoster(SiteKind.Platform);
            // Choose the rule once. Buying or removing a distant guard cannot
            // change how a contested point is resolved elsewhere on the map.
            foreach (var unit in ground)
                if (unit.BlockRange > 0) { spatialRules = true; break; }
            Health = map.Health;
            deployments = new Deployment[map.Network?.Sites.Count ?? map.Width * map.Height];
            if (map.Network != null)
            {
                routeStops = new IReadOnlyList<RoadStop>[map.Network.Routes.Count];
                for (int i = 0; i < routeStops.Length; i++) routeStops[i] = map.Network.StopsOn(i);
                WaveStartTick = map.Network.Waves[0].Delay;
            }
            DeploymentOrder = deploymentOrder.AsReadOnly();
            Runners = runners.AsReadOnly();
        }

        internal PlayerActionIssue CheckAction(PlayerActions source, bool requiresNetwork = true)
        {
            if (source != Actions) return PlayerActionIssue.StaleRun;
            if (busy) return PlayerActionIssue.Busy;
            if (requiresNetwork && Map.Network == null) return PlayerActionIssue.WrongMap;
            return PlayerActionIssue.None;
        }

        public void Start() => TryStart(Actions);

        internal PlayerActionIssue TryStart(PlayerActions source)
        {
            var issue = CheckAction(source, requiresNetwork: false);
            if (issue != PlayerActionIssue.None) return issue;
            if (State != Phase.Planning) return PlayerActionIssue.WrongPhase;
            if (source.RequiresOpeningIntel && !source.OpeningIntelViewed) return PlayerActionIssue.IntelRequired;
            busy = true;
            try
            {
                State = Phase.Running;
                economy.Sync(State, Tick);
                Tutorial?.Started();
                RecordFact(BattleFactKind.Started, Tick);
                PublishFacts();
                return PlayerActionIssue.None;
            }
            finally { EndOperation(); }
        }

        // Pause only suspends the clock. Trading still uses the running refund schedule.
        public void SetPaused(bool paused)
        {
            if (!busy && State == Phase.Running) playerPaused = paused;
        }

        public void Reset()
        {
            if (busy) return;
            busy = true;
            try
            {
                foreach (var slot in deploymentOrder)
                {
                    var defender = deployments[slot];
                    Release(defender);
                    if (defender.Target != null) defender.EndAttack();
                    deployments[slot] = null;
                }
                foreach (var runner in runners)
                    if (runner.Target != null) runner.EndAttack();
                deploymentOrder.Clear();
                runners.Clear();
                contacts.Clear();
                economy.Reset();
                State = Phase.Planning;
                playerPaused = false;
                Health = Map.Health;
                Tick = Spawned = Defeated = WaveIndex = Blocks = waveSpawned = 0;
                WaveStartTick = Map.Network?.Waves[0].Delay ?? 0;
                Actions = new PlayerActions(this, Actions.RequiresOpeningIntel);
                tutorial = Tutorial?.NewRun();
                factSequence = 0;
                RecordFact(BattleFactKind.Reset, Tick);
                PublishFacts(DeploymentChange.Reset);
            }
            finally { EndOperation(); }
        }

        // Inputs have already committed at this boundary. Departures use the old Tick.
        // Defenders act in placement order, then survivors in spawn order. Remove deaths
        // and release seats before moving. Complete the clock, decide the wave/outcome,
        // then pay through that completed tick (including the terminal step).
        public void Step()
        {
            if (busy || IsPaused || State != Phase.Running) return;
            busy = true;
            try
            {
                if (Map.Network != null) SpawnWave(Map.Network);
                else if (Spawned < Map.WaveSize && Tick % Map.SpawnInterval == 0)
                    Spawn(new Runner(++lastInstance, ++Spawned, EnemyCatalog.Raider, CellCenter(Map.Route[0])));

                RefreshContacts();
                foreach (int slot in deploymentOrder) Act(deployments[slot]);
                foreach (var runner in runners)
                    if (runner.Life > 0) Act(runner);
                ClearCasualties();
                MoveRunners();
                for (int i = runners.Count - 1; i >= 0; i--)
                    if (Finished(runners[i]))
                    {
                        var leaked = runners[i];
                        RemoveRunner(leaked);
                        runners.RemoveAt(i);
                        int beforeLeak = Health;
                        if (Health > 0) Health--;
                        RecordFact(BattleFactKind.Leaked, Tick + 1, leaked, amount: beforeLeak - Health);
                    }

                Tick++;
                foreach (int slot in deploymentOrder) deployments[slot].UpdateClock(Tick);
                foreach (var runner in runners) runner.UpdateClock(Tick);
                if (Health == 0) State = Phase.Defeat;
                else if (runners.Count == 0) CheckWave();
                if (State == Phase.Defeat) RecordFact(BattleFactKind.Defeat, Tick);
                else if (State == Phase.Victory) RecordFact(BattleFactKind.Victory, Tick);

                int beforeIncome = Balance;
                economy.Sync(State, Tick);
                if (Balance > beforeIncome) RecordFact(BattleFactKind.Income, Tick, amount: Balance - beforeIncome);
                Tutorial?.AfterStep();
                PublishFacts();
            }
            finally { EndOperation(); }
        }

        private void Spawn(Runner runner)
        {
            runners.Add(runner);
            RecordFact(BattleFactKind.Spawned, Tick + 1, runner);
        }

        private MapPosition CellCenter(int cell) => new MapPosition(
            cell % Map.Width * MapPosition.Scale + MapPosition.Scale / 2,
            cell / Map.Width * MapPosition.Scale + MapPosition.Scale / 2);

        private MapPosition GridPosition(int distance)
        {
            int index = distance / MapPosition.Scale;
            var a = CellCenter(Map.Route[index]);
            if (index + 1 == Map.Route.Count) return a;
            var b = CellCenter(Map.Route[index + 1]);
            int t = distance % MapPosition.Scale;
            return new MapPosition(a.X + (b.X - a.X) * t / MapPosition.Scale,
                a.Y + (b.Y - a.Y) * t / MapPosition.Scale);
        }
    }
}
