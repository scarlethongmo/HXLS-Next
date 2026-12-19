using System.Collections.Generic;
using System.Linq;

namespace Hxls.Content
{
    public sealed partial class DraftEditor
    {
        // A recommendation is copied only on request. Undo restores the implicit mode as well.
        public RouteIssue StartManualSites(bool keepPreview)
        {
            EndStroke();
            var graph = Current.Sketch;
            if (graph == null || !graph.AutomaticSites) return RouteIssue.None;
            var edit = new RoadEdit(Current) { Sites = new List<DeploymentSite>() };
            if (keepPreview)
            {
                if (graph.Preview == null) return RouteIssue.NoSpace;
                edit.Points.AddRange(graph.Preview.Points.Skip(graph.Points.Count));
                edit.Sites.AddRange(graph.Preview.Sites);
            }
            return Commit(edit);
        }

        public void UseAutomaticSites()
        {
            EndStroke();
            if (Current.Sketch?.AutomaticSites != false) return;
            var edit = new RoadEdit(Current);
            // Only platforms own points. Removing a block never erases part of the route.
            var stands = edit.Sites.Where(s => s.Kind == SiteKind.Platform).Select(s => s.Point)
                .OrderByDescending(p => p).ToArray();
            foreach (int stand in stands) edit.RemovePoint(stand);
            edit.Sites = null;
            Commit(edit);
        }

        private RouteIssue CheckCapacity(bool point)
        {
            if (Current.IsGrid) return RouteIssue.Outside;
            if (Current.Sites.Count >= RoadNetwork.MaxSites) return RouteIssue.SiteLimit;
            if (point && (Current.Network?.Points ?? Current.Sketch.Points).Count >= RoadNetwork.MaxPoints)
                return RouteIssue.NoSpace;
            return RouteIssue.None;
        }

        private static DeploymentSite NewSite(RoadEdit edit, SiteKind kind, int point)
        {
            bool block = kind == SiteKind.Block;
            edit.Sites ??= new List<DeploymentSite>();
            string id = RoadNetwork.FreshId(block ? "gate" : "tower", edit.Sites.Select(s => s.Id));
            return new DeploymentSite(id, point, kind,
                block ? 0 : DeploymentSite.DefaultRange, block ? DeploymentSite.DefaultHold : 0);
        }

        private static bool Through(IReadOnlyList<Road> roads, int point)
        {
            bool incoming = false, outgoing = false;
            for (int i = 0; i < roads.Count; i++)
            {
                incoming |= roads[i].To == point;
                outgoing |= roads[i].From == point;
            }
            return incoming && outgoing;
        }

        // A hover checks the same candidate as the click, without closing a stroke,
        // recording undo or compiling a sketch's waves on every pointer move.
        private RouteIssue FinishSite(RoadEdit edit, DeploymentSite site, bool preview)
        {
            if (site.Kind == SiteKind.Block && !site.OnRoad)
            {
                if (edit.Sites.Any(s => s.Point == site.Point)) return RouteIssue.SiteOccupied;
                if (!Through(edit.Roads, site.Point)) return RouteIssue.BlockAnchor;
            }
            edit.Sites.Add(site);
            if (!preview) return Commit(edit);
            var net = Current.Network;
            return RoadNetwork.CheckLayout(edit.Points, edit.Roads, edit.Sites,
                i => i == edit.Core || (net != null ? net.IsEntrance(i) : edit.Entrances.Contains(i)));
        }

        public RouteIssue CheckBlock(int point) => Block(point, true);
        public RouteIssue PlaceBlock(int point) => Block(point, false);

        private RouteIssue Block(int point, bool preview)
        {
            if (!preview) EndStroke();
            var issue = CheckCapacity(false);
            if (issue != RouteIssue.None) return issue;
            var edit = new RoadEdit(Current);
            if (point < 0 || point >= edit.Points.Count) return RouteIssue.Outside;
            return FinishSite(edit, NewSite(edit, SiteKind.Block, point), preview);
        }

