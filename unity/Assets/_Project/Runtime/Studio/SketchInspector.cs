using System.Linq;
using Hxls.Content;
using UnityEngine;
using static Hxls.Player.PlayerText;
using static Hxls.Player.StudioArt;
using UnityEngine.UIElements;

namespace Hxls.Player
{
    internal sealed partial class StageStudio
    {
        private void BindSketchTools()
        {
            void Choose(SketchTool tool)
            {
                canvas.LocatedProblem = null;
                canvas.Choose(tool);
                Refresh();
                Guide();
            }
            Bind("place-entry", T("入口", "Entry"), () => Choose(SketchTool.Entrance));
            Bind("place-core", T("核心", "Core"), () => Choose(SketchTool.Core));
            Bind("link", T("画路", "Link"), () => Choose(SketchTool.Link));
            Bind("move-point", T("移动", "Move"), () => Choose(SketchTool.Move));
            Bind("remove", T("删除", "Delete"), () => Choose(SketchTool.Delete));
            Bind("sketch-snap", T("吸附", "Snap"), () => { canvas.Snap = !canvas.Snap; Refresh(); Guide(); });
            Label("network-title", T("路网检查", "Road check"));
            Label("junction-label", T("接通", "Junction"));
            Label("crossing-label", T("跨过", "Crossing"));
            root.Q("junction-symbol").generateVisualContent += c => Junction(c.painter2D, new Vector2(11, 11), 9);
            root.Q("crossing-symbol").generateVisualContent += c =>
            {
                var p = c.painter2D;
                Line(p, Coral, 2.6f, new Vector2(3, 3), new Vector2(19, 19));
                Line(p, Ink, 7, new Vector2(3, 19), new Vector2(19, 3));
                Line(p, Blue, 2.6f, new Vector2(3, 19), new Vector2(19, 3));
            };
        }

        private void RefreshSketch(RoadSketch graph)
        {
            void Selected(string id, SketchTool tool) => root.Q(id).EnableInClassList("selected", canvas.Tool == tool);
            Selected("place-entry", SketchTool.Entrance);
            Selected("place-core", SketchTool.Core);
            Selected("link", SketchTool.Link);
            Selected("move-point", SketchTool.Move);
            Selected("remove", SketchTool.Delete);
            root.Q("sketch-snap").EnableInClassList("selected", canvas.Snap);
            bool ready = Editor.Current.IsPlayable;
            root.Q("network-state").EnableInClassList("ready", ready);
            Label("network-state", ready ? T("可试玩", "Ready") : T("未完成", "In progress"));
            int n = graph.Points.Count, r = graph.Roads.Count, e = graph.Entrances.Count;
            Label("sketch-counts", T($"入口  {e} / 8     路点  {n} / 48     道路  {r} / 48",
                $"Entries {e}/8     Points {n}/48     Links {r}/48"));
            var focused = canvas.LocatedProblem;
            Label("sketch-check", focused == null
                ? graph.Preview != null && !ready ? ProblemText.First(Editor.Current) : SketchStatus(graph)
                :
                (ProblemText.Location(focused, Editor.Current) + "\n" + ProblemText.Advice(focused.Code)).TrimStart());
            int routes = graph.Preview?.Routes.Count ?? 0;
            Label("length", graph.Preview != null ? T($"{routes} 条路线", routes == 1 ? "1 path" : $"{routes} paths")
                : T($"{r} 段道路", r == 1 ? "1 link" : $"{r} links"));
            Label("tip-heading", T("画路技巧", "Drawing tips"));
            Label("sketch-tip", T("从已有路点出发可以分岔，点到另一条路上就会合流。直接跨过道路互不相通，点击交叉处才会接通。",
                "Start at a point to fork. End on a road to merge. Crossings stay separate until you click them with Link."));
        }

