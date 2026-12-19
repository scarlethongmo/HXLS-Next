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

        private void StartMove(PointerDownEvent e, int site = -1)
        {
            canvas.Focus();
            pointer = e.pointerId;
            dragged = false;
            lastIssue = RouteIssue.None;
            if (site >= 0) editor.BeginSiteMove(site);
            else editor.BeginMove(hover);
            canvas.CapturePointer(pointer);
            canvas.MarkDirtyRepaint();
            e.StopPropagation();
        }

        private static Vector2 Project(Vector2 cursor, Vector2 start, Vector2 end)
        {
            var delta = end - start;
            return start + delta * Mathf.Clamp01(Vector2.Dot(cursor - start, delta) / delta.sqrMagnitude);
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
                var end = grid.At(points[road.To].Position);
                float d = Vector2.Distance(cursor, Project(cursor, start, end));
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

        private static void PaintNetwork(Painter2D p, Grid grid, RoadNetwork net, bool snap,
            int highlight, bool mini, bool showGroundSites = true)
        {
            float size = grid.Pitch;
            Vector2 At(int point) => grid.At(net.Points[point].Position);
            if (!mini)
            {
                PaintGrid(p, grid, snap);
            }

            // Each physical road is drawn once even when several routes use it.
            var owners = new Dictionary<int, int>();
            foreach (var route in net.Routes)
            {
                int entry = net.EntranceIndex(route.Nodes[0]);
                foreach (int road in route.Roads)
                    owners[road] = owners.TryGetValue(road, out int first) && first != entry ? -1 : entry;
            }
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
                    Color color = owners.TryGetValue(i, out int owner)
                        ? (owner < 0 ? Mint : Branch(owner)) : new Color32(92, 123, 142, 255);
                    Line(p, color, mini ? 2 : Mathf.Max(2, size * .075f), a, b);
                    if (mini || (b - a).magnitude < size * 1.2f) continue;
                    var mid = (a + b) * .5f;
                    if (showGroundSites && !FitRoadArrow(grid, a, b, size, net.Points, net.Roads, net.Sites, ref mid)) continue;
                    var dir = (b - a).normalized * (size * .13f);
                    var side = new Vector2(dir.y, -dir.x);
                    Line(p, color, Mathf.Max(2, size * .056f), mid-dir+side, mid+dir*.3f, mid-dir-side);
                }
            }

            PaintFlights(p, grid, net.Plan, mini);
            for (int i = 0; i < net.Points.Count; i++)
            {
                Vector2 at = At(i);
                if (highlight == i) Dot(p, new Color(.87f,1f,1f,.24f), at, size * .44f);
                int slot = net.SiteAt(i);
                if (slot >= 0 && net.Sites[slot].Kind == SiteKind.Platform)
                {
                    PaintPost(p, at, size, net.Sites[slot].Kind, mini);
                }
                else if (i == net.Core) Marker(p, at, mini ? 4 : size * .36f, false);
                else if (net.IsEntrance(i))
                {
                    Dot(p, Branch(net.EntranceIndex(i)), at, mini ? 3 : size * .32f);
                }
                else if (!mini)
                {
                    Dot(p, Ink, at, size * .17f);
                    Dot(p, new Color32(197, 233, 243, 255), at, size * .103f);
                }
            }
            if (!showGroundSites) return;
            foreach (var site in net.Sites)
                if (site.Kind == SiteKind.Ground)
                    PaintPost(p, grid.At(site.Position(net.Points, net.Roads)), size, site.Kind, mini);
        }
    }
}
