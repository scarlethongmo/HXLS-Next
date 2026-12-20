using System;
using System.Collections.Generic;
using Hxls.Content;

namespace Hxls.Simulation
{
    public enum AttackPhase { Disabled, Ready, Windup, Cooldown }

    // Tick values use the same zero-based clock as Shot. At Tick == ImpactTick
    // the attack is still pending until that step resolves, so input can cancel it.
    public abstract class Combatant
    {
        public long InstanceId { get; }
        public UnitStats Stats { get; }
        public int Life { get; private set; }
        public float HealthRatio => (float)Life / Stats.MaxHealth;
        public MapPosition Position { get; internal set; }
        public AttackPhase Attack { get; private set; }
        public int ReadyTick { get; private set; }
        public int ImpactTick { get; private set; } = -1;
        public Combatant Target { get; private set; }
        // Area attacks keep the original impact position even after the initial target has left.
        public MapPosition? AimPoint { get; private set; }
        public long? TargetInstanceId => Target?.InstanceId;

        internal Combatant(long instanceId, UnitStats stats, MapPosition position)
        {
            InstanceId = instanceId;
            Stats = stats;
            Position = position;
            Life = stats.MaxHealth;
            Attack = stats.CanAttack ? AttackPhase.Ready : AttackPhase.Disabled;
        }

        // As before, the opening duel blow lands one interval after contact.
        // Start winding up early enough to include the windup in that interval.
        internal void PrepareDuel(int tick)
        {
            ReadyTick = Math.Max(ReadyTick, tick + Stats.AttackIntervalTicks - Stats.WindupTicks);
            Attack = AttackPhase.Cooldown;
        }

        internal void BeginAttack(Combatant target, int tick)
        {
            Target = target;
            AimPoint = this is Deployment post && post.Unit.AreaRadius > 0 ? target.Position : (MapPosition?)null;
            ImpactTick = tick + Stats.WindupTicks;
            ReadyTick = tick + Stats.AttackIntervalTicks;
            Attack = AttackPhase.Windup;
        }

        // Cancellation spends the interval too. Losing a target never permits a
        // new strike against its replacement on the same attack clock.
        internal void EndAttack()
        {
            Target = null;
            AimPoint = null;
            ImpactTick = -1;
            Attack = AttackPhase.Cooldown;
        }

        internal void UpdateClock(int tick)
        {
            if (Attack == AttackPhase.Cooldown && tick >= ReadyTick) Attack = AttackPhase.Ready;
        }

        internal int TakeHit(UnitStats source)
        {
            int amount = Math.Min(Life, source.AttackPower);
            Life -= amount;
            return amount;
        }
    }

    public sealed class Deployment : Combatant
    {
        public int Slot { get; }
        public Defender Unit { get; }
        private readonly List<Runner> occupants = new List<Runner>();
        public IReadOnlyList<Runner> Occupants { get; }
        public Runner Occupant => occupants.Count == 0 ? null : occupants[0];
        public int BlockUsed { get; private set; }
        internal DefenderReceipt Receipt { get; }

        internal bool CanBlock(Runner runner) =>
            Life > 0 && runner.Life > 0 && !runner.Airborne && runner.HeldAt < 0 &&
            runner.Enemy.BlockCost > 0 && runner.Enemy.BlockCost <= Unit.BlockCapacity - BlockUsed;

        internal void Hold(Runner runner)
        {
            if (!CanBlock(runner)) throw new InvalidOperationException("Invalid block assignment.");
            occupants.Add(runner);
            BlockUsed += runner.Enemy.BlockCost;
            runner.HeldAt = Slot;
        }

        internal void Drop(Runner runner)
        {
            if (runner.HeldAt != Slot || !occupants.Remove(runner))
                throw new InvalidOperationException("Broken block relation.");
            BlockUsed -= runner.Enemy.BlockCost;
            runner.HeldAt = -1;
        }

        internal Deployment(long id, int slot, MapPosition position, Defender unit, DefenderReceipt receipt)
            : base(id, unit.Stats, position)
        {
            Slot = slot;
            Unit = unit;
            Occupants = occupants.AsReadOnly();
            Receipt = receipt;
        }
    }

    public sealed class Runner : Combatant
    {
        // Id retains the original one-based spawn number for replays.
        public int Id { get; }
        public EnemyDefinition Enemy { get; }
        public string EnemyId => Enemy.Id;
        public RoadRoute Route { get; }
        public bool Airborne => Stats.IsAir;
        public int Lateral { get; }
        public int HeldAt { get; internal set; } = -1;
        public int Progress => Route == null ? ScaledProgress / MapPosition.Scale : 0;
        public int RoadProgress => Route != null ? ScaledProgress : 0;
        // Map units multiplied by TravelTicks. Divide only when sampling the path.
        internal int ScaledProgress;
        public int LastAdvance { get; internal set; } // Scaled distance travelled on the previous step.
        public MapPosition PreviousPosition { get; internal set; }
        internal int ReleaseTick;
        // A withdrawal consumes one pass. ExitAt is a proposed route progress,
        // not permission to clear a pass that another guard interrupted earlier.
        internal struct ReleaseBand
        {
            public bool FromPoint;
            public MapPosition Center;
            public int Radius, FarthestSquared, ExitAt;
        }
        internal ReleaseBand[] Releases;
        internal readonly IReadOnlyList<RoadStop> Stops;
        internal int NextStop;

        internal Runner(long instanceId, int id, EnemyDefinition enemy, MapPosition position,
            RoadRoute route = null, IReadOnlyList<RoadStop> stops = null, int lateral = 0)
            : base(instanceId, enemy.Stats, position)
        {
            Id = id;
            Enemy = enemy;
            PreviousPosition = position;
            Route = route;
            Stops = stops;
            Lateral = lateral;
        }
    }
}