        private static string SketchStatus(RoadSketch graph)
        {
            switch (graph.Issue)
            {
                case SketchIssue.MissingEntrance:
                    return T("先标一个入口。可以随时保存，稍后接着画。",
                        "Mark an entrance to begin. You can save at any time.");
                case SketchIssue.MissingCore:
                    return T("还缺一个核心。选“核心”后点击空地或已有的终点。",
                        "Select Core, then click open space or a dead end.");
                case SketchIssue.Unreachable:
                    return T("红圈处没有来路。接入一条路、标为入口，或删除该点。",
                        "The circled point needs an incoming road. Link to it, mark it as an entry or delete it.");
                case SketchIssue.DeadEnd:
                    if (graph.Entrances.Contains(graph.ProblemPoint))
                        return T("红圈入口还没有去路。可继续画路，也可在「编排」添加空中路线。",
                            "This entry needs a road or an air route. Use Plan to add a flight.");
                    return T("红圈处是断头路。选“画路”，从红圈继续连向核心。",
                        "A road stops at the circled point. Use Link to continue towards the core.");
                case SketchIssue.Cycle:
                    return T("红圈处有环路。请删除其中一段，让道路单向通往核心。",
                        "The circled point is in a loop. Delete a link so roads lead to the core.");
                case SketchIssue.TooManyRoutes:
                    return T("分岔组合超过 8 条。去「编排」自行选路，或减少分支。",
                        "Over 8 paths. Trace a route in Plan or reduce the forks.");
                case SketchIssue.NoSite:
                    if (!graph.AutomaticSites) return MissingSites();
                    return T("放不下试玩部署位。请在路旁留一格空地，或增加中途路点。",
                        "No room for a test site. Leave a tile beside a road or add a waypoint.");
                default:
                    var net = graph.Preview;
                    int ground = net.Sites.Count(s => s.Kind == SiteKind.Ground);
                    int platforms = net.Sites.Count - ground;
                    string waves = net.Waves.Count == 1 ? "1 wave" : $"{net.Waves.Count} waves";
                    string sites = graph.AutomaticSites ? T("自动推荐", "Suggested") : T("手动布设", "Custom");
                    string source = graph.AutomaticPlan ? T("自动编排", "Automatic") : T("手动编排", "Manual");
                    return T($"{source} · {net.Waves.Count} 波，共 {net.UnitCount} 个目标。\n{sites} · 地面位 {ground} 个，高台 {platforms} 座。",
                        $"{source} · {net.UnitCount} units in {waves}\n{sites} · Ground {ground}  ·  Platforms {platforms}");
            }
        }

        private void SketchGuide()
        {
            Hint(canvas.Tool switch
            {
                SketchTool.Entrance => T("点击空地或路线起点设置入口，随后可连续画路。再点入口可取消标记。",
                    "Click open space or a start point to set an entry. Click it again with Entry to unmark."),
                SketchTool.Core when canvas.Linking => T("点击空地连到新核心，或点击当前末端将它设为核心。右键停止连线。",
                    "Click open space to link a new core, or mark the current tip. Right-click to stop."),
                SketchTool.Core => T("点击空地或断头路的末端设置核心。再点核心可取消标记。",
                    "Click open space or a dead end to mark the core. Click it again to unmark."),
                SketchTool.Move => T("拖动入口、核心或普通路点。打开吸附可将落点对齐到格心。",
                    "Drag a marker. Turn on Snap to align it to the nearest tile centre."),
                SketchTool.Delete => T("点击道路只删除这一段。删除路点会同时移除相连的道路。可撤销。",
                    "Click a road to remove it. Deleting a point also removes its links. Undo restores both."),
                _ when canvas.Linking => T("连续点击画路，点到核心或已有道路即可收笔。右键或 Esc 停止连线。",
                    "Click to extend. Meet the core or a road to finish. Right-click or Esc to stop."),
                _ => T("点击路点开始连线，或点击道路添加路口。交叉处直接跨过就不会接通。",
                    "Start at a point or click a road to add a junction. Drawing across keeps roads separate.")
            });
        }
    }
}
