using System;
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

            var target = actor.Target;
            if (target.Life == 0 || !InReach(actor, target, true))
            {
                actor.EndAttack();
                return;
            }
            if (Tick < actor.ImpactTick) return;
            actor.EndAttack();
            int amount = target.TakeHit(actor.Stats);
            if (amount > 0) RecordFact(BattleFactKind.Hit, Tick + 1, actor, target, amount);
            if (target is Runner victim)
            {
                if (victim.Life == 0) Defeated++;
                Shot?.Invoke(((Deployment)actor).Slot, victim);
            }
            Hit?.Invoke(actor, target, amount);
        }

        private Runner DefenderTarget(Deployment defender)
        {
            if (!defender.Unit.IsRanged)
            {
                var held = defender.Occupant;
                return held != null && held.Life > 0 && InReach(defender, held) ? held : null;
            }

            // Preserve spawn priority for towers, including equal positions in a formation.
            foreach (var runner in runners)
                if (runner.Life > 0 && defender.Unit.CanHit(runner.Airborne) && InReach(defender, runner) &&
                    !CoveredByPendingHits(runner))
                    return runner;
            return null;
        }

        // Earlier windups still consume their interval if the target dies. Avoid
        // committing another tower once the pending blows already cover its life.
        private bool CoveredByPendingHits(Runner runner)
        {
            int remaining = runner.Life;
            foreach (int slot in deploymentOrder)
            {
                var ally = deployments[slot];
                if (ally.Target == runner) remaining -= ally.Stats.AttackPower;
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

            // Ranged attacks use horizontal centres, including the lateral offset.
            // Melee measures the gap between collision discs, so zero reach means
            // contact. This never lets a flyer claim a ground seat.
            int reach = actor.Stats.AttackRange;
            bool melee = actor is Deployment post ? !post.Unit.IsRanged : !actor.Stats.IsAir;
            if (melee) reach += actor.Stats.CollisionRadius + target.Stats.CollisionRadius;
            // Once locked, a moving target must clear the circle completely to dodge.
            else if (locked) reach += target.Stats.CollisionRadius;
            return actor.Position.DistanceSquared(target.Position) <= reach * reach;
        }

        private void ClearCasualties()
        {
            // Complete both attack passes before changing deployment order.
            for (int i = deploymentOrder.Count - 1; i >= 0; i--)
            {
                var post = deployments[deploymentOrder[i]];
                if (post.Life == 0) RemoveDestroyed(post);
                else if (post.Occupant != null && post.Occupant.ReleaseTick <= Tick) Release(post);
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
            if (runner.HeldAt >= 0) Release(deployments[runner.HeldAt]);
            if (runner.Target != null) runner.EndAttack();
            foreach (int slot in deploymentOrder)
                if (deployments[slot].Target == runner) deployments[slot].EndAttack();
        }
    }
}
