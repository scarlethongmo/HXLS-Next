using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using Hxls.Content;
using static Hxls.Player.StudioArt;

namespace Hxls.Player
{
    internal sealed partial class RouteCanvas
    {
        private readonly VisualElement canvas;
        private readonly bool preview;
        private readonly Action<RouteIssue> changed;
        private DraftEditor editor;
        private StageDraft drawn;
        private int hover = -1, rejected = -1, pointer = -1;
        private int lastSample = -1;
        public bool Erasing { get; private set; }

        private readonly struct Grid
        {
            public readonly int Width, Height;
            public readonly Vector2 Origin;
            public readonly float Pitch;

            public Grid(Rect bounds, StageDraft map, float padding)
            {
                Width = map.Width;
                Height = map.Height;
                Pitch = Mathf.Max(1, Mathf.Min((bounds.width - padding) / Width, (bounds.height - padding) / Height));
                Origin = bounds.center + Vector2.one * (padding * .1f) - new Vector2(Width, Height) * (Pitch / 2);
            }

            public Vector2 Center(int cell) =>
                Origin + new Vector2(cell % Width + .5f, cell / Width + .5f) * Pitch;

            public Vector2 At(MapPosition point) =>
                Origin + new Vector2(point.X, point.Y) * (Pitch / MapPosition.Scale);

            public int Pick(Vector2 point)
            {
                var offset = (point - Origin) / Pitch;
                return offset.x < 0 || offset.x >= Width || offset.y < 0 || offset.y >= Height
                    ? -1 : (int)offset.y * Width + (int)offset.x;
            }
        }

        private Grid Layout => new Grid(canvas.contentRect, editor.Current, 76);
        internal Vector2 PanelPoint(int cell) => canvas.LocalToWorld(Layout.Center(cell));

        public RouteCanvas(VisualElement canvas, Action<RouteIssue> changed, bool preview = false)
        {
            this.canvas = canvas;
            this.preview = preview;
            this.changed = changed;
            canvas.focusable = !preview;
            canvas.generateVisualContent += context =>
            {
                if (editor == null) return;
                if (EditingPlan) PaintPlan(context.painter2D, Layout);
                else if (editor.Current.Sketch != null)
                    PaintSketch(context.painter2D, Layout, editor.Current.Sketch, this);
                else if (editor.Current.Network != null)
                    PaintNetwork(context.painter2D, Layout, editor.Current.Network, Snap, Highlight, false, EditingSites || preview);
                else Paint(context.painter2D, Layout, editor.Current, hover, rejected, Erasing);
                if (EditingSites) PaintSiteOverlay(context.painter2D, Layout);
            };
            canvas.RegisterCallback<GeometryChangedEvent>(_ => Axes());
            if (preview) return;
            canvas.RegisterCallback<PointerDownEvent>(Down);
            canvas.RegisterCallback<PointerMoveEvent>(Move);
            canvas.RegisterCallback<PointerUpEvent>(e =>
            {
                if (flightPointer == e.pointerId)
                {
                    DragFlight(e.localPosition);
                    EndFlightDrag(true);
                    e.StopPropagation();
                    return;
                }
                if (pointer != e.pointerId) return;
                if (!editor.Current.IsGrid)
                {
                    DragPoint(e.localPosition);
                    Finish();
                    return;
                }
                int cell = Layout.Pick(e.localPosition);
                if (cell >= 0 && cell != lastSample) Sample(editor.DragTo(cell));
                Finish();
            });
            canvas.RegisterCallback<PointerCancelEvent>(e =>
            {
                if (flightPointer == e.pointerId) EndFlightDrag(false);
                if (pointer != e.pointerId) return;
                editor.CancelStroke();
                rejected = -1;
                lastIssue = RouteIssue.None;
                Finish();
            });
            canvas.RegisterCallback<PointerCaptureOutEvent>(e =>
            {
                if (flightPointer == e.pointerId && !canvas.HasPointerCapture(flightPointer)) EndFlightDrag(false);
                if (pointer == e.pointerId) Finish();
            });
            canvas.RegisterCallback<PointerLeaveEvent>(_ => { hover = -1; inside = false; canvas.MarkDirtyRepaint(); });
        }

        public void Bind(DraftEditor next)
        {
            Finish();
            editor = next;
            Snap = false;
            hover = rejected = -1;
            SetSiteMode(false);
            SetPlanMode(false);
            Tool = next.Current.Sketch?.Entrances.Count == 0 ? SketchTool.Entrance : SketchTool.Link;
            Refresh();
        }

        public void Refresh()
        {
            if (LabelsChanged(editor.Current)) Axes();
            drawn = editor.Current;
            canvas.MarkDirtyRepaint();
        }

