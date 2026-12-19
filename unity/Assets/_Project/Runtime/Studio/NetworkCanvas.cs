using System.Collections.Generic;
using Hxls.Content;
using UnityEngine;
using UnityEngine.UIElements;
using static Hxls.Player.StudioArt;

namespace Hxls.Player
{
    internal sealed partial class RouteCanvas
    {
        private Vector2 press;
        private bool dragged;
        public bool Snap { get; set; }
        public bool Ranges { get; set; }
        internal Vector2 PanelPoint(MapPosition at) => canvas.LocalToWorld(Layout.At(at));

        private int PickPoint(Vector2 cursor)
        {
            var grid = Layout;
            var points = editor.Current.Network?.Points ?? editor.Current.Sketch.Points;
            int best = -1;
            float distance = editor.Current.Sketch != null ? Mathf.Max(5, grid.Pitch * .35f) : Mathf.Max(10, grid.Pitch * .43f);
            for (int i = 0; i < points.Count; i++)
            {
                float d = Vector2.Distance(cursor, grid.At(points[i].Position));
                if (d >= distance) continue;
                distance = d;
                best = i;
            }
            return best;
        }

        private void PointDown(PointerDownEvent e)
        {
            press = e.localPosition;
            hover = PickPoint(press);
            if (e.button == 1)
            {
                if (hover >= 0)
                {
                    int index = hover;
                    hover = -1;
                    canvas.Focus();
                    Sample(editor.RemoveBend(index));
                    e.StopPropagation();
                }
                return;
            }
            if (e.clickCount == 2 && hover < 0)
            {
                int road = PickRoad(press);
                if (road >= 0)
                {
                    canvas.Focus();
                    var at = Coordinates(press);
                    Sample(editor.InsertBend(road, at.X, at.Y, Snap));
                    e.StopPropagation();
                }
                return;
            }
            if (hover < 0) return;
            StartMove(e);
        }

        private void StartMove(PointerDownEvent e)
        {
            canvas.Focus();
            pointer = e.pointerId;
            dragged = false;
            lastIssue = RouteIssue.None;
            editor.BeginMove(hover);
            canvas.CapturePointer(pointer);
            canvas.MarkDirtyRepaint();
            e.StopPropagation();
        }

        private int PickRoad(Vector2 cursor, List<int> junction = null)
        {
            var grid = Layout;
            var graph = editor.Current.Sketch;
            var roads = graph?.Roads ?? editor.Current.Network.Roads;
            var points = graph?.Points ?? editor.Current.Network.Points;
            float best = graph == null ? Mathf.Max(6, grid.Pitch * .25f) : Mathf.Max(4, grid.Pitch * .16f);
            int picked = -1;
            for (int i = 0; i < roads.Count; i++)
            {
                var road = roads[i];
                var start = grid.At(points[road.From].Position);
                var delta = grid.At(points[road.To].Position) - start;
                float t = Mathf.Clamp01(Vector2.Dot(cursor - start, delta) / delta.sqrMagnitude);
                float d = Vector2.Distance(cursor, start + delta * t);
                if (d >= best) continue;
                best = d;
                picked = i;
            }
            if (picked >= 0 && junction != null)
            {
                junction.Add(picked);
                var first = roads[picked];
                for (int i = 0; i < roads.Count; i++)
                {
                    if (!RoadGeometry.Crossing(points, first, roads[i], out float t)) continue;
                    var crossing = Vector2.Lerp(grid.At(points[first.From].Position), grid.At(points[first.To].Position), t);
                    if (Vector2.Distance(cursor, crossing) < Mathf.Max(4, grid.Pitch * .16f)) junction.Add(i);
                }
            }
            return picked;
        }

        private MapPosition Coordinates(Vector2 cursor)
        {
            var grid = Layout;
            var point = (cursor - grid.Origin) * (MapPosition.Scale / grid.Pitch);
            return new MapPosition(Mathf.RoundToInt(point.x), Mathf.RoundToInt(point.y));
        }

        private void DragPoint(Vector2 cursor)
        {
            if (!dragged && (cursor - press).sqrMagnitude < 9) return;
            dragged = true;
            var point = Coordinates(cursor);
            Sample(editor.MoveTo(point.X, point.Y, Snap));
        }

