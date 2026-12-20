using System;
using System.Collections.Generic;
using Hxls.Content;

namespace Hxls.Simulation
{
    public readonly struct IntelGroup
    {
        public int GroupIndex { get; }
        public int EntranceIndex { get; }
        public string EntranceId { get; }
        public RoadRoute Route { get; }
        public SpawnGroup Group { get; }

        internal IntelGroup(RoadNetwork network, int index, SpawnGroup group)
        {
            GroupIndex = index;
            Group = group;
            Route = network.Routes[group.Route];
            // Air routes have nodes even when they have no roads.
            int point = Route.Nodes[0];
            EntranceIndex = network.EntranceIndex(point);
            EntranceId = network.Points[point].Id;
        }
    }

    // Snapshot of the authored plan, independent of departure order and casualties.
    public sealed class WaveIntel
    {
        public int WaveIndex { get; }
        public int WaveCount { get; }
        public string EntranceId { get; }
        public int WaveTotal { get; }
        public int Count { get; }
        public IReadOnlyList<IntelGroup> Groups { get; }

        internal static WaveIntel Query(RoadNetwork network, int waveIndex, string entranceId)
        {
            if (entranceId == null) return new WaveIntel(network, waveIndex, null);
            // A registered entrance may have no groups in this wave.
            foreach (int point in network.Entrances)
                if (string.Equals(network.Points[point].Id, entranceId, StringComparison.Ordinal))
                    return new WaveIntel(network, waveIndex, entranceId);
            return null;
        }

        private WaveIntel(RoadNetwork network, int waveIndex, string entranceId)
        {
            WaveIndex = waveIndex;
            WaveCount = network.Waves.Count;
            EntranceId = entranceId;
            var wave = network.Waves[waveIndex];
            WaveTotal = wave.Count;
            var groups = new List<IntelGroup>(wave.Groups.Count);
            for (int i = 0; i < wave.Groups.Count; i++)
            {
                var item = new IntelGroup(network, i, wave.Groups[i]);
                if (entranceId != null && item.EntranceId != entranceId) continue;
                groups.Add(item);
                Count += item.Group.Count;
            }
            Groups = groups.AsReadOnly();
        }
    }
}
