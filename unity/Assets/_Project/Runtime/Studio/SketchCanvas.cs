using System.Collections.Generic;
using System.Linq;
using Hxls.Content;
using UnityEngine;
using UnityEngine.UIElements;
using static Hxls.Player.StudioArt;

namespace Hxls.Player
{
    internal enum SketchTool { Entrance, Core, Link, Move, Delete }

    internal sealed partial class RouteCanvas
    {
        private int tail = -1, hoverRoad = -1;
        private readonly List<int> splits = new List<int>();
        private bool inside;
        private MapPosition previewPoint;
        public SketchTool Tool { get; private set; }
        public bool Linking => tail >= 0;

        public void Choose(SketchTool tool)
        {
            if (tool != SketchTool.Core && tool != SketchTool.Link) EndLink();
            Tool = tool;
            canvas.MarkDirtyRepaint();
        }

        public void EndLink()
        {
            tail = hover = hoverRoad = -1;
            splits.Clear();
            inside = false;
            canvas.MarkDirtyRepaint();
        }

        private void HoverSketch(Vector2 cursor)
        {
            var grid = Layout;
            var at = Coordinates(cursor);
            splits.Clear();
            hoverRoad = -1;
            inside = grid.Pick(cursor) >= 0 && editor.TryPosition(at.X, at.Y, Snap, out previewPoint);
            if (!inside) return;
            // Prefer a direct hit on an existing marker, even after switching snap on.
            if (Snap && hover < 0 && Tool != SketchTool.Delete && Tool != SketchTool.Move)
                hover = PickPoint(grid.At(previewPoint));
            if (hover >= 0) previewPoint = editor.Current.Sketch.Points[hover].Position;
            else if (Tool == SketchTool.Delete) hoverRoad = PickRoad(cursor);
            else if (Tool == SketchTool.Link)
            {
                // A clicked crossing can lie between grid centres. Pick the roads at
                // the cursor first and snap the new junction, keeping both links.
                int direct = PickRoad(cursor, splits);
                if (Snap && splits.Count < 2)
                {
                    splits.Clear();
                    if (PickRoad(grid.At(previewPoint), splits) < 0 && direct >= 0) splits.Add(direct);
                }
            }
        }

        private void SketchDown(PointerDownEvent e)
        {
            canvas.Focus();
            e.StopPropagation();
            if (e.button == 1)
            {
                EndLink();
                Sample(RouteIssue.None);
                return;
            }
            press = e.localPosition;
            hover = PickPoint(press);
            HoverSketch(press);
            if (!inside) return;
            var s = editor.Current.Sketch;
            if (Tool == SketchTool.Move)
            {
                if (hover >= 0) StartMove(e);
                return;
            }

            var at = Coordinates(press);
            RouteIssue issue = RouteIssue.None;
            if (Tool == SketchTool.Delete)
            {
                if (hover >= 0) issue = editor.DeletePoint(hover);
                else if (hoverRoad >= 0) issue = editor.DeleteRoad(hoverRoad);
                EndLink();
            }
            else if (Tool == SketchTool.Link)
            {
                if (hover >= 0)
                {
                    if (s.IsPlatform(hover)) issue = RouteIssue.PlatformLinked;
                    else if (hover == tail) EndLink();
                    else if (!Linking)
                    {
                        if (hover == s.Core) issue = RouteIssue.Direction;
                        else tail = hover;
                    }
                    else
                    {
                        issue = editor.Connect(tail, hover);
                        if (issue == RouteIssue.None)
                            tail = hover == s.Core || s.Roads.Any(r => r.From == hover) ? -1 : hover;
                    }
                }
                else
                {
                    issue = editor.PlacePoint(PointKind.Waypoint, at.X, at.Y, Snap, out int point, tail, splits);
                    if (issue == RouteIssue.None) tail = Linking && splits.Count != 0 ? -1 : point;
                }
            }
            else
            {
                bool entry = Tool == SketchTool.Entrance;
                var role = entry ? PointKind.Entrance : PointKind.Core;
                int point = hover;
                bool unmark = hover >= 0 && (entry ? s.Entrances.Contains(hover) : hover == s.Core);
                if (point < 0)
                    issue = editor.PlacePoint(role, at.X, at.Y, Snap, out point, entry ? -1 : tail);
                else if (!entry && Linking && point == s.Core)
                {
                    issue = editor.Connect(tail, point);
                    unmark = false;
                }
                else issue = editor.SetPointKind(point, unmark ? PointKind.Waypoint : role);
                if (issue == RouteIssue.None)
                {
                    tail = !unmark && entry ? point : -1;
                    if (!unmark) Tool = editor.Current.Sketch.Entrances.Count == 0 ? SketchTool.Entrance : SketchTool.Link;
                }
            }
            inside = false;
            hover = hoverRoad = -1;
            Sample(issue);
        }

        // Color by source entrance. Roads reachable from several entrances share a color.
        // A visited mask bounds traversal while a draft still contains cycles.
        private static int[] Origins(RoadSketch graph)
        {
            var masks = new int[graph.Points.Count];
            void Visit(int point, int bit)
            {
                if ((masks[point] & bit) != 0) return;
                masks[point] |= bit;
                for (int i = 0; i < graph.Roads.Count; i++)
                    if (graph.Roads[i].From == point) Visit(graph.Roads[i].To, bit);
            }
            for (int i = 0; i < graph.Entrances.Count; i++) Visit(graph.Entrances[i], 1 << i);
            return masks;
        }

