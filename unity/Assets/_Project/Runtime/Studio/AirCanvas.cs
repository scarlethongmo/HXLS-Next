using System;
using System.Collections.Generic;
using System.Linq;
using Hxls.Content;
using UnityEngine;
using UnityEngine.UIElements;
using static Hxls.Player.StudioArt;

namespace Hxls.Player
{
    internal sealed partial class RouteCanvas
    {
        public bool TracingAir { get; private set; }
        public bool ShowAirHandles { get; set; }
        public int TraceEntry => entry;
        public AirPath FlightTrace { get; private set; }
        public Action<RoadRoute, AirPath> FlightEdited { get; set; }

        private int flightPointer = -1, handle;
        private Vector2 flightPress;
        private AirPath originalFlight, dragFlight;
        private RoadRoute redrawing, draggedRoute;

        private RoadRoute SelectedRoute =>
            ActiveRoute >= 0 && ActiveRoute < (Draft.Plan?.Routes.Count ?? 0) ? Draft.Plan.Routes[ActiveRoute] : null;

        private void ResetFlight(bool air, RoadRoute source)
        {
            EndFlightDrag(false);
            TracingAir = air;
            redrawing = source;
            FlightTrace = source?.Air;
            if (source != null) entry = source.Nodes[0];
        }

        private void SetFlightTrace(IReadOnlyList<MapPosition> controls)
        {
            FlightTrace = HasEntry ? new AirPath(PlanPoints[entry].Position, PlanPoints[PlanCore].Position, controls) : null;
            TraceChanged(true);
        }

        private void BackFlight(int index = -1)
        {
            var controls = FlightTrace?.Controls.ToList() ?? new List<MapPosition>();
            if (controls.Count == 0) entry = -1;
            else controls.RemoveAt(index < 0 ? controls.Count - 1 : index);
            SetFlightTrace(controls);
        }

        // A straight flight still has a midpoint grip. It becomes a real handle
        // only when the author moves it, so a click cannot change the path.
        private static MapPosition Grip(AirPath path, int i) =>
            path.Controls.Count == 0 ? path.PositionAt(path.Length / 2) : path.Controls[i];

        private bool FlightDown(PointerDownEvent e)
        {
            if (!TracingAir && (Tracing || !ShowAirHandles || SelectedRoute?.IsAir != true)) return false;
            if (flightPointer >= 0) return true;
            var grid = Layout;
            var path = TracingAir ? FlightTrace : SelectedRoute.Air;
            int hit = -1;
            if (path != null)
            {
                float best = Mathf.Clamp(grid.Pitch * .32f, 9, 20);
                for (int i = 0; i < Mathf.Max(1, path.Controls.Count); i++)
                {
                    float d = Vector2.Distance(e.localPosition, grid.At(Grip(path, i)));
                    if (d >= best) continue;
                    hit = i;
                    best = d;
                }
            }
            if (e.button == 1)
            {
                if (TracingAir) BackFlight(hit);
                return true;
            }
            if (hit >= 0)
            {
                flightPress = e.localPosition;
                flightPointer = e.pointerId;
                handle = hit;
                originalFlight = dragFlight = path;
                draggedRoute = TracingAir ? null : SelectedRoute;
                canvas.CapturePointer(flightPointer);
                canvas.MarkDirtyRepaint();
                return true;
            }
            if (!TracingAir) return true;

            int point = PickPoint(e.localPosition);
            if (Entries.Contains(point))
            {
                entry = point;
                SetFlightTrace(path?.Controls ?? Array.Empty<MapPosition>());
            }
            else if (!HasEntry) TraceChanged(false);
            else if (point == PlanCore) TraceChanged(true);
            else
            {
                var at = Coordinates(e.localPosition);
                if (path.Controls.Count >= AirPath.MaxControls || !editor.TryPosition(at.X, at.Y, false, out var control))
                    TraceChanged(false);
                else SetFlightTrace(path.Controls.Append(control).ToArray());
            }
            return true;
        }

        private void DragFlight(Vector2 cursor)
        {
            var delta = cursor - flightPress;
            var point = Coordinates(Layout.At(Grip(originalFlight, handle)) + delta);
            if (delta.sqrMagnitude < 4 || !editor.TryPosition(point.X, point.Y, false, out var at))
                dragFlight = originalFlight;
            else
            {
                var handles = originalFlight.Controls.ToList();
                if (handles.Count == 0) handles.Add(at);
                else handles[handle] = at;
                dragFlight = new AirPath(originalFlight.Start, originalFlight.End, handles);
            }
            canvas.MarkDirtyRepaint();
        }

