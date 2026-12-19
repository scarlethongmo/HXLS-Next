using System;
using System.Collections.Generic;
using System.Linq;

namespace Hxls.Content
{
    public enum PlanIssue
    {
        None, Unavailable, Outside, InvalidPath, InvalidName, DuplicateName, RouteInUse,
        RouteLimit, WaveLimit, GroupLimit, LastWave, LastGroup
    }

    public sealed partial class DraftEditor
    {
        private PlanIssue ApplyPlan(RoadPlan plan)
        {
            var d = Current;
            if (d.Sketch != null)
            {
                var sketch = d.Sketch.WithPlan(plan, d.Width, d.Height);
                Record(d);
                Current = d.WithSketch(sketch, d.Title, d.TravelTicks, d.Health);
            }
            else ReplaceNetwork(d.Network.WithPlan(plan));
            return PlanIssue.None;
        }

        public PlanIssue AdoptPlan()
        {
            EndStroke();
            var plan = Current.Plan;
            if (Current.Sketch == null || plan == null) return PlanIssue.Unavailable;
            return plan.IsCustom ? PlanIssue.None : ApplyPlan(new RoadPlan(plan.Routes, plan.Waves, true));
        }

        public PlanIssue UseAutomaticPlan()
        {
            EndStroke();
            if (Current.Sketch == null) return PlanIssue.Unavailable;
            return Current.Sketch.AutomaticPlan ? PlanIssue.None : ApplyPlan(null);
        }

        // First hand-picked path on an automatic sketch starts a fresh plan, even
        // when there are more than eight possible paths and no suggestion exists.
        public PlanIssue AddRoute(string name, IReadOnlyList<int> path) => WriteRoute(-1, name, path);

        public PlanIssue RenameRoute(int route, string name)
        {
            if (route < 0 || route >= (Current.Plan?.Routes.Count ?? 0)) return PlanIssue.Outside;
            return WriteRoute(route, name, Current.Plan.Routes[route].Roads);
        }

        public PlanIssue ReplaceRoute(int route, string name, IReadOnlyList<int> path) =>
            route < 0 ? PlanIssue.Outside : WriteRoute(route, name, path);

        private PlanIssue WriteRoute(int index, string name, IReadOnlyList<int> path)
        {
            EndStroke();
            var d = Current;
            if (d.IsGrid) return PlanIssue.Unavailable;
            var plan = index < 0 && d.Sketch?.AutomaticPlan == true ? null : d.Plan;
            var routes = plan?.Routes.ToList() ?? new List<RoadRoute>();
            if (index >= routes.Count) return PlanIssue.Outside;
            if (index < 0 && routes.Count >= RoadNetwork.MaxRoutes) return PlanIssue.RouteLimit;
            if (!RoadPlan.ValidName(name)) return PlanIssue.InvalidName;
            if (routes.Where((_, i) => i != index).Any(r => r.Name == name)) return PlanIssue.DuplicateName;

            var roads = d.Sketch?.Roads ?? d.Network.Roads;
            var points = d.Sketch?.Points ?? d.Network.Points;
            var entrances = d.Sketch?.Entrances ?? d.Network.Entrances;
            int core = d.Sketch?.Core ?? d.Network.Core;
            if (path == null || path.Count == 0 || path.Count > RoadNetwork.MaxSteps) return PlanIssue.InvalidPath;
            var steps = path.ToList().AsReadOnly();
            int node = -1;
            foreach (int i in steps)
            {
                if (i < 0 || i >= roads.Count || roads[i].From == core ||
                    (node < 0 ? !entrances.Contains(roads[i].From) : roads[i].From != node))
                    return PlanIssue.InvalidPath;
                node = roads[i].To;
            }
            if (node != core) return PlanIssue.InvalidPath;
            if (index >= 0 && routes[index].Name == name && routes[index].Roads.SequenceEqual(steps))
                return PlanIssue.None;

            string id = index < 0 ? RoadNetwork.FreshId("path", routes.Select(r => r.Id)) : routes[index].Id;
            var route = new RoadRoute(id, steps, roads, points, core, name);
            if (index < 0) routes.Add(route);
            else routes[index] = route;
            return ApplyPlan(plan == null ? RoadPlan.Suggest(routes.AsReadOnly(), true)
                : new RoadPlan(routes.AsReadOnly(), plan.Waves, true));
        }

        public PlanIssue DeleteRoute(int index)
        {
            EndStroke();
            var plan = Current.Plan;
            if (index < 0 || index >= (plan?.Routes.Count ?? 0)) return PlanIssue.Outside;
            if (plan.Waves.Any(w => w.Groups.Any(g => g.Route == index))) return PlanIssue.RouteInUse;

            // Indices are local to a snapshot. All surviving references keep their route id.
            var routes = plan.Routes.ToList();
            routes.RemoveAt(index);
            var waves = plan.Waves.Select(w => new Wave(w.Delay, w.Groups.Select(g =>
                g.Route < index ? g : new SpawnGroup(g.Route - 1, g.Count, g.Interval, g.Delay)).ToList().AsReadOnly()));
            return ApplyPlan(new RoadPlan(routes.AsReadOnly(), waves.ToList().AsReadOnly(), true));
        }

