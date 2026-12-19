using System.Collections.Generic;
using Hxls.Content;
using UnityEngine;
using UnityEngine.UIElements;
using static Hxls.Player.StudioArt;

namespace Hxls.Player
{
    internal enum SiteTool { Select, Block, Platform }

    internal sealed partial class RouteCanvas
    {
        private string selectedId;
        private int hoverSite = -1;
        private RouteIssue placement;
        public bool EditingSites { get; private set; }
        public SiteTool PlacementTool { get; private set; }
        public int SelectedSite
        {
            get
            {
                if (selectedId == null) return -1;
                var sites = editor.Current.Sites;
                for (int i = 0; i < sites.Count; i++)
                    if (sites[i].Id == selectedId) return i;
                return -1;
            }
        }

        private int Highlight => EditingSites && SelectedSite >= 0
            ? editor.Current.Sites[SelectedSite].Point : hover;

        public void SetSiteMode(bool enabled)
        {
            Finish();
            EndLink();
            EditingSites = enabled;
            SelectSite(-1);
        }

        public void SelectSite(int index)
        {
            selectedId = index >= 0 ? editor.Current.Sites[index].Id : null;
            ChoosePlacement(SiteTool.Select);
        }

        public void ChoosePlacement(SiteTool tool)
        {
            PlacementTool = tool;
            if (tool != SiteTool.Select) selectedId = null;
            inside = false;
            hover = hoverRoad = hoverSite = -1;
            canvas.MarkDirtyRepaint();
        }

        private int PickSite(Vector2 cursor)
        {
            var draft = editor.Current;
            var grid = Layout;
            float best = Mathf.Max(6, Mathf.Min(90, grid.Pitch) * .37f);
            int picked = -1;
            for (int i = 0; i < draft.Sites.Count; i++)
            {
                float distance = Vector2.Distance(cursor, grid.At(draft.SitePosition(i)));
                if (distance >= best) continue;
                picked = i;
                best = distance;
            }
            return picked;
        }

        private void HoverSite(Vector2 cursor)
        {
            var draft = editor.Current;
            var raw = Coordinates(cursor);
            inside = draft.Sketch?.AutomaticSites != true && editor.TryPosition(raw.X, raw.Y, Snap, out previewPoint);
            hoverRoad = -1;
            hoverSite = inside ? PickSite(cursor) : -1;
            placement = RouteIssue.None;
            if (!inside || hoverSite >= 0 || PlacementTool == SiteTool.Select) return;
            if (PlacementTool == SiteTool.Platform)
            {
                placement = editor.CheckPlatform(previewPoint.X, previewPoint.Y, false);
                return;
            }

            if (Snap && hover < 0) hover = PickPoint(Layout.At(previewPoint));
            if (hover >= 0)
            {
                var points = draft.Sketch?.Points ?? draft.Network.Points;
                previewPoint = points[hover].Position;
                placement = editor.CheckBlock(hover);
                return;
            }

            hoverRoad = PickRoad(cursor);
            if (hoverRoad < 0) { placement = RouteIssue.BlockAnchor; return; }
            placement = editor.CheckBlockOnRoad(hoverRoad, raw.X, raw.Y, Snap, out previewPoint);
        }

        private void SiteDown(PointerDownEvent e)
        {
            canvas.Focus();
            e.StopPropagation();
            if (e.button == 1 || editor.Current.Sketch?.AutomaticSites == true)
            {
                SelectSite(-1);
                Sample(RouteIssue.None);
                return;
            }
            press = e.localPosition;
            hover = PickPoint(press);
            HoverSite(press);
            if (!inside) return;
            int index = hoverSite;
            if (index >= 0)
            {
                SelectSite(index);
                StartMove(e, index);
                Sample(RouteIssue.None);
                return;
            }
            if (PlacementTool == SiteTool.Select)
            {
                SelectSite(-1);
                Sample(RouteIssue.None);
                return;
            }
            var at = previewPoint;
            var issue = placement;
            if (issue == RouteIssue.None)
            {
                if (PlacementTool == SiteTool.Platform) issue = editor.PlacePlatform(at.X, at.Y, false);
                else if (hover >= 0) issue = editor.PlaceBlock(hover);
                else
                {
                    var raw = Coordinates(press);
                    issue = editor.PlaceBlockOnRoad(hoverRoad, raw.X, raw.Y, Snap);
                }
            }
            if (issue == RouteIssue.None) SelectSite(editor.Current.Sites.Count - 1);
            else placement = issue;
            Sample(issue);
        }