        private static void PaintGrid(Painter2D p, Grid grid, bool snap)
        {
            float size = grid.Pitch;
            var axis = new Color32(46, 76, 96, 255);
            var dot = new Color32(69, 103, 129, 255);
            for (int i = 0; i < grid.Width * grid.Height; i++)
                Dot(p, dot, grid.Center(i), snap ? 2.4f : 1.5f);
            if (!snap) return;
            for (int x = 0; x <= grid.Width; x++)
            {
                var pos = grid.Origin + Vector2.right * (size * x);
                Line(p, axis, 1, pos, pos + Vector2.up * (size * grid.Height));
            }
            for (int y = 0; y <= grid.Height; y++)
            {
                var pos = grid.Origin + Vector2.up * (size * y);
                Line(p, axis, 1, pos, pos + Vector2.right * (size * grid.Width));
            }
        }

        private static void PaintNetwork(Painter2D p, Grid grid, RoadNetwork net, bool snap, bool ranges,
            int highlight, bool mini)
        {
            float size = grid.Pitch;
            Vector2 At(int point) => grid.At(net.Points[point].Position);
            if (!mini)
            {
                PaintGrid(p, grid, snap);
                foreach (var site in net.Sites)
                {
                    if (site.Kind != SiteKind.Platform || (!ranges && highlight != site.Point)) continue;
                    float radius = site.Range * size / MapPosition.Scale;
                    var center = At(site.Point);
                    bool selected = highlight == site.Point;
                    Dot(p, new Color(1f, .78f, .43f, selected ? .14f : .055f), center, radius);
                    p.BeginPath();
                    p.Arc(center, radius, Angle.Degrees(0), Angle.Degrees(360));
                    p.lineWidth = selected ? 2 : 1.4f;
                    p.strokeColor = selected ? Gold : new Color(1, .81f, .49f, .48f);
                    p.Stroke();
                }
            }

            // Each physical road is drawn once even when several routes use it.
            var owners = new Dictionary<int, int>();
            for (int i = 0; i < net.Routes.Count; i++)
                foreach (int road in net.Routes[i].Roads)
                    owners[road] = owners.TryGetValue(road, out int first) && first != i ? -1 : i;
            for (int pass = mini ? 1 : 0; pass < 2; pass++)
            {
                for (int i = 0; i < net.Roads.Count; i++)
                {
                    var road = net.Roads[i];
                    var a = At(road.From);
                    var b = At(road.To);
                    if (pass == 0)
                    {
                        Line(p, new Color32(32, 66, 85, 255), size * .51f, a, b);
                        continue;
                    }
                    Color color = owners[i] < 0 ? Mint : Branch(owners[i]);
                    Line(p, color, mini ? 2 : Mathf.Max(2, size * .075f), a, b);
                    if (mini || (b - a).magnitude < size * 1.2f) continue;
                    var mid = (a + b) * .5f;
                    var dir = (b - a).normalized * (size * .13f);
                    var side = new Vector2(dir.y, -dir.x);
                    Line(p, color, Mathf.Max(2, size * .056f), mid-dir+side, mid+dir*.3f, mid-dir-side);
                }
            }

            for (int i = 0; i < net.Points.Count; i++)
            {
                Vector2 at = At(i);
                if (highlight == i) Dot(p, new Color(.87f,1f,1f,.24f), at, size * .44f);
                int slot = net.SiteAt(i);
                if (slot >= 0)
                {
                    if (!mini)
                    {
                        Dot(p, Ink, at, size * .34f);
                        Post(p, at, size * .25f, net.Sites[slot].Kind == SiteKind.Block);
                    }
                }
                else if (i == net.Core) Marker(p, at, mini ? 4 : size * .36f, false);
                else if (net.IsEntrance(i))
                {
                    int route = 0;
                    while (net.Routes[route].Nodes[0] != i) route++;
                    Dot(p, Branch(route), at, mini ? 3 : size * .32f);
                }
                else if (!mini)
                {
                    Dot(p, Ink, at, size * .17f);
                    Dot(p, new Color32(197, 233, 243, 255), at, size * .103f);
                }
            }
        }
    }
}
