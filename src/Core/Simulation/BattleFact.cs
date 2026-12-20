using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;

namespace Hxls.Simulation
{
    public enum BattleFactKind
    {
        Started, Deployed, Hit, Blocked, Income, Spawned, Victory, Defeat, Reset,
        Withdrawn, Destroyed, Leaked, WaveCleared
    }

    // Snapshot of the actor at occurrence. Only hits and blocks have a target.
    public readonly struct BattleFact
    {
        public BattleFactKind Kind { get; }
        public int Tick { get; }
        public long Sequence { get; }
        public long SourceId { get; }
        public long TargetId { get; }
        public string SiteId { get; }
        public string UnitId { get; }
        public int Amount { get; }
        public int WaveIndex { get; }

        internal BattleFact(BattleFactKind kind, int tick, long sequence, int waveIndex,
            long sourceId, long targetId, string siteId, string unitId, int amount)
        {
            Kind = kind;
            Tick = tick;
            Sequence = sequence;
            WaveIndex = waveIndex;
            SourceId = sourceId;
            TargetId = targetId;
            SiteId = siteId;
            UnitId = unitId;
            Amount = amount;
        }
    }

    public sealed partial class Battle
    {
        private readonly List<BattleFact> pendingFacts = new List<BattleFact>();
        private long factSequence;
        private ExceptionDispatchInfo observerFailure;

        public event Action<BattleFact> FactCommitted;
        partial void OnFactCommitted(BattleFact fact);

        private void RecordFact(BattleFactKind kind, int completedTick, Combatant source = null,
            Combatant target = null, int amount = 0)
        {
            var post = source as Deployment;
            string site = post == null ? null : Map.Network?.Sites[post.Slot].Id;
            string unit = post?.Unit.Id ?? (source as Runner)?.EnemyId;
            pendingFacts.Add(new BattleFact(kind, completedTick, ++factSequence, WaveIndex,
                source?.InstanceId ?? 0, target?.InstanceId ?? 0, site, unit, amount));
        }

        // Only catch calls out to observers. Internal failures must still escape at their source.
        // Preserve the first observer's stack without allocating on the normal combat path.
        private void RememberObserverFailure(Exception error) =>
            observerFailure ??= ExceptionDispatchInfo.Capture(error);

        private void NotifyDeployment(DeploymentChange change, Deployment previous, Deployment current)
        {
            try { DeploymentChanged?.Invoke(change, previous, current); }
            catch (Exception error) { RememberObserverFailure(error); }
        }

        // Publish only at a committed boundary, while the originating operation is still busy.
        private void PublishFacts(DeploymentChange? change = null, Deployment previous = null, Deployment current = null)
        {
            // Commit the entire batch before notifying anyone. An exception in
            // the first observer must not skip a later match in the same step.
            foreach (var fact in pendingFacts) OnFactCommitted(fact);
            if (change.HasValue) NotifyDeployment(change.Value, previous, current);
            foreach (var fact in pendingFacts)
            {
                try { FactCommitted?.Invoke(fact); }
                catch (Exception error)
                {
                    RememberObserverFailure(error);
                    break; // As before, a failed fact notification ends external delivery of this batch.
                }
            }
            observerFailure?.Throw();
        }

        private void EndOperation()
        {
            // Even a throwing callback must not leave a partial batch for the next command.
            pendingFacts.Clear();
            observerFailure = null;
            busy = false;
        }
    }
}