        private static void Ring(Painter2D p, Vector2 at, float radius, Color color, float width)
        {
            p.BeginPath();
            p.Arc(at, radius, Angle.Degrees(0), Angle.Degrees(360));
            p.lineWidth = width;
            p.strokeColor = color;
            p.Stroke();
        }

        private static void PaintRanges(Painter2D p, Grid grid, IReadOnlyList<Waypoint> points,
            IReadOnlyList<DeploymentSite> sites, bool ranges, int highlight)
        {
            if (!ranges) return;
            foreach (var site in sites)
            {
                if (site.Kind != SiteKind.Platform) continue;
                float radius = site.Range * grid.Pitch / MapPosition.Scale;
                var center = grid.At(points[site.Point].Position);
                bool selected = highlight == site.Point;
                Dot(p, new Color(1f, .78f, .43f, selected ? .14f : .055f), center, radius);
                Ring(p, center, radius, selected ? Gold : new Color(1, .81f, .49f, .48f), selected ? 2 : 1.4f);
            }
        }

        private static void PaintPost(Painter2D p, Vector2 at, float size, SiteKind kind, bool mini)
        {
            if (mini) { Dot(p, Gold, at, 2.2f); return; }
            Dot(p, Ink, at, size * .34f);
            Post(p, at, size * .25f, kind == SiteKind.Block);
        }

        // Keep the traffic arrow separate from a gate's two drag handles.
        // On a crowded short section the line still shows through uninterrupted.
        private static bool FitRoadArrow(Grid grid, Vector2 a, Vector2 b, float size, IReadOnlyList<Waypoint> points,
            IReadOnlyList<Road> roads, IReadOnlyList<DeploymentSite> sites, ref Vector2 at)
        {
            bool Clear(Vector2 location)
            {
                float gap = size * .8f;
                for (int i = 0; i < sites.Count; i++)
                {
                    var site = sites[i];
                    if (site.Kind == SiteKind.Block &&
                        (grid.At(site.Position(points, roads)) - location).sqrMagnitude < gap * gap) return false;
                }
                return true;
            }

            if (Clear(at)) return true;
            if ((b - a).sqrMagnitude < 9 * size * size) return false;
            at = Vector2.Lerp(a, b, .3f);
            if (Clear(at)) return true;
            at = Vector2.Lerp(a, b, .7f);
            return Clear(at);
        }

        private static void SlideHandles(Painter2D p, Grid grid, StageDraft draft, int index, Vector2 center, float size)
        {
            var roads = draft.Sketch?.Roads ?? draft.Network.Roads;
            var points = draft.Sketch?.Points ?? draft.Network.Points;
            var site = draft.Sites[index];
            void Grip(int point)
            {
                var delta = grid.At(points[point].Position) - center;
                if (delta.magnitude < size * .65f) return;
                var dir = delta.normalized;
                var side = new Vector2(dir.y, -dir.x) * (size * .072f);
                var tip = center + dir * (size * .59f);
                var back = tip - dir * (size * .075f);
                Line(p, Ink, 6, back - side, tip, back + side);
                Line(p, Mint, 2.5f, back - side, tip, back + side);
            }
            for (int i = 0; i < roads.Count; i++)
            {
                var road = roads[i];
                if (site.Road == i || site.Point == road.From) Grip(road.To);
                if (site.Road == i || site.Point == road.To) Grip(road.From);
            }
        }

        private void PaintSiteOverlay(Painter2D p, Grid grid)
        {
            var draft = editor.Current;
            float size = Mathf.Min(grid.Pitch, 90);
            int index = SelectedSite;
            if (index >= 0)
            {
                var center = grid.At(draft.SitePosition(index));
                Ring(p, center, size * .41f, Mint, 2.5f);
                if (draft.Sites[index].Kind == SiteKind.Block)
                    SlideHandles(p, grid, draft, index, center, size);
            }
            if (!inside || pointer >= 0 || PlacementTool == SiteTool.Select || hoverSite >= 0) return;
            var at = grid.At(previewPoint);
            bool valid = placement == RouteIssue.None;
            bool platform = PlacementTool == SiteTool.Platform;
            var color = valid ? Mint : Warning;
            float radius = platform ? grid.Pitch * RoadNetwork.PlatformClearance / MapPosition.Scale : size * .38f;
            Dot(p, new Color(color.r, color.g, color.b, .15f), at, radius);
            Ring(p, at, radius, color, 1.8f);
            if (valid) Post(p, at, size * .25f, !platform);
            else
            {
                var d = Vector2.one * (size * .13f);
                Line(p, Warning, 3, at - d, at + d);
                d.x = -d.x;
                Line(p, Warning, 3, at - d, at + d);
            }
        }
    }
}
