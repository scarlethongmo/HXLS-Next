using System;
using Hxls.Simulation;

namespace Hxls.Player
{
    // One driver per active run. A retry or reset cannot inherit old input bindings.
    internal sealed class BattleDriver : IDisposable
    {
        private readonly Action<int> lost;
        private bool disposed, stepping;
        public Battle Game { get; }
        public PlayerActions Input { get; private set; }
        public double Remainder { get; private set; }
        public bool DeploymentsChanged { get; private set; }
        public bool Traded { get; private set; }
        public bool Bound => Input != null && Input == Game.Actions;

        public BattleDriver(Battle game, double remainder, Action<int> lost)
        {
            Game = game;
            Remainder = remainder;
            this.lost = lost;
            Traded = game.DeploymentOrder.Count != 0;
            game.DeploymentChanged += OnDeploymentChanged;
        }

        public void Bind()
        {
            if (!disposed) Input = Game.Actions;
        }
        public void Unbind() => Input = null;
        public void DiscardTime() => Remainder = 0;
        public void MarkSynced() => DeploymentsChanged = false;

        private void OnDeploymentChanged(DeploymentChange change, Deployment previous, Deployment current)
        {
            DeploymentsChanged = true;
            Traded = change != DeploymentChange.Reset;
            if (change == DeploymentChange.Destroyed) lost?.Invoke(previous.Slot);
        }

        public void Advance(double ticks, Action onCommittedFailure)
        {
            if (disposed || stepping || Game.State != Phase.Running || Game.IsPaused) return;
            Remainder += ticks;
            while (!disposed && Remainder >= 1 && Game.State == Phase.Running && !Game.IsPaused)
            {
                int before = Game.Tick;
                stepping = true;
                // A commit observer may suspend this run. Snapshot the unconsumed time only.
                Remainder--;
                try { Game.Step(); }
                catch
                {
                    if (Game.Tick == before) Remainder++;
                    else if (!disposed)
                    {
                        if (Game.IsPaused || Game.State != Phase.Running) DiscardTime();
                        onCommittedFailure();
                    }
                    throw;
                }
                finally { stepping = false; }
            }
            if (Game.TriggerPaused ||
                (Game.Tutorial != null && (Game.State != Phase.Running || Game.IsPaused)))
                DiscardTime();
        }

        public void Dispose()
        {
            disposed = true;
            Unbind();
            Game.DeploymentChanged -= OnDeploymentChanged;
        }
    }
}