        // Keep the axis labels alive through drags. Only the entrance badges can
        // move while editing a sketch at a fixed size.
        private bool LabelsChanged(StageDraft next)
        {
            if (drawn == next) return false;
            if (drawn == null || drawn.Width != next.Width || drawn.Height != next.Height) return true;
            var a = drawn.Sketch;
            var b = next.Sketch;
            if (a == null || b == null) return !drawn.IsGrid || !next.IsGrid;
            if (a.Entrances.Count != b.Entrances.Count) return true;
            for (int i = 0; i < a.Entrances.Count; i++)
            {
                var before = a.Points[a.Entrances[i]].Position;
                var after = b.Points[b.Entrances[i]].Position;
                if (before.X != after.X || before.Y != after.Y) return true;
            }
            return false;
        }

        public void SetEraser(bool enabled)
        {
            Finish();
            Erasing = enabled;
            rejected = -1;
            canvas.MarkDirtyRepaint();
        }

        public void Finish()
        {
            EndFlightDrag(false);
            if (pointer < 0) return;
            int id = pointer;
            pointer = -1;
            editor.EndStroke();
            if (canvas.HasPointerCapture(id)) canvas.ReleasePointer(id);
            changed(lastIssue);
        }

        private RouteIssue lastIssue;

        private void Down(PointerDownEvent e)
        {
            if (pointer >= 0 || e.button > 1 || editor == null) return;
            if (EditingPlan)
            {
                PlanDown(e);
                return;
            }
            if (EditingSites)
            {
                SiteDown(e);
                return;
            }
            if (editor.Current.Sketch != null)
            {
                SketchDown(e);
                return;
            }
            if (editor.Current.Network != null)
            {
                PointDown(e);
                return;
            }
            int cell = Layout.Pick(e.localPosition);
            if (cell < 0) return;
            canvas.Focus();
            pointer = e.pointerId;
            canvas.CapturePointer(pointer);
            hover = lastSample = cell;
            Sample(editor.BeginStroke(cell, Erasing || e.button == 1));
            e.StopPropagation();
        }

        private void Move(PointerMoveEvent e)
        {
            if (editor == null) return;
            if (!editor.Current.IsGrid)
            {
                if (flightPointer == e.pointerId) { DragFlight(e.localPosition); e.StopPropagation(); }
                else if (pointer == e.pointerId) DragPoint(e.localPosition);
                else
                {
                    hover = PickPoint(e.localPosition);
                    if (EditingPlan) { canvas.MarkDirtyRepaint(); return; }
                    if (EditingSites) HoverSite(e.localPosition);
                    else if (editor.Current.Sketch != null) HoverSketch(e.localPosition);
                    canvas.MarkDirtyRepaint();
                }
                return;
            }
            int cell = Layout.Pick(e.localPosition);
            if (hover != cell)
            {
                hover = cell;
                canvas.MarkDirtyRepaint();
            }
            if (pointer != e.pointerId || cell < 0 || cell == lastSample) return;
            lastSample = cell;
            Sample(editor.DragTo(cell));
        }

        private void Sample(RouteIssue issue)
        {
            lastIssue = issue;
            rejected = editor.RejectedCell;
            changed(issue);
        }

        private void Axes()
        {
            if (editor == null || !float.IsFinite(canvas.contentRect.width) || canvas.contentRect.height <= 0) return;
            var grid = Layout;
            canvas.Clear();
            void Caption(string text, Vector2 point, bool badge = false)
            {
                var label = new Label(text) { pickingMode = PickingMode.Ignore };
                label.AddToClassList("coord");
                if (badge) label.AddToClassList("route-badge");
                label.style.left = point.x - 16;
                label.style.top = point.y - 11;
                label.style.width = 32;
                label.style.height = 22;
                canvas.Add(label);
            }
            for (int x = 0; x < grid.Width; x++)
            {
                if (grid.Pitch < 23 && x % 2 != 0) continue;
                string name = (x >= 26 ? "A" : "") + (char)('A' + x % 26);
                Caption(name, new Vector2(grid.Center(x).x, grid.Origin.y - 17));
            }
            for (int y = 0; y < grid.Height; y++)
            {
                if (grid.Pitch < 19 && y % 2 != 0) continue;
                Caption((y + 1).ToString(), new Vector2(grid.Origin.x - 20, grid.Center(y * grid.Width).y));
            }
            var network = editor.Current.Network;
            var sketch = editor.Current.Sketch;
            if (sketch != null && grid.Pitch >= 26)
                for (int i = 0; i < sketch.Entrances.Count; i++)
                    Caption(((char)('A' + i)).ToString(), grid.At(sketch.Points[sketch.Entrances[i]].Position), true);
            if (network == null || grid.Pitch < 26) return;
            for (int i = 0; i < network.Entrances.Count; i++)
                Caption(((char)('A' + i)).ToString(), grid.At(network.Points[network.Entrances[i]].Position), true);
        }

