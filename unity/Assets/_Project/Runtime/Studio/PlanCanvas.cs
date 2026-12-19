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
        private readonly List<int> traced = new List<int>();
        private int entry = -1;
        public bool EditingPlan { get; private set; }
        public bool Tracing { get; private set; }
        public bool HasEntry => entry >= 0;
        public bool ReachedCore => HasEntry && (TracingAir || Head == PlanCore);
        public int ActiveRoute { get; set; }
        public IReadOnlyList<int> Trace => traced;
        public Action<bool> TraceChanged { get; set; }

        private StageDraft Draft => editor.Current;
        private IReadOnlyList<Waypoint> PlanPoints => Draft.Sketch?.Points ?? Draft.Network.Points;
        private IReadOnlyList<Road> PlanRoads => Draft.Sketch?.Roads ?? Draft.Network.Roads;
        private IReadOnlyList<int> Entries => Draft.Sketch?.Entrances ?? Draft.Network.Entrances;
        private int PlanCore => Draft.Sketch?.Core ?? Draft.Network.Core;
        private int Head => traced.Count == 0 ? entry : PlanRoads[traced[traced.Count - 1]].To;

        public void SetPlanMode(bool enabled)
        {
            Finish();
            EndLink();
            EditingPlan = enabled;
            SetTracing(false);
        }

        // The in-progress walk is an overlay. Only Finish in the inspector changes the draft.
        public void SetTracing(bool enabled, bool air = false, RoadRoute source = null)
        {
            Tracing = enabled;
            traced.Clear();
            entry = hover = -1;
            ResetFlight(air, source);
            canvas.MarkDirtyRepaint();
        }

        public void StepBack()
        {
            if (EndFlightDrag(false)) return;
            if (TracingAir) { BackFlight(); return; }
            if (traced.Count == 0) entry = -1;
            else traced.RemoveAt(traced.Count - 1);
            TraceChanged(true);
        }

        private void PlanDown(PointerDownEvent e)
        {
            canvas.Focus();
            e.StopPropagation();
            if (FlightDown(e) || !Tracing) return;
            if (e.button == 1) { StepBack(); return; }
            int target = PickPoint(e.localPosition);
            if (!HasEntry)
            {
                bool valid = Entries.Contains(target);
                if (valid) entry = target;
                TraceChanged(valid);
                return;
            }
            if (!ReachedCore && traced.Count < RoadNetwork.MaxSteps)
            {
                int edge = target == -1 ? PickRoad(e.localPosition) : -1;
                for (int i = 0; i < PlanRoads.Count; i++)
                {
                    var r = PlanRoads[i];
                    if (r.From != Head || (r.To != target && i != edge)) continue;
                    traced.Add(i);
                    TraceChanged(true);
                    return;
                }
            }
            TraceChanged(false);
        }

        private void PaintPlan(Painter2D p, Grid grid)
        {
            PaintGrid(p, grid, false);
            var points = PlanPoints;
            var roads = PlanRoads;
            IReadOnlyList<int> path = Tracing ? traced : SelectedRoute?.Roads ?? Array.Empty<int>();
            var pathColor = VisibleFlight != null ? FlightBlue : Tracing ? Mint : PathColor(ActiveRoute);
            Vector2 At(int i) => grid.At(points[i].Position);
            bool Option(Road road) => Tracing && HasEntry && !ReachedCore && road.From == Head;
            float size = grid.Pitch;
            var muted = new Color32(86, 118, 138, 255);
            // Draw the chosen itinerary last so it stays legible at independent crossings.
            for (int pass = 0; pass <= 2; pass++)
            {
                for (int i = 0; i < roads.Count; i++)
                {
                    var r = roads[i];
                    bool used = path.Contains(i), option = Option(r);
                    if (pass != (used ? 2 : option ? 1 : 0)) continue;
                    var a = At(r.From);
                    var b = At(r.To);
                    Color color = used ? pathColor : option ? Gold : (Color)muted;
                    Line(p, used ? new Color32(33, 75, 88, 255) : new Color32(30, 55, 74, 255), size * .48f, a, b);
                    Line(p, color, Mathf.Max(2, size * (used ? .105f : .054f)), a, b);
                    if (Vector2.Distance(a, b) < size * 1.24f) continue;
                    var mid = (a + b) * .5f;
                    var dir = (b - a).normalized * (.136f * size);
                    var side = new Vector2(dir.y, -dir.x);
                    Line(p, color, Mathf.Max(1.7f, size * .056f), mid-dir+side, mid+dir*.25f, mid-dir-side);
                }
            }

            PlanFlights(p, grid);
            for (int i = 0; i < points.Count; i++)
            {
                if (Draft.Sketch?.IsPlatform(i) == true ||
                    (Draft.Network != null && Draft.Sites.Any(s => s.Point == i && s.Kind == SiteKind.Platform))) continue;
                bool entrance = Entries.Contains(i);
                bool selected = (Tracing && i == entry) || (!Tracing && SelectedRoute?.IsAir == true &&
                    SelectedRoute.Nodes[0] == i) || path.Any(r => roads[r].From == i || roads[r].To == i);
                bool option = Tracing && (!HasEntry || TracingAir ? entrance : roads.Any(r => r.To == i && Option(r)));
                Vector2 at = At(i);
                if (option)
                {
                    Dot(p, Gold, at, size * (hover == i ? .48f : .42f));
                    Dot(p, Ink, at, size * .37f);
                }
                if (i == PlanCore) Marker(p, at, size * .34f, false);
                else if (entrance) Dot(p, selected ? pathColor : option ? Gold : (Color)muted, at, size * .32f);
                else
                {
                    Dot(p, Ink, at, size * .2f);
                    Dot(p, option ? Gold : selected ? pathColor : (Color)muted, at, size * .119f);
                }
                if (Tracing && i == Head && !ReachedCore)
                    Dot(p, Mint, at, size * .25f);
            }
            PaintAirHandles(p, grid);
            PaintProgress(p, grid);
        }
    }
}