        public RouteIssue CheckBlockOnRoad(int road, int x, int y, bool snap) =>
            RoadBlock(road, x, y, snap, true, out _);
        public RouteIssue CheckBlockOnRoad(int road, int x, int y, bool snap, out MapPosition projected) =>
            RoadBlock(road, x, y, snap, true, out projected);
        public RouteIssue PlaceBlockOnRoad(int road, int x, int y, bool snap) =>
            RoadBlock(road, x, y, snap, false, out _);

        // Snap the cursor first. The last operation is always projection onto the
        // original road, including diagonal roads which miss the grid centre.
        private RouteIssue RoadBlock(int road, int x, int y, bool snap, bool preview, out MapPosition projected)
        {
            projected = new MapPosition(x, y);
            if (!preview) EndStroke();
            var issue = CheckCapacity(false);
            if (issue != RouteIssue.None) return issue;
            if (!TryPosition(x, y, snap, out var at)) return RouteIssue.Outside;
            var edit = new RoadEdit(Current);
            if (road < 0 || road >= edit.Roads.Count) return RouteIssue.Outside;
            var block = NewSite(edit, SiteKind.Block, -1);
            block = ProjectBlock(block, road, edit.Points, edit.Roads, at);
            projected = block.Position(edit.Points, edit.Roads);
            return FinishSite(edit, block, preview);
        }

        private static DeploymentSite ProjectBlock(DeploymentSite block, int road, IReadOnlyList<Waypoint> points,
            IReadOnlyList<Road> roads, MapPosition cursor)
        {
            var edge = roads[road];
            var a = points[edge.From].Position;
            var b = points[edge.To].Position;
            long square = a.DistanceSquared(b);
            long dot = (cursor.X - a.X) * (b.X - a.X) + (cursor.Y - a.Y) * (b.Y - a.Y);
            if (dot <= 0) return block.At(edge.From);
            if (dot >= square) return block.At(edge.To);
            int along = (int)((dot * DeploymentSite.AlongScale + square / 2) / square);
            return block.On(road, System.Math.Clamp(along, 1, DeploymentSite.AlongScale - 1));
        }

        private int movingBlock = -1;
        private DeploymentSite slideAnchor;

        public void BeginSiteMove(int index)
        {
            EndStroke();
            var site = Current.Sites[index];
            if (site.Kind == SiteKind.Platform) { BeginMove(site.Point); return; }
            strokeStart = Current;
            movingBlock = index;
            slideAnchor = site;
        }

        // Follow connected roads only. The current segment wins ties. A visual
        // crossing or nearby parallel lane is not an invitation to change paths.
        private DeploymentSite SlideTo(MapPosition cursor)
        {
            var points = strokeStart.Network?.Points ?? strokeStart.Sketch.Points;
            var roads = strokeStart.Network?.Roads ?? strokeStart.Sketch.Roads;
            var best = slideAnchor;
            int nearest = int.MaxValue;
            void Consider(int i)
            {
                var candidate = ProjectBlock(slideAnchor, i, points, roads, cursor);
                var p = candidate.Position(points, roads);
                int distance = p.DistanceSquared(cursor);
                if (distance >= nearest) return;
                nearest = distance;
                best = candidate;
            }
            if (best.OnRoad) Consider(best.Road);
            // A quick mouse move can pass several short bends in a single sample.
            for (int step = 0; step < roads.Count; step++)
            {
                int via = best.Point;
                if (best.OnRoad)
                {
                    var edge = roads[best.Road];
                    var at = best.Position(points, roads);
                    if (at.DistanceSquared(points[edge.From].Position) <= 25 * 25) via = edge.From;
                    else if (at.DistanceSquared(points[edge.To].Position) <= 25 * 25) via = edge.To;
                    else break;
                }
                // Keep a small capture area for exact shared junctions.
                if (cursor.DistanceSquared(points[via].Position) <= 12 * 12) return best.At(via);
                int previous = nearest;
                for (int i = 0; i < roads.Count; i++)
                    if (roads[i].From == via || roads[i].To == via) Consider(i);
                if (nearest == previous || best.Point == via) break;
            }
            return best;
        }

