using System;
using System.Collections.Generic;
using System.Linq;

namespace Hxls.Content
{
    public sealed partial class DraftEditor
    {
        // Copy once per command. A point, any splits under it and an incoming link
        // either all land in the same undo item or leave the session untouched.
        private sealed class SketchEdit
        {
            internal readonly List<Waypoint> Points;
            internal readonly List<Road> Roads;
            internal readonly List<int> Entrances;
            internal int Core;

            internal SketchEdit(RoadSketch sketch)
            {
                Points = sketch.Points.ToList();
                Roads = sketch.Roads.ToList();
                Entrances = sketch.Entrances.ToList();
                Core = sketch.Core;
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

            internal RouteIssue Build(StageDraft d, out RoadSketch next) =>
                RoadSketch.Create(Points, Roads, Entrances, Core, d.Width, d.Height, out next);
        }

        private RoadSketch Sketch => Current.Sketch ?? throw new InvalidOperationException("Open a road sketch first");

        private RouteIssue Commit(SketchEdit edit)
        {
            var issue = edit.Build(Current, out var next);
            if (issue != RouteIssue.None) return issue;
            Record(Current);
            Current = Current.WithSketch(next, Current.Title, Current.TravelTicks, Current.Health);
            return RouteIssue.None;
        }

        private RouteIssue MoveSketchPoint(StageDraft d, MapPosition to)
        {
            var edit = new SketchEdit(d.Sketch);
            edit.Points[moving] = new Waypoint(edit.Points[moving].Id, to);
            var issue = edit.Build(d, out var next);
            Current = issue == RouteIssue.None ? d.WithSketch(next, d.Title, d.TravelTicks, d.Health) : d;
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
            var edit = new SketchEdit(s);
            int index = edit.Points.Count;
            edit.Points.Add(new Waypoint(RoadNetwork.FreshId("p", s.Points.Select(p => p.Id)), at));
            var issue = edit.Role(index, kind);
            if (issue != RouteIssue.None) return issue;

            if (split != null)
                foreach (int i in split)
                {
                    if (i < 0 || i >= s.Roads.Count) return RouteIssue.Outside;
                    var r = s.Roads[i];
                    edit.Roads[i] = new Road(r.Id, r.From, index);
                    edit.Link(index, r.To);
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
            var edit = new SketchEdit(s);
            var issue = edit.Role(point, kind);
            return issue == RouteIssue.None ? Commit(edit) : issue;
        }

        public RouteIssue Connect(int from, int to)
        {
            EndStroke();
            var s = Sketch;
            if (from < 0 || from >= s.Points.Count || to < 0 || to >= s.Points.Count) return RouteIssue.Outside;
            var edit = new SketchEdit(s);
            edit.Link(from, to);
            return Commit(edit);
        }

        public RouteIssue DeleteRoad(int road)
        {
            EndStroke();
            if (road < 0 || road >= Sketch.Roads.Count) return RouteIssue.Outside;
            var edit = new SketchEdit(Sketch);
            edit.Roads.RemoveAt(road);
            return Commit(edit);
        }

        public RouteIssue DeletePoint(int point)
        {
            EndStroke();
            if (point < 0 || point >= Sketch.Points.Count) return RouteIssue.Outside;
            var edit = new SketchEdit(Sketch);
            edit.Points.RemoveAt(point);
            edit.Roads.RemoveAll(r => r.From == point || r.To == point);
            int Shift(int i) => i > point ? i - 1 : i;
            for (int i = 0; i < edit.Roads.Count; i++)
            {
                var r = edit.Roads[i];
                edit.Roads[i] = new Road(r.Id, Shift(r.From), Shift(r.To));
            }
            edit.Entrances.Remove(point);
            for (int i = 0; i < edit.Entrances.Count; i++) edit.Entrances[i] = Shift(edit.Entrances[i]);
            edit.Core = edit.Core == point ? -1 : Shift(edit.Core);
            return Commit(edit);
        }
    }
}
