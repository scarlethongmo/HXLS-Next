using System;
using System.Collections.Generic;
using System.Linq;

namespace Hxls.Content
{
    public sealed partial class DraftEditor
    {
        // Copy once per command. A point, any splits under it and an incoming link
        // either all land in the same undo item or leave the session untouched.
        private sealed class RoadEdit
        {
            internal readonly List<Waypoint> Points;
            internal readonly List<Road> Roads;
            internal readonly List<int> Entrances;
            internal int Core;

            internal List<DeploymentSite> Sites;
            // Keep path indices aligned with mutable roads until the entire edit can be validated.
            private readonly Dictionary<RoadRoute, List<int>> paths;

            internal RoadEdit(StageDraft draft)
            {
                var graph = draft.Sketch;
                if (graph?.AutomaticPlan == false)
                    paths = graph.Plan.Routes.ToDictionary(r => r, r => r.Roads.ToList());
                Points = (graph?.Points ?? draft.Network.Points).ToList();
                Roads = (graph?.Roads ?? draft.Network.Roads).ToList();
                Entrances = graph?.Entrances.ToList() ?? new List<int>();
                Core = graph?.Core ?? draft.Network.Core;
                Sites = graph?.AutomaticSites == true ? null : draft.Sites.ToList();
            }

            // Rebase every reference, even when a platform precedes a road point in the file.
            internal void RemovePoint(int point)
            {
                Points.RemoveAt(point);
                for (int i = Roads.Count - 1; i >= 0; i--)
                    if (Roads[i].From == point || Roads[i].To == point) RemoveRoad(i);
                int Shift(int i) => i > point ? i - 1 : i;
                for (int i = 0; i < Roads.Count; i++)
                {
                    var r = Roads[i];
                    Roads[i] = new Road(r.Id, Shift(r.From), Shift(r.To));
                }
                Entrances.Remove(point);
                for (int i = 0; i < Entrances.Count; i++) Entrances[i] = Shift(Entrances[i]);
                Core = Core == point ? -1 : Shift(Core);
                if (Sites == null) return;
                Sites.RemoveAll(s => s.Point == point);
                for (int i = 0; i < Sites.Count; i++)
                    if (!Sites[i].OnRoad) Sites[i] = Sites[i].At(Shift(Sites[i].Point));
            }

            internal void RemoveRoad(int road)
            {
                Roads.RemoveAt(road);
                if (paths != null)
                    foreach (var path in paths.Values)
                        for (int i = 0; i < path.Count; i++)
                            if (path[i] >= road) path[i] = path[i] == road ? -1 : path[i] - 1;
                if (Sites == null) return;
                Sites.RemoveAll(s => s.Road == road);
                for (int i = 0; i < Sites.Count; i++)
                    if (Sites[i].Road > road) Sites[i] = Sites[i].On(Sites[i].Road - 1, Sites[i].Along);
            }

            internal void Split(int road, int point)
            {
                var r = Roads[road];
                Roads[road] = new Road(r.Id, r.From, point);
                Link(point, r.To);
                if (paths != null)
                    foreach (var path in paths.Values)
                        for (int i = path.Count - 1; i >= 0; i--)
                            if (path[i] == road) path.Insert(i + 1, Roads.Count - 1);
                if (Sites == null) return;
                int left = Points[r.From].Position.Distance(Points[point].Position);
                int right = Points[point].Position.Distance(Points[r.To].Position);
                for (int i = 0; i < Sites.Count; i++)
                    Sites[i] = Sites[i].Split(road, Roads.Count - 1, point, left, right);
            }

            internal void Link(int from, int to) =>
                Roads.Add(new Road(RoadNetwork.FreshId("r", Roads.Select(r => r.Id)), from, to));

            internal RouteIssue Role(int point, PointKind kind)
            {
                if (kind == PointKind.Core && Core >= 0 && Core != point) return RouteIssue.HasCore;
                if (point == Core) Core = -1;
                Entrances.Remove(point);
                if (kind == PointKind.Core) Core = point;
                else if (kind == PointKind.Entrance) Entrances.Add(point);
                return RouteIssue.None;
            }

