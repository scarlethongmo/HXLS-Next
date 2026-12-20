using System.Linq;
using Hxls.Content;
using UnityEngine;
using UnityEngine.UIElements;
using static Hxls.Player.PlayerText;
using static Hxls.Player.StudioArt;

namespace Hxls.Player
{
    internal sealed partial class StageStudio
    {
        private Slider progress;
        private StageDraft inspected;
        private RoadRoute previewRoute;
        internal string LocatedPoint => canvas.LocatedPoint;
        internal MapPosition? PreviewPosition => canvas.PreviewPosition;

        private void BindInspection()
        {
            ButtonAction("check-map", "", () =>
            {
                lanes.Cancel();
                var draft = Editor.Current;
                dialogs.Inspect(draft, problem =>
                {
                    if (Editor.Current == draft && !canvas.Tracing) Locate(problem);
                });
            });
            ButtonAction("route-uses", "", ShowUses);
            ButtonAction("show-route", T("查看路线", "View route"), () =>
            {
                routeIndex = CurrentGroup.Route;
                PlanPage(false);
                var inspector = root.Q<ScrollView>("inspector");
                var row = routeRows[routeIndex];
                inspector.schedule.Execute(() =>
                {
                    if (canvas.EditingPlan && !wavePage && !canvas.Tracing && row == routeRows[routeIndex])
                        inspector.ScrollTo(row);
                });
            });
            progress = root.Q<Slider>("route-progress");
            progress.RegisterValueChangedCallback(_ => Scrub());
            Label("preview-core", T("核心", "Core"));
        }

        internal void Locate(DraftProblem problem)
        {
            canvas.EndLink();
            if (ProblemText.IsTrigger(problem))
            {
                ConfigureTriggers();
                return;
            }
            if (problem.FieldPath == "rules.defenders" || problem.FieldPath == "rules.initialBalance")
            {
                dialogs.EditRules(Editor, RefreshConfiguration, problem);
                return;
            }
            if (problem.FieldPath?.StartsWith("tutorial.") == true)
            {
                ConfigureTutorial(problem);
                return;
            }
            if (problem.Code == DraftProblemCode.NoSite)
            {
                SitePage(true);
                canvas.SelectSite(-1);
            }
            else if (problem.Code == DraftProblemCode.TooManyRoutes) PlanPage(false);
            else if (Editor.Current.IsGrid) Tool(false);
            else
            {
                SitePage(false);
                canvas.Choose(problem.Code switch
                {
                    DraftProblemCode.MissingEntrance => SketchTool.Entrance,
                    DraftProblemCode.MissingCore => SketchTool.Core,
                    DraftProblemCode.Cycle => SketchTool.Delete,
                    _ => SketchTool.Link
                });
                // Missing markers have no point ID. Keep the selected issue for this snapshot.
                canvas.LocatedProblem = problem;
            }
            root.Q<ScrollView>("tool-rail").scrollOffset = Vector2.zero;
            root.Q<ScrollView>("inspector").scrollOffset = Vector2.zero;
            Refresh();
            Guide();
            if (problem.PointId != null)
            {
                var message = ProblemText.Location(problem, Editor.Current) + "   " + ProblemText.Advice(problem.Code);
                Hint(message, true);
            }
        }

        private void ShowUses()
        {
            var draft = Editor.Current;
            if (canvas.Tracing || draft.Plan == null) return;
            var route = draft.Plan.Routes[routeIndex];
            dialogs.Uses(draft, route, use =>
            {
                if (Editor.Current != draft || canvas.Tracing) return;
                waveIndex = use.WaveIndex;
                groupIndex = use.GroupIndex;
                PlanPage(true);
            });
        }

        private void RefreshInspection(StageDraft draft)
        {
            int count = DraftDiagnostics.Inspect(draft).Count;
            var check = root.Q<Button>("check-map");
            check.text = T("检查", "Check") + (count > 0 ? $"  ·  {count}" : "");
            check.EnableInClassList("blocked", count > 0);
            check.SetEnabled(!canvas.Tracing);
            if (draft != inspected || canvas.EditingPlan || canvas.EditingSites) canvas.LocatedProblem = null;
            bool routes = canvas.EditingPlan && !wavePage && !canvas.Tracing && draft.Plan != null;
            // Keep the map transform stable when entering and leaving a trace.
            PlanShow("route-preview", routes);
            PlanShow("trace-guide", canvas.Tracing);
            if (canvas.Tracing)
                Label("trace-guide", T("右键退一步   /   Esc 取消   /   完成后可预览路线",
                    "Right-click to step back   /   Esc to cancel   /   Finish to preview"));
            PlanShow("show-route", canvas.EditingPlan && wavePage);
            var route = routes ? draft.Plan.Routes[routeIndex] : null;
            // Recommended IDs can be reused after a topology edit. Never carry distance across snapshots.
            if (inspected != draft || previewRoute != route) progress.SetValueWithoutNotify(0);
            inspected = draft;
            previewRoute = route;
            if (route == null) { canvas.PreviewDistance = null; return; }
            var entries = draft.Sketch?.Entrances ?? draft.Network.Entrances;
            char entry = (char)('A' + entries.ToList().IndexOf(route.Nodes[0]));
            Label("preview-entry", T($"预览   ·   入口 {entry}", $"Preview   ·   Entry {entry}"));
            Scrub();
        }

        private void Scrub()
        {
            if (previewRoute == null || inspected != Editor.Current) return;
            int distance = (int)(previewRoute.Length * (double)progress.value / 100);
            canvas.PreviewDistance = distance;
            Label("preview-percent", $"{progress.value:0}%");
            root.Q("map").MarkDirtyRepaint();
        }
    }

    internal sealed partial class RouteCanvas
    {
        public DraftProblem LocatedProblem { get; set; }
        public string LocatedPoint => LocatedProblem?.PointId;
        public int? PreviewDistance { get; set; }
        public MapPosition? PreviewPosition => PreviewDistance.HasValue && !Tracing && dragFlight == null
            ? SelectedRoute?.PositionAt(PreviewDistance.Value) : null;

        private void PaintProgress(Painter2D p, Grid grid)
        {
            if (!(PreviewPosition is MapPosition position)) return;
            var route = SelectedRoute;
            int distance = PreviewDistance.Value;
            var at = grid.At(position);
            var ahead = grid.At(route.PositionAt(distance + 8));
            var behind = grid.At(route.PositionAt(distance - 8));
            var dir = (ahead - behind).normalized;
            var side = new Vector2(dir.y, -dir.x);
            bool endpoint = distance == 0 || distance == route.Length;
            float radius = endpoint ? Mathf.Max(11, grid.Pitch * .46f) : Mathf.Clamp(grid.Pitch * .23f, 9, 15);
            if (endpoint)
            {
                p.BeginPath();
                p.Arc(at, radius, Angle.Degrees(0), Angle.Degrees(360));
                p.strokeColor = Gold;
                p.lineWidth = 3;
                p.Stroke();
            }
            else
            {
                Dot(p, Ink, at, radius + 2);
                Dot(p, Gold, at, radius);
                Line(p, Ink, 2.5f, at + (side - dir * .4f) * radius * .5f,
                    at + dir * radius * .4f, at - (side + dir * .4f) * radius * .5f);
            }
        }
    }
}