        private static Color Source(int mask)
        {
            if (mask == 0) return new Color32(145, 171, 192, 255);
            if ((mask & (mask - 1)) != 0) return Mint;
            return (mask & 0x55) != 0 ? Coral : Blue;
        }

        private static void PaintSketch(Painter2D p, Grid grid, RoadSketch graph, RouteCanvas active)
        {
            bool mini = active == null;
            float size = Mathf.Min(grid.Pitch, 90);
            var suggested = active?.EditingSites == true && graph.AutomaticSites ? graph.Preview : null;
            var sites = suggested?.Sites ?? graph.Sites;
            var points = suggested?.Points ?? graph.Points;
            if (!mini)
            {
                PaintGrid(p, grid, active.Snap);
            }
            Vector2 At(int i) => grid.At(graph.Points[i].Position);
            var origins = Origins(graph);
            var degrees = new int[graph.Points.Count];
            var bed = new Color32(32, 66, 85, 255);
            bool deleting = !mini && !active.EditingSites && active.Tool == SketchTool.Delete;
            for (int i = 0; i < graph.Roads.Count; i++)
            {
                var road = graph.Roads[i];
                degrees[road.From]++;
                degrees[road.To]++;
                var a = At(road.From);
                var b = At(road.To);
                var color = Source(origins[road.From]);
                // Outline each segment separately so overpasses have visible breaks.
                if (!mini)
                {
                    bool selected = !active.EditingSites && active.inside && (deleting ? active.hoverRoad == i :
                        active.Tool == SketchTool.Link && active.splits.Contains(i));
                    Line(p, selected ? (deleting ? Warning : Mint) : bed, Mathf.Max(7, size * .32f), a, b);
                    if (selected) color = Ink;
                }
                Line(p, color, mini ? 2 : Mathf.Max(2.2f, size * .07f), a, b);
                if (mini || (b - a).magnitude < size * .88f) continue;
                var mid = Vector2.Lerp(a, b, (b - a).magnitude > size * 2 ? .67f : .5f);
                if ((active.EditingSites || active.preview) &&
                    !FitRoadArrow(grid, a, b, size, points, graph.Roads, sites, ref mid)) continue;
                var dir = (b - a).normalized * (size * .115f);
                var side = new Vector2(dir.y, -dir.x);
                Line(p, color, Mathf.Max(2, size * .05f), mid-dir+side, mid+dir*.3f, mid-dir-side);
            }
            PaintFlights(p, grid, graph.Plan, mini);
            if (!mini && !active.EditingSites && active.inside && (active.Tool == SketchTool.Link || active.Tool == SketchTool.Entrance ||
                active.Tool == SketchTool.Core))
            {
                var cursor = grid.At(active.previewPoint);
                if (active.Linking && (At(active.tail) - cursor).sqrMagnitude > 1)
                    Line(p, new Color(.5f,1f,.89f,.6f), 2, At(active.tail), cursor);
                if (active.hover < 0)
                {
                    Dot(p, new Color(.5f,1f,.89f,.25f), cursor, size * .24f);
                    if (active.Tool == SketchTool.Link) Dot(p, Mint, cursor, size * .08f);
                    else Marker(p, cursor, size * .25f, active.Tool == SketchTool.Entrance);
                }
            }
            for (int i = 0; i < graph.Points.Count; i++)
            {
                var at = At(i);
                bool entry = graph.Entrances.Contains(i);
                if (!mini)
                {
                    if (active.hover == i || active.tail == i)
                        Dot(p, deleting ? new Color(1,.35f,.3f,.4f) : new Color(.43f,1,.83f,.24f), at, size * .43f);
                    bool problem = active.LocatedPoint == null ? graph.ProblemPoint == i : active.LocatedPoint == points[i].Id;
                    if (active.tail == i || problem)
                    {
                        p.BeginPath();
                        p.Arc(at, size * .38f, Angle.Degrees(0), Angle.Degrees(360));
                        p.strokeColor = problem ? Warning : Mint;
                        p.lineWidth = 2;
                        p.Stroke();
                    }
                }
                if (graph.IsPlatform(i)) continue;
                if (entry) Dot(p, Source(origins[i]), at, mini ? 3 : size * .29f);
                else if (i == graph.Core) Marker(p, at, mini ? 4 : size * .35f, false);
                else if (!mini && degrees[i] > 2) Junction(p, at, size * .22f);
                else if (!mini)
                {
                    Dot(p, Ink, at, size * .17f);
                    Dot(p, new Color32(202, 237, 245, 255), at, size * .095f);
                }
                else Dot(p, Color.white, at, 1.5f);
            }
            foreach (var site in sites)
            {
                if (site.Kind == SiteKind.Ground && !mini && !active.preview && !active.EditingSites) continue;
                PaintPost(p, grid.At(site.Position(points, graph.Roads)), size, site.Kind, mini);
            }
        }
    }
}
