using System;
using System.Collections.Generic;
using System.IO;

namespace Hxls.Content
{
    // Only complete, immutable maps may reach the simulation.
    public sealed class Stage
    {
        private readonly StageDraft snapshot;

        public string Id => snapshot.Id;
        public string Title => snapshot.Title;
        public int Width => snapshot.Width;
        public int Height => snapshot.Height;
        public IReadOnlyList<int> Route => snapshot.Route;
        public RoadNetwork Network => snapshot.Network ?? snapshot.Sketch?.Preview;
        public int UnitCount => snapshot.UnitCount;
        public int WaveSize => snapshot.WaveSize;
        public int SpawnInterval => snapshot.SpawnInterval;
        public int TravelTicks => snapshot.TravelTicks;
        public StageRules Rules => snapshot.Rules;
        public int Health => snapshot.Health;

        public Stage(StageDraft draft)
        {
            if (draft == null) throw new ArgumentNullException(nameof(draft));
            if (!draft.IsPlayable)
                throw new InvalidDataException(draft.Network != null ? "A network needs at least one deployment site" :
                    draft.Sketch == null ? "route needs two or more cells" : $"Road sketch is incomplete: {draft.Sketch.Issue}");
            snapshot = draft;
        }

        public static Stage Parse(string json) => new Stage(StageDraft.Parse(json));
    }
}
