using System;

namespace Hxls.Content
{
    // Immutable definition shared by enemies and defenders. All per-battle state lives elsewhere.
    public sealed class UnitStats
    {
        public const int TicksPerSecond = 30, NormalSpeed = MapPosition.Scale;
        public const int HealthLimit = 1_000_000, PowerLimit = 1_000_000;
        public const int RangeLimit = 800, RadiusLimit = 100, SpeedLimit = 400, IntervalLimit = 300;

        public int MaxHealth { get; }       // 1..HealthLimit
        public int AttackPower { get; }     // 0..PowerLimit. Zero disables attacking.
        public bool CanAttack => AttackPower > 0;
        public bool IsAir { get; }

        // Horizontal map units (100 per tile). Zero reach permits contact-only attacks.
        public int AttackRange { get; }     // 0..RangeLimit
        public int CollisionRadius { get; } // 0..RadiusLimit

        // Add MoveSpeed to road progress each moving tick, then divide by travelTicks
        // for map distance. Keep the remainder. 100 = 1x, 60 = 0.6x, 0 = stationary.
        public int MoveSpeed { get; }       // 0..SpeedLimit

        // Start-to-start interval includes windup. Only integer ticks govern timing.
        // Rate = 30 / interval, interval = 30 / rate for representable rates.
        public int AttackIntervalTicks { get; } // 1..IntervalLimit, or 0 when disabled
        public int WindupTicks { get; }         // 0..interval-1, or 0 when disabled
        public decimal AttacksPerSecond => CanAttack ? (decimal)TicksPerSecond / AttackIntervalTicks : 0m;

        public UnitStats(int maxHealth, int attackPower, int attackRange, int collisionRadius,
            int moveSpeed, int attackIntervalTicks, int windupTicks, bool isAir)
        {
            MaxHealth = Bound(maxHealth, nameof(maxHealth), 1, HealthLimit);
            AttackPower = Bound(attackPower, nameof(attackPower), 0, PowerLimit);
            AttackRange = Bound(attackRange, nameof(attackRange), 0, CanAttack ? RangeLimit : 0);
            CollisionRadius = Bound(collisionRadius, nameof(collisionRadius), 0, RadiusLimit);
            MoveSpeed = Bound(moveSpeed, nameof(moveSpeed), 0, SpeedLimit);
            AttackIntervalTicks = Bound(attackIntervalTicks, nameof(attackIntervalTicks),
                CanAttack ? 1 : 0, CanAttack ? IntervalLimit : 0);
            WindupTicks = Bound(windupTicks, nameof(windupTicks), 0, CanAttack ? AttackIntervalTicks - 1 : 0);
            IsAir = isAir;
        }

        private static int Bound(int value, string name, int min, int max) =>
            value >= min && value <= max ? value : throw new ArgumentOutOfRangeException(name, value,
                $"Expected an integer in [{min}, {max}]");
    }
}
