using System;
using System.Linq;
using Hxls.Content;

namespace Hxls.Simulation
{
    public sealed partial class Battle
    {
        public event Action<int, Runner> Shot;
        // Attacker, target and actual life lost after clamping overkill.
        public event Action<Combatant, Combatant, int> Hit;

        private void Act(Combatant actor)
        {
            if (actor.Attack == AttackPhase.Disabled || actor.Attack == AttackPhase.Cooldown) return;
            if (actor.Attack == AttackPhase.Ready)
            {
                Combatant chosen = actor is Deployment post ? DefenderTarget(post) : EnemyTarget((Runner)actor);
                if (chosen == null) return;
                actor.BeginAttack(chosen, Tick);
            }

            // An area attack commits to a map position. The original runner may
            // leave, die or move out of reach without cancelling the effect.
            if (actor.AimPoint is MapPosition center)
            {
                if (Tick < actor.ImpactTick) return;
                actor.EndAttack();
                var tower = (Deployment)actor;
                int radius = tower.Unit.AreaRadius;
                // Runners remain in spawn order until the cleanup pass. Each
                // living, eligible centre in the closed disk is hit once.
                foreach (var runner in runners)
                    if (runner.Life > 0 && tower.Unit.CanHit(runner.Airborne) &&
                        center.DistanceSquared(runner.Position) <= radius * radius)
                        ApplyHit(tower, runner);
                return;
            }

            var target = actor.Target;
            if (target.Life == 0 || !InReach(actor, target, true))
            {
                actor.EndAttack();
                return;
            }
            if (Tick < actor.ImpactTick) return;
            actor.EndAttack();
            ApplyHit(actor, target);
        }

        private void ApplyHit(Combatant actor, Combatant target)
        {
            int amount = target.TakeHit(actor.Stats);
            if (amount > 0) RecordFact(BattleFactKind.Hit, Tick + 1, actor, target, amount);
            if (target is Runner victim)
            {
                if (victim.Life == 0) Defeated++;
                int slot = ((Deployment)actor).Slot;
                try { Shot?.Invoke(slot, victim); }
                catch (Exception error) { RememberObserverFailure(error); }
            }
            try { Hit?.Invoke(actor, target, amount); }
            catch (Exception error) { RememberObserverFailure(error); }
        }

        private Runner DefenderTarget(Deployment defender)
        {
            if (!defender.Unit.IsRanged)
            {
                // An earlier attacker can kill the first occupant before cleanup.
                for (int i = 0; i < defender.Occupants.Count; i++)
                {
                    var held = defender.Occupants[i];
                    if (InContact(defender, held)) return held;
                }
                return null;
            }

            // Preserve spawn priority for towers, including equal positions in a formation.
            foreach (var runner in runners)
                if (runner.Life > 0 && defender.Unit.CanHit(runner.Airborne) && InReach(defender, runner) &&
                    (defender.Unit.AreaRadius > 0 || !CoveredByPendingHits(runner)))
                    return runner;
            return null;
        }

        // Earlier windups still consume their interval if the target dies. Avoid
        // committing another single-target tower when pending blows cover its life.
        private bool CoveredByPendingHits(Runner runner)
        {
            int remaining = runner.Life;
            foreach (int slot in deploymentOrder)
            {
                var ally = deployments[slot];
                // A fixed point makes no promise of hitting this particular runner.
                if (!ally.AimPoint.HasValue && ally.Target == runner) remaining -= ally.Stats.AttackPower;
            }
            return remaining <= 0;
        }

        private Deployment EnemyTarget(Runner runner)
        {
            if (!runner.Airborne)
            {
                // A ground fight requires an actual seat. A nearby crossing or
                // another lane's engagement never turns into a second roadblock.
                var blocker = DeploymentAt(runner.HeldAt);
                return blocker != null && blocker.Life > 0 && InReach(runner, blocker) ? blocker : null;
            }

            Deployment closest = null;
            int best = int.MaxValue;
            foreach (int slot in deploymentOrder)
            {
                var post = deployments[slot];
                if (post.Life == 0 || !InReach(runner, post)) continue;
                int distance = runner.Position.DistanceSquared(post.Position);
                if (closest == null || distance < best || (distance == best && post.InstanceId < closest.InstanceId))
                {
                    closest = post;
                    best = distance;
                }
            }
            return closest;
        }

        private bool InReach(Combatant actor, Combatant target, bool locked = false)
        {
            if (Map.Network == null)
            {
                // v1 limits the beacon to the eight neighbours of the logical path
                // cell. Range is measured between grid centres on this legacy map.
                int cell = Map.Route[((Runner)target).Progress / Map.TravelTicks];
                int slot = ((Deployment)actor).Slot;
                return Math.Abs(slot % Map.Width - cell % Map.Width) <= 1 &&
                    Math.Abs(slot / Map.Width - cell / Map.Width) <= 1 &&
                    actor.Position.DistanceSquared(CellCenter(cell)) <= actor.Stats.AttackRange * actor.Stats.AttackRange;
            }

            if (actor is Deployment post && !post.Unit.IsRanged)
                return InContact(post, (Runner)target);
            if (actor is Runner runner && !runner.Airborne)
                return InContact((Deployment)target, runner);

            // Ranged attacks still see the lateral offset. Once locked, a moving
            // target must clear the circle completely to dodge.
            int reach = actor.Stats.AttackRange + (locked ? target.Stats.CollisionRadius : 0);
            return actor.Position.DistanceSquared(target.Position) <= reach * reach;
        }

        private bool InContact(Deployment post, Runner runner)
        {
            if (post.Life <= 0 || runner.Life <= 0 || runner.Airborne ||
                runner.HeldAt != post.Slot || DeploymentAt(post.Slot) != post || !post.Occupants.Contains(runner))
                return false;

            // The stop binds this pair even when a formation puts their discs
            // apart. An unarmed trap only delays movement and grants no reach.
            if (post.Unit.Role == DefenderRole.Duelist) return true;
            int reach = runner.Stats.AttackRange + runner.Stats.CollisionRadius + post.Stats.CollisionRadius;
            return runner.Position.DistanceSquared(post.Position) <= reach * reach;
        }

        private void ClearCasualties()
        {
            // Complete both attack passes before changing deployment order.
            for (int i = deploymentOrder.Count - 1; i >= 0; i--)
            {
                var post = deployments[deploymentOrder[i]];
                if (post.Life == 0) RemoveDestroyed(post);
                else if (post.Unit.Role == DefenderRole.Trap)
                {
                    for (int j = post.Occupants.Count - 1; j >= 0; j--)
                    {
                        var held = post.Occupants[j];
                        if (held.ReleaseTick <= Tick) Release(post, held);
                    }
                }
            }
            for (int i = runners.Count - 1; i >= 0; i--)
                if (runners[i].Life == 0)
                {
                    RecordFact(BattleFactKind.Destroyed, Tick + 1, runners[i]);
                    RemoveRunner(runners[i]);
                    runners.RemoveAt(i);
                }
        }

        private void RemoveRunner(Runner runner)
        {
            if (runner.HeldAt >= 0) Release(deployments[runner.HeldAt], runner);
            if (runner.Target != null) runner.EndAttack();
            foreach (int slot in deploymentOrder)
            {
                var post = deployments[slot];
                if (post.Target == runner && !post.AimPoint.HasValue) post.EndAttack();
            }
        }
    }
}