        public bool EndFlightDrag(bool apply)
        {
            if (flightPointer < 0) return false;
            int id = flightPointer;
            var next = dragFlight;
            var previous = originalFlight;
            var route = draggedRoute;
            flightPointer = -1;
            originalFlight = dragFlight = null;
            draggedRoute = null;
            if (canvas.HasPointerCapture(id)) canvas.ReleasePointer(id);
            canvas.MarkDirtyRepaint();
            if (apply && previous != next)
            {
                if (TracingAir) SetFlightTrace(next.Controls);
                else if (route == SelectedRoute) FlightEdited(route, next);
            }
            return true;
        }

        private static void FlightLine(Painter2D p, Grid grid, AirPath path, bool mini, bool active)
        {
            float pitch = grid.Pitch;
            int length = path.Length;
            Vector2 At(int d) => grid.At(path.PositionAt(d));
            int n = Mathf.Clamp(length / 16, 8, 320);
            var curve = new Vector2[n + 1];
            for (int i = 0; i <= n; i++) curve[i] = At(i * length / n);
            if (mini)
            {
                Line(p, FlightBlue, 1.65f, curve);
                return;
            }
            if (active) Line(p, new Color(.21f, .73f, .98f, .15f), pitch * .38f, curve);
            var color = FlightBlue;
            if (!active) color.a = .52f;
            int dashes = Mathf.Clamp(Mathf.RoundToInt(length / 50f), 3, 112);
            float stroke = Mathf.Clamp(pitch * (active ? .08f : .042f), 1.6f, 5);
            for (int i = 0; i < dashes; i++)
            {
                int a = i * length / dashes, b = (i + 1) * length / dashes;
                Line(p, color, stroke, At(a), At(a + (b - a) / 3), At(a + (b - a) * 2 / 3));
            }
            if (length < 190) return;
            int center = length * 37 / 100;
            var at = At(center);
            var dir = (At(center + 10) - At(center - 10)).normalized;
            var wing = new Vector2(dir.y, -dir.x);
            float size = Mathf.Clamp(pitch * .32f, 7, 23);
            if (active) Dot(p, Ink, at, size * 1.14f);
            Polygon(p, color, at + dir * size, at + (wing * .73f - dir * .72f) * size,
                at - dir * size * .29f, at - (wing * .73f + dir * .72f) * size);
        }

        private static void PaintFlights(Painter2D p, Grid grid, RoadPlan plan, bool mini)
        {
            if (plan == null) return;
            foreach (var route in plan.Routes)
                if (route.IsAir) FlightLine(p, grid, route.Air, mini, false);
        }

        private AirPath VisibleFlight => dragFlight ?? (Tracing ? FlightTrace : SelectedRoute?.Air);

        private void PlanFlights(Painter2D p, Grid grid)
        {
            if (Draft.Plan != null)
                foreach (var r in Draft.Plan.Routes)
                    if (r.IsAir && r != redrawing && (Tracing || r != SelectedRoute))
                        FlightLine(p, grid, r.Air, false, false);
            var path = VisibleFlight;
            if (path == null) return;
            if (ShowAirHandles && path.Controls.Count > 0)
            {
                var guide = new Color(.54f, .76f, .91f, .42f);
                var from = grid.At(path.Start);
                foreach (var control in path.Controls)
                {
                    var to = grid.At(control);
                    Line(p, guide, 1.6f, from, to);
                    from = to;
                }
                Line(p, guide, 1.6f, from, grid.At(path.End));
            }
            FlightLine(p, grid, path, false, true);
        }

        private void PaintAirHandles(Painter2D p, Grid grid)
        {
            var path = VisibleFlight;
            if (!ShowAirHandles || path == null) return;
            for (int i = 0; i < Mathf.Max(1, path.Controls.Count); i++)
            {
                var at = grid.At(Grip(path, i));
                float size = Mathf.Clamp(grid.Pitch * .2f, 7f, 14f);
                Color color = flightPointer >= 0 && handle == i ? Mint : Gold;
                Dot(p, Ink, at, size + 3);
                Dot(p, color, at, size);
                Dot(p, Ink, at, size * .74f);
                if (path.Controls.Count != 0) Dot(p, color, at, size * .34f);
                else
                {
                    Line(p, color, 2, at - Vector2.right * size * .4f, at + Vector2.right * size * .4f);
                    Line(p, color, 2, at - Vector2.up * size * .4f, at + Vector2.up * size * .4f);
                }
            }
        }
    }
}
