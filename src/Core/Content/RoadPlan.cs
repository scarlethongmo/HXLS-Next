using System;
using System.Collections.Generic;
using System.Linq;

namespace Hxls.Content
{
    // One plan for a road sketch, an authored network and the battle snapshot.
    // A suggested plan is derived from the drawing and never written to a sketch.
    public sealed class RoadPlan
    {
        public const int MaxWaves = 8, MaxName = 32;
        public IReadOnlyList<RoadRoute> Routes { get; }
        public IReadOnlyList<Wave> Waves { get; }
        public bool IsCustom { get; }

        internal RoadPlan(IReadOnlyList<RoadRoute> routes, IReadOnlyList<Wave> waves, bool custom)
        {
            Routes = routes;
            Waves = waves;
            IsCustom = custom;
        }

        internal static bool ValidName(string name) =>
            !string.IsNullOrWhiteSpace(name) && name.Length <= MaxName && name == name.Trim() &&
            !name.Any(char.IsControl) && !name.Contains('\u2028') && !name.Contains('\u2029');

        internal static RoadPlan Suggest(IReadOnlyList<RoadRoute> routes, bool custom = false)
        {
            var waves = new List<Wave>();
            for (int i = 0; i < routes.Count; i += RoadNetwork.MaxGroups)
            {
                var groups = new List<SpawnGroup>();
                for (int j = 0; j < RoadNetwork.MaxGroups && i + j < routes.Count; j++)
                    groups.Add(new SpawnGroup(i + j, 2, 72, j * 32));
                waves.Add(new Wave(i == 0 ? 0 : 30, groups.AsReadOnly()));
            }
            return new RoadPlan(routes, waves.AsReadOnly(), custom);
        }

        internal RoadPlan Rebind(IReadOnlyList<Waypoint> points, IReadOnlyList<Road> roads,
            int core, Func<RoadRoute, IEnumerable<int>> update)
        {
            var routes = Routes.Select(r => new RoadRoute(r.Id, Array.AsReadOnly(update(r).ToArray()),
                roads, points, core, r.Name)).ToList();
            return new RoadPlan(routes.AsReadOnly(), Waves, IsCustom);
        }
    }
}