        private PlanIssue ApplyWaves(List<Wave> waves) =>
            ApplyPlan(new RoadPlan(Current.Plan.Routes, waves.AsReadOnly(), true));

        private bool HasWave(int wave) => wave >= 0 && wave < (Current.Plan?.Waves.Count ?? 0);

        private PlanIssue ChangeWave(int wave, int delay, IReadOnlyList<SpawnGroup> groups)
        {
            var waves = Current.Plan.Waves.ToList();
            waves[wave] = new Wave(delay, groups);
            return ApplyWaves(waves);
        }

        public PlanIssue SetWaveDelay(int wave, int delay)
        {
            EndStroke();
            if (!HasWave(wave) || delay < 0 || delay > RoadNetwork.MaxDelay) return PlanIssue.Outside;
            var previous = Current.Plan.Waves[wave];
            return previous.Delay == delay ? PlanIssue.None : ChangeWave(wave, delay, previous.Groups);
        }

        public PlanIssue AddWave(int route)
        {
            EndStroke();
            if (route < 0 || route >= (Current.Plan?.Routes.Count ?? 0)) return PlanIssue.Outside;
            var waves = Current.Plan.Waves.ToList();
            if (waves.Count >= RoadPlan.MaxWaves) return PlanIssue.WaveLimit;
            waves.Add(new Wave(30, Array.AsReadOnly(new[] { new SpawnGroup(route, 2, 72, 0) })));
            return ApplyWaves(waves);
        }

        public PlanIssue DeleteWave(int wave)
        {
            EndStroke();
            if (!HasWave(wave)) return PlanIssue.Outside;
            var waves = Current.Plan.Waves.ToList();
            if (waves.Count == 1) return PlanIssue.LastWave;
            waves.RemoveAt(wave);
            return ApplyWaves(waves);
        }

        public PlanIssue MoveWave(int wave, int to)
        {
            EndStroke();
            if (!HasWave(wave) || !HasWave(to)) return PlanIssue.Outside;
            if (wave == to) return PlanIssue.None;
            var waves = Current.Plan.Waves.ToList();
            waves.RemoveAt(wave);
            waves.Insert(to, Current.Plan.Waves[wave]);
            return ApplyWaves(waves);
        }

        public PlanIssue SetGroup(int wave, int group, int route, int count, int interval, int delay)
        {
            EndStroke();
            if (!HasWave(wave) || route < 0 || route >= Current.Plan.Routes.Count ||
                count < 1 || count > RoadNetwork.MaxGroupSize || interval < 1 || interval > StageDraft.MaxInterval ||
                delay < 0 || delay > RoadNetwork.MaxDelay) return PlanIssue.Outside;
            var previous = Current.Plan.Waves[wave];
            if (group < 0 || group >= previous.Groups.Count) return PlanIssue.Outside;
            var g = previous.Groups[group];
            if (g.Route == route && g.Count == count && g.Interval == interval && g.Delay == delay)
                return PlanIssue.None;
            var groups = previous.Groups.ToList();
            groups[group] = new SpawnGroup(route, count, interval, delay);
            return ChangeWave(wave, previous.Delay, groups.AsReadOnly());
        }

        public PlanIssue AddGroup(int wave, int route)
        {
            EndStroke();
            if (!HasWave(wave) || route < 0 || route >= Current.Plan.Routes.Count) return PlanIssue.Outside;
            var previous = Current.Plan.Waves[wave];
            if (previous.Groups.Count >= RoadNetwork.MaxGroups) return PlanIssue.GroupLimit;
            var groups = previous.Groups.ToList();
            groups.Add(new SpawnGroup(route, 2, 72, groups.Count * 32));
            return ChangeWave(wave, previous.Delay, groups.AsReadOnly());
        }

        public PlanIssue DeleteGroup(int wave, int group)
        {
            EndStroke();
            if (!HasWave(wave)) return PlanIssue.Outside;
            var previous = Current.Plan.Waves[wave];
            if (group < 0 || group >= previous.Groups.Count) return PlanIssue.Outside;
            if (previous.Groups.Count == 1) return PlanIssue.LastGroup;
            var groups = previous.Groups.ToList();
            groups.RemoveAt(group);
            return ChangeWave(wave, previous.Delay, groups.AsReadOnly());
        }

        public PlanIssue MoveGroup(int wave, int group, int to)
        {
            EndStroke();
            if (!HasWave(wave)) return PlanIssue.Outside;
            var previous = Current.Plan.Waves[wave];
            var groups = previous.Groups.ToList();
            if (group < 0 || group >= groups.Count || to < 0 || to >= groups.Count) return PlanIssue.Outside;
            if (group == to) return PlanIssue.None;
            groups.RemoveAt(group);
            groups.Insert(to, previous.Groups[group]);
            return ChangeWave(wave, previous.Delay, groups.AsReadOnly());
        }
    }
}