        // Only the site list changes during a slide or a value edit. In particular,
        // no route enumeration or wave generation belongs in the pointer loop.
        private static RouteIssue ReplaceSite(StageDraft draft, int index, DeploymentSite value, out StageDraft next)
        {
            var net = draft.Network;
            var graph = draft.Sketch;
            var sites = draft.Sites.ToArray();
            sites[index] = value;
            next = draft;
            var issue = RoadNetwork.CheckLayout(net?.Points ?? graph.Points, net?.Roads ?? graph.Roads, sites,
                i => net != null ? i == net.Core || net.IsEntrance(i) : i == graph.Core || graph.Entrances.Contains(i));
            if (issue != RouteIssue.None) return issue;
            var updated = System.Array.AsReadOnly(sites);
            next = net != null
                ? draft.WithNetwork(net.WithSiteValues(updated), draft.Title, draft.TravelTicks, draft.Health)
                : draft.WithSketch(new RoadSketch(graph, updated), draft.Title, draft.TravelTicks, draft.Health);
            return RouteIssue.None;
        }

        private RouteIssue SlideBlock(int x, int y, bool snap)
        {
            if (!TryPosition(x, y, snap, out var at))
            {
                Current = strokeStart;
                return RouteIssue.Outside;
            }
            var start = strokeStart.Sites[movingBlock];
            var next = SlideTo(at);
            // Projecting a rounded, visible position back onto a diagonal may
            // lose a fraction of its saved progress. Returning to it is a no-op.
            if (start.OnRoad && (next.Road == start.Road || slideAnchor.Road == start.Road) &&
                at.DistanceSquared(strokeStart.SitePosition(movingBlock)) == 0) next = start;
            if (next.Point == start.Point && next.Road == start.Road && next.Along == start.Along)
            {
                slideAnchor = start;
                Current = strokeStart;
                return RouteIssue.None;
            }
            if (Current != strokeStart && next.Point == slideAnchor.Point &&
                next.Road == slideAnchor.Road && next.Along == slideAnchor.Along) return RouteIssue.None;
            if (!next.OnRoad && !Through(strokeStart.Network?.Roads ?? strokeStart.Sketch.Roads, next.Point))
            {
                Current = strokeStart;
                return RouteIssue.BlockAnchor;
            }
            var issue = ReplaceSite(strokeStart, movingBlock, next, out var draft);
            Current = draft;
            if (issue == RouteIssue.None) slideAnchor = next;
            return issue;
        }

        public RouteIssue CheckPlatform(int x, int y, bool snap) => Platform(x, y, snap, true);
        public RouteIssue PlacePlatform(int x, int y, bool snap) => Platform(x, y, snap, false);

        private RouteIssue Platform(int x, int y, bool snap, bool preview)
        {
            if (!preview) EndStroke();
            var issue = CheckCapacity(true);
            if (issue != RouteIssue.None) return issue;
            if (!TryPosition(x, y, snap, out var at)) return RouteIssue.Outside;
            var edit = new RoadEdit(Current);
            int point = edit.Points.Count;
            edit.Points.Add(new Waypoint(RoadNetwork.FreshId("stand", edit.Points.Select(p => p.Id)), at));
            return FinishSite(edit, NewSite(edit, SiteKind.Platform, point), preview);
        }

        public RouteIssue RemoveSite(int index)
        {
            EndStroke();
            if (index < 0 || index >= Current.Sites.Count) return RouteIssue.Outside;
            var edit = new RoadEdit(Current);
            var site = edit.Sites[index];
            if (site.Kind == SiteKind.Platform) edit.RemovePoint(site.Point);
            else edit.Sites.RemoveAt(index);
            return Commit(edit);
        }

        public RouteIssue SetSiteValue(int index, int value)
        {
            EndStroke();
            if (index < 0 || index >= Current.Sites.Count) return RouteIssue.Outside;
            var site = Current.Sites[index];
            bool block = site.Kind == SiteKind.Block;
            if (value < (block ? 1 : DeploymentSite.MinRange) ||
                value > (block ? DeploymentSite.MaxHold : DeploymentSite.MaxRange)) return RouteIssue.InvalidSetting;
            if (value == (block ? site.HoldTicks : site.Range)) return RouteIssue.None;
            var issue = ReplaceSite(Current, index, site.WithValue(value), out var next);
            if (issue != RouteIssue.None) return issue;
            Record(Current);
            Current = next;
            return RouteIssue.None;
        }
    }
}