            internal RouteIssue Build(StageDraft d, out StageDraft next)
            {
                next = d;
                if (d.Sketch != null)
                {
                    RoadPlan plan = null;
                    if (paths != null)
                    {
                        if (Core < 0 || paths.Any(p => p.Key.IsAir
                            ? !Entrances.Any(i => Points[i].Id == p.Key.EntryId)
                            : p.Value.Contains(-1) || !Entrances.Contains(Roads[p.Value[0]].From)))
                            return RouteIssue.RoadInUse;
                        if (paths.Values.Any(p => p.Count > RoadNetwork.MaxSteps)) return RouteIssue.NoSpace;
                        plan = d.Sketch.Plan.Rebind(Points.AsReadOnly(), Roads.AsReadOnly(), Core, r => paths[r]);
                    }
                    var issue = RoadSketch.Create(Points, Roads, Entrances, Core, d.Width, d.Height, out var sketch, Sites, plan);
                    if (issue == RouteIssue.None) next = d.WithSketch(sketch, d.Title, d.TravelTicks, d.Health);
                    return issue;
                }
                var result = d.Network.WithSites(Points.AsReadOnly(), Roads.AsReadOnly(), Sites.AsReadOnly(), Core, out var network);
                if (result == RouteIssue.None) next = d.WithNetwork(network, d.Title, d.TravelTicks, d.Health);
                return result;
            }
        }

        private RoadSketch Sketch => Current.Sketch ?? throw new InvalidOperationException("Open a road sketch first");

        private RouteIssue Commit(RoadEdit edit)
        {
            var issue = edit.Build(Current, out var next);
            if (issue != RouteIssue.None) return issue;
            Record(Current);
            Current = next;
            return RouteIssue.None;
        }

        private RouteIssue MoveSketchPoint(StageDraft d, MapPosition to)
        {
            var edit = new RoadEdit(d);
            edit.Points[moving] = new Waypoint(edit.Points[moving].Id, to);
            var issue = edit.Build(d, out var next);
            Current = next;
            return issue;
        }

        public void SketchSettings(string title, int travelTicks, int health)
        {
            EndStroke();
            var d = Current;
            if (title == d.Title && travelTicks == d.TravelTicks && health == d.Health) return;
            var next = d.WithSketch(Sketch, title, travelTicks, health);
            Record(d);
            Current = next;
        }

        public RouteIssue PlacePoint(PointKind kind, int x, int y, bool snap, out int point,
            int from = -1, IReadOnlyList<int> split = null)
        {
            EndStroke();
            point = -1;
            var s = Sketch;
            if (from < -1 || from >= s.Points.Count || !TryPosition(x, y, snap, out var at)) return RouteIssue.Outside;
            var edit = new RoadEdit(Current);
            int index = edit.Points.Count;
            edit.Points.Add(new Waypoint(RoadNetwork.FreshId("p", s.Points.Select(p => p.Id)), at));
            var issue = edit.Role(index, kind);
            if (issue != RouteIssue.None) return issue;

            if (split != null)
                foreach (int i in split)
                {
                    if (i < 0 || i >= s.Roads.Count) return RouteIssue.Outside;
                    edit.Split(i, index);
                }
            if (from >= 0 && !edit.Roads.Any(r => r.From == from && r.To == index))
                edit.Link(from, index);
            issue = Commit(edit);
            if (issue == RouteIssue.None) point = index;
            return issue;
        }

        public RouteIssue SetPointKind(int point, PointKind kind)
        {
            EndStroke();
            var s = Sketch;
            if (point < 0 || point >= s.Points.Count) return RouteIssue.Outside;
            var old = s.Core == point ? PointKind.Core :
                s.Entrances.Contains(point) ? PointKind.Entrance : PointKind.Waypoint;
            if (kind == old) return RouteIssue.None;
            var edit = new RoadEdit(Current);
            var issue = edit.Role(point, kind);
            return issue == RouteIssue.None ? Commit(edit) : issue;
        }

        public RouteIssue Connect(int from, int to)
        {
            EndStroke();
            var s = Sketch;
            if (from < 0 || from >= s.Points.Count || to < 0 || to >= s.Points.Count) return RouteIssue.Outside;
            var edit = new RoadEdit(Current);
            edit.Link(from, to);
            return Commit(edit);
        }

        public RouteIssue DeleteRoad(int road)
        {
            EndStroke();
            if (road < 0 || road >= Sketch.Roads.Count) return RouteIssue.Outside;
            var edit = new RoadEdit(Current);
            edit.RemoveRoad(road);
            return Commit(edit);
        }

        public RouteIssue DeletePoint(int point)
        {
            EndStroke();
            if (point < 0 || point >= Sketch.Points.Count) return RouteIssue.Outside;
            var edit = new RoadEdit(Current);
            edit.RemovePoint(point);
            return Commit(edit);
        }
    }
}
