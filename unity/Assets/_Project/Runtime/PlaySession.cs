using System;
using Hxls.Content;
using Hxls.Simulation;

namespace Hxls.Player
{
    // A replacement battle (retry, tutorial) keeps the outer return point intact.
    internal sealed class PlaySession : IDisposable
    {
        private Battle suspended;
        private double suspendedTime;
        public BattleDriver Active { get; private set; }
        public bool InTrial => suspended != null;
        public bool FromCatalog { get; private set; }
        public int Speed { get; private set; } = 1;

        public void CycleSpeed() => Speed = Speed == 4 ? 1 : Speed * 2;

        public void Replace(Battle next, Action<int> lost, double remainder = 0)
        {
            Active?.Dispose();
            Active = new BattleDriver(next, remainder, lost);
        }

        public void BeginTrial(Stage stage, bool fromCatalog, Action<int> lost)
        {
            var next = new Battle(stage);
            if (!InTrial)
            {
                suspended = Active.Game;
                suspendedTime = Active.Remainder;
                FromCatalog = fromCatalog;
            }
            Replace(next, lost);
        }

        public void ReturnToStudio(Action<int> lost)
        {
            if (InTrial)
            {
                Replace(suspended, lost, suspendedTime);
                suspended = null;
                suspendedTime = 0;
                Speed = 1;
                FromCatalog = false;
            }
            Active.Unbind();
        }

        public void Dispose()
        {
            Active?.Dispose();
            Active = null;
            suspended = null;
        }
    }
}