        public static void Thumbnail(VisualElement target, StageDraft draft, Func<MapPosition?> focus = null)
        {
            target.generateVisualContent += c =>
            {
                var grid = new Grid(target.contentRect, draft, focus == null ? 4 : 30);
                void Mark(Painter2D pen)
                {
                    if (!(focus?.Invoke() is MapPosition position)) return;
                    var at = grid.At(position);
                    pen.BeginPath();
                    pen.Arc(at, 8, Angle.Degrees(0), Angle.Degrees(360));
                    pen.strokeColor = Gold;
                    pen.lineWidth = 3;
                    pen.Stroke();
                }
                var p = c.painter2D;
                if (draft.Sketch != null)
                {
                    PaintSketch(p, grid, draft.Sketch, null);
                    Mark(p);
                    return;
                }
                if (draft.Network != null)
                {
                    PaintNetwork(p, grid, draft.Network, false, -1, true);
                    Mark(p);
                    return;
                }
                for (int i = 0; i < draft.Width * draft.Height; i++)
                    Dot(p, new Color32(73, 102, 122, 255), grid.Center(i), Mathf.Min(1.5f, grid.Pitch * .22f));
                for (int i = 1; i < draft.Route.Count; i++)
                    Line(p, Mint, 2, grid.Center(draft.Route[i-1]), grid.Center(draft.Route[i]));
                if (draft.Route.Count > 0) Dot(p, Coral, grid.Center(draft.Route[0]), 3.5f);
                if (draft.IsPlayable) Dot(p, Mint, grid.Center(draft.Route[draft.Route.Count - 1]), 3.5f);
            };
        }

        private static void Tile(Painter2D p, Color color, Vector2 center, float radius, float round)
        {
            float x = center.x, y = center.y, r = radius;
            p.fillColor = color;
            p.BeginPath();
            p.MoveTo(new Vector2(x, y-r));
            p.ArcTo(new Vector2(x+r,y-r), new Vector2(x+r,y), round);
            p.ArcTo(new Vector2(x+r,y+r), new Vector2(x,y+r), round);
            p.ArcTo(new Vector2(x-r,y+r), new Vector2(x-r,y), round);
            p.ArcTo(new Vector2(x-r,y-r), new Vector2(x,y-r), round);
            p.ClosePath();
            p.Fill();
        }

        private static void Paint(Painter2D p, Grid g, StageDraft map, int hover, int rejected, bool erase)
        {
            var route = map.Route;
            var used = new HashSet<int>(route);
            int tail = route.Count == 0 ? -1 : route[route.Count - 1];
            float size = g.Pitch;
            var empty = new Color32(32, 56, 76, 255);
            var anchor = new Color32(85, 117, 140, 255);
            var channel = new Color32(26, 82, 90, 255);
            var entry = new Color32(103, 63, 56, 255);
            for (int i = 0; i < g.Width * g.Height; i++)
            {
                var at = g.Center(i);
                bool path = used.Contains(i);
                bool neighbour = tail >= 0 && !erase && !path && route.Count < g.Width * g.Height - 2 &&
                    Math.Abs(i % g.Width - tail % g.Width) + Math.Abs(i / g.Width - tail / g.Width) == 1;
                Color fill = path ? (i == route[0] ? entry : channel) : empty;
                if (neighbour) fill = new Color32(32, 73, 85, 255);
                if (i == hover) fill = erase && path ? new Color32(131, 70, 71, 255) : new Color32(48, 102, 115, 255);
                if (i == rejected) fill = new Color32(130, 56, 61, 255);
                Tile(p, fill, at, size * .468f, size * .09f);
                if (!path)
                {
                    if (neighbour)
                    {
                        var x = Vector2.right * (size * .078f);
                        var y = Vector2.up * (size * .078f);
                        Line(p, Mint, Mathf.Max(1, size * .028f), at-x, at+x);
                        Line(p, Mint, Mathf.Max(1, size * .028f), at-y, at+y);
                    }
                    else Dot(p, anchor, at, Mathf.Max(1, size * .029f));
                }
            }
            for (int n = 1; n < route.Count; n++)
            {
                Vector2 a = g.Center(route[n-1]), b = g.Center(route[n]);
                Line(p, Mint, size * .079f, a, b);
                if (size < 27) continue;
                var axis = b - a;
                var offset = new Vector2(axis.y, -axis.x) * .073f;
                var tip = (a + b) * .5f + axis * .05f;
                Line(p, Mint, size * .048f, tip - axis * .09f + offset, tip, tip - axis * .09f - offset);
            }
            if (route.Count > 0) Marker(p, g.Center(route[0]), size * .245f, true);
            if (map.IsPlayable) Marker(p, g.Center(tail), size * .29f, false);
            if (rejected >= 0)
            {
                var at = g.Center(rejected);
                var d = Vector2.one * (size * .18f);
                Dot(p, Ink, at, size * .32f);
                Line(p, Warning, size * .062f, at-d, at+d);
                d.x = -d.x;
                Line(p, Warning, size * .062f, at-d, at+d);
            }
        }
    }
}
