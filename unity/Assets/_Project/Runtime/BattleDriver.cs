using System;
using Hxls.Simulation;

namespace Hxls.Player
{
    // One driver per active run. A retry or reset cannot inherit old input bindings.
    internal sealed class BattleDriver : IDisposable
    {
        private readonly Action<int> lost;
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

        public void Bind() => Input = Game.Actions;
        public void Unbind() => Input = null;
        public void DiscardTime() => Remainder = 0;
        public void MarkSynced() => DeploymentsChanged = false;

        private void OnDeploymentChanged(DeploymentChange change, Deployment previous, Deployment current)
        {
            DeploymentsChanged = true;
            Traded = change != DeploymentChange.Reset;
            if (change == DeploymentChange.Destroyed) lost(previous.Slot);
        }

        public void Advance(double ticks, Action onCommittedFailure)
        {
            if (Game.State != Phase.Running || Game.IsPaused) return;
            Remainder += ticks;
            while (Remainder >= 1 && Game.State == Phase.Running && !Game.IsPaused)
            {
                int before = Game.Tick;
                try { Game.Step(); }
                catch when (Game.Tick > before)
                {
                    // A failed observer cannot roll back a step or have it consumed twice.
                    Remainder = Game.IsPaused || Game.State != Phase.Running ? 0 : Remainder - 1;
                    onCommittedFailure();
                    throw;
                }
                Remainder--;
            }
            if (Game.TriggerPaused ||
                (Game.Tutorial != null && (Game.State != Phase.Running || Game.IsPaused)))
                DiscardTime();
        }

        public void Dispose()
        {
            Unbind();
            Game.DeploymentChanged -= OnDeploymentChanged;
        }
    }
}
