using System;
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
        private readonly Button[] routeRows = new Button[RoadNetwork.MaxRoutes];
        private TextField routeName;
        private int routeIndex, replacing;
        private bool wavePage;

        private void ButtonAction(string id, string text, Action action)
        {
            var button = root.Q<Button>(id);
            button.text = text;
            button.clicked += () => { canvas.Finish(); action(); };
        }

        private void BindPlanTools()
        {
            ButtonAction("edit-plan", T("编排", "Plan"), () => PlanPage(false));
            Bind("plan-routes", T("路线", "Routes"), () => PlanPage(false));
            Bind("plan-waves", T("波次", "Waves"), () => PlanPage(true));
            ButtonAction("path-adopt", T("采用推荐", "Use paths"), () => PlanEdit(Editor.AdoptPlan()));
            ButtonAction("path-auto", T("恢复自动路线与波次", "Restore automatic plan"), () =>
            {
                routeIndex = waveIndex = groupIndex = 0;
                PlanEdit(Editor.UseAutomaticPlan());
            });
            ButtonAction("path-add", T("新增路线", "Add route"), () => StartTrace(-1));
            ButtonAction("path-replace", T("重选走法", "Redraw"), () => StartTrace(routeIndex, Editor.Current.Plan.Routes[routeIndex].IsAir));
            ButtonAction("path-delete", T("删除路线", "Delete"), () => PlanEdit(Editor.DeleteRoute(routeIndex)));
            ButtonAction("trace-back", T("退一步", "Step back"), canvas.StepBack);
            ButtonAction("trace-cancel", T("取消", "Cancel"), CancelTrace);
            ButtonAction("trace-apply", T("完成路线", "Finish route"), ApplyTrace);
            canvas.TraceChanged = valid =>
            {
                Refresh();
                if (valid) Guide();
                else if (canvas.TracingAir)
                    Hint(canvas.HasEntry
                        ? T("控制点最多 8 个。请点地图内的位置，或右键退一步。", "Pick a position in the map. Up to 8 handles. Right-click for back.")
                        : T("请先点亮起的起飞入口。", "Choose a highlighted entry first."), true);
                else if (canvas.ReachedCore) Guide();
                else Hint(T("请点亮起的入口或顺着箭头选择下一段。右键退一步。",
                    "Choose a highlighted entry or follow an arrow. Right-click to step back."), true);
            };

            Label("path-label", T("路线名称", "Route name"));
            routeName = root.Q<TextField>("path-name");
            routeName.maxLength = RoadPlan.MaxName;
            routeName.isDelayed = true;
            routeName.RegisterValueChangedCallback(e =>
            {
                if (!canvas.Tracing) PlanEdit(Editor.RenameRoute(routeIndex, e.newValue.Trim()));
            });
            for (int i = 0; i < routeRows.Length; i++)
            {
                int index = i;
                var row = routeRows[i] = new Button(() => { canvas.Finish(); routeIndex = index; Refresh(); Guide(); })
                    { name = "path-row-" + i };
                foreach (string part in new[] { "path-index", "path-name", "path-count" })
                {
                    var item = new Label { pickingMode = PickingMode.Ignore, enableRichText = false };
                    item.AddToClassList(part);
                    if (part == "path-name") item.AddToClassList("spacer");
                    row.Add(item);
                }
                root.Q("path-list").Add(row);
            }
            root.Q<Label>("plan-active").enableRichText = false;
            BindFlightTools();
            BindWaveTools();
        }

        private void PlanPage(bool waves)
        {
            if (canvas.Tracing) return;
            lanes.Cancel();
            canvas.SetSiteMode(false);
            canvas.SetPlanMode(true);
            wavePage = waves && Editor.Current.Plan != null;
            root.Q<ScrollView>("inspector").scrollOffset = Vector2.zero;
            OnPaint(RouteIssue.None);
        }

        private void StartTrace(int index, bool air = false)
        {
            var d = Editor.Current;
            replacing = index;
            string name;
            if (index >= 0) name = d.Plan.Routes[index].Name;
            else
            {
                int n = air ? 1 : d.Sketch?.AutomaticPlan == true ? 1 : d.Plan.Routes.Count + 1;
                do
                {
                    name = air ? T($"航线 {n}", $"Flight {n}") : T($"路线 {n}", $"Route {n}");
                    n++;
                } while (d.Plan != null && d.Plan.Routes.Any(r => r.Name == name));
            }
            TraceControls(true, air);
            routeName.SetValueWithoutNotify(name);
            root.Q<ScrollView>("inspector").scrollOffset = Vector2.zero;
            OnPaint(RouteIssue.None);
        }

        private void TraceControls(bool tracing, bool air = false)
        {
            canvas.SetTracing(tracing, air, air && replacing >= 0 ? Editor.Current.Plan.Routes[replacing] : null);
            foreach (string id in new[] { "edit-pages", "new", "open", "exit", "twinwake", "save", "save-copy", "map-title" })
                root.Q(id).SetEnabled(!tracing);
        }

        private void ApplyTrace()
        {
            string name = routeName.value.Trim();
            PlanIssue result;
            if (canvas.TracingAir)
            {
                if (canvas.FlightTrace == null) return;
                var controls = canvas.FlightTrace.Controls;
                result = replacing < 0 ? Editor.AddAirRoute(name, canvas.TraceEntry, controls)
                    : Editor.ReplaceAirRoute(replacing, name, canvas.TraceEntry, controls);
            }
            else result = replacing < 0 ? Editor.AddRoute(name, canvas.Trace)
                : Editor.ReplaceRoute(replacing, name, canvas.Trace);
            if (result == PlanIssue.None)
            {
                routeIndex = replacing < 0 ? Editor.Current.Plan.Routes.Count - 1 : replacing;
                TraceControls(false);
            }
            PlanEdit(result);
        }

        private void CancelTrace()
        {
            TraceControls(false);
            OnPaint(RouteIssue.None);
        }

        private void PlanEdit(PlanIssue result)
        {
            Refresh();
            if (result == PlanIssue.None) { Guide(); return; }
            Hint(result switch
            {
                PlanIssue.InvalidName => T("请输入 1 至 32 个字符的单行路线名。", "Enter a route name of 1–32 characters on one line."),
                PlanIssue.DuplicateName => T("已有同名路线。请换个名称。", "That route name is already in use."),
                PlanIssue.RouteInUse => T("仍有编队使用这条路线。点「引用编队」逐队换路后再删除。",
                    "Route in use. Open Groups and reassign each group before deleting."),
                PlanIssue.RouteLimit => T("路线已满，请先删除一条未使用的路线。", "Route limit reached. Delete an unused route first."),
                PlanIssue.WaveLimit => T("波次已满，请先移除一波。", "Wave limit reached. Remove a wave first."),
                PlanIssue.GroupLimit => T("本波编队已满，请换一波。", "This wave is full. Choose another wave."),
                PlanIssue.LastWave => T("至少保留一波。", "Keep at least one wave."),
                PlanIssue.LastGroup => T("每波至少保留一个编队。", "Keep at least one group per wave."),
                PlanIssue.UnknownEnemy => ProblemText.Advice(DraftProblemCode.UnknownEnemy),
                PlanIssue.EnemyRouteMismatch => ProblemText.Advice(DraftProblemCode.EnemyRouteMismatch),
                PlanIssue.Outside => T("超出可用范围，请检查位置或数值。", "Out of range. Check the position or value."),
                PlanIssue.Unavailable => T("请先完成路网或选好路线。", "Finish the roads or select a route first."),
                PlanIssue.UnservedEntry => T("这是该入口唯一的航线，须为它保留一条路线。", "This entry needs at least one route."),
                PlanIssue.InvalidPath => T("从入口沿箭头选到核心，最多 48 段。", "Follow arrows from an entry to the core, up to 48 links."),
                _ => T("暂时无法这样编排，请检查路线和编队。", "Check the selected route and group.")
            }, true);
        }

        private static string LinkCount(int n) => T($"{n} 段", n == 1 ? "1 link" : $"{n} links");

        private void PlanGuide()
        {
            if (canvas.TracingAir)
            {
                if (!canvas.HasEntry)
                    Hint(T("点击亮起的入口起飞，终点是核心。", "Click a highlighted entry to fly to the core."));
                else if (canvas.FlightTrace.Controls.Count == 0)
                    Hint(T("现在完成可直飞。点击空地或拖动加号拉出弧线，Esc 取消。",
                        "Finish now for a direct flight. Click or drag the plus to bend it. Esc cancels."));
                else Hint(T("拖动金色圆环调弧度。右键移除控制点，Esc 取消，完成后可加入波次。",
                    "Drag a gold ring to bend the flight. Right-click a handle to remove it. Esc cancels."));
                return;
            }
            if (canvas.Tracing)
            {
                Hint(canvas.ReachedCore ? T("已到核心。确认名称后点「完成路线」，也可右键退一步。",
                        "Core reached. Check the name and finish the route, or right-click to go back.")
                    : canvas.HasEntry ? T("点击金色路点或路段继续。右键退一步，Esc 取消。",
                        "Click a gold point or link. Right-click to undo a step. Esc cancels.")
                    : T("在地图上点一个亮起的入口，开始选路。", "Click a highlighted entrance on the map to start."));
                return;
            }
            var draft = Editor.Current;
            if (!draft.IsPlayable)
            {
                if (draft.Sketch?.Preview != null || draft.Network?.Sites.Count > 0)
                {
                    Hint(ProblemText.First(draft), true);
                    return;
                }
                if (draft.Sketch != null && draft.Sketch.Issue == SketchIssue.DeadEnd &&
                    draft.Sketch.Entrances.Contains(draft.Sketch.ProblemPoint))
                    Hint(T("入口可以连接地面道路，也可点「+ 空中路线」直接起飞。", "Draw a road or add an air route from the unconnected entry."));
                else if (draft.Sketch == null || draft.Sketch.Issue == SketchIssue.NoSite)
                    Hint(T("请到「部署点」至少布设一个位置，再试玩。", "Add at least one site in Sites to playtest."), true);
                else if (draft.Sketch.Issue == SketchIssue.TooManyRoutes)
                    Hint(T("分岔组合超过 8 条。点「自行选路」指定需要的走法。", "Over 8 paths. Use Trace first to choose your routes."), true);
                else Hint(T("路网尚未连通。请切到「路网」检查，当前编排可以保存。",
                    "Check connectivity in Roads. The current draft can still be saved."), true);
                return;
            }
            if (wavePage)
                Hint(Editor.Current.Sketch?.AutomaticPlan == true ?
                    T("这是推荐编排。首次修改会保留当前路线，并转为手动编排。",
                        "Suggested plan. Your first edit keeps these routes and switches to manual planning.") :
                    T("点时间轴选编队，拖动空心圆调整出发时间。同帧按从上到下出发。",
                        "Select a lane. Drag a hollow dot to shift the group. Ties follow row order."));
            else if (draft.Plan?.Routes[routeIndex].IsAir == true)
                Hint(T("拖动金色圆环调整弧度。点「调整航线」可以增减控制点或更换入口。",
                    "Drag a gold ring to bend the flight. Edit flight to add handles or switch entry."));
            else Hint(T("拖动下方滑块预览走向。点「引用编队」查看使用这条路线的所有编队。",
                "Drag the slider to preview the route. Open Groups to see all assignments."));
        }

        private void PlanShow(string id, bool show) =>
            root.Q(id).style.display = show ? DisplayStyle.Flex : DisplayStyle.None;

        // Undoing a deletion or redoing an addition should reopen the restored item.
        private void FollowHistory(RoadPlan before, RoadPlan after)
        {
            if (!canvas.EditingPlan || before == after || before == null || after == null) return;
            if (wavePage)
            {
                if (before.Waves.Count < after.Waves.Count)
                {
                    for (int i = 0; i < after.Waves.Count; i++)
                        if (!before.Waves.Contains(after.Waves[i])) { waveIndex = i; groupIndex = 0; break; }
                }
                else if (waveIndex < before.Waves.Count && waveIndex < after.Waves.Count)
                {
                    var previous = before.Waves[waveIndex];
                    int moved = after.Waves.ToList().IndexOf(previous);
                    if (moved >= 0) waveIndex = moved;
                    else if (groupIndex < previous.Groups.Count && after.Waves[waveIndex].Groups.Count == previous.Groups.Count)
                    {
                        var groups = after.Waves[waveIndex].Groups;
                        var selected = previous.Groups[groupIndex];
                        if (!groups[groupIndex].Equals(selected) && groups.Count(g => g.Equals(selected)) == 1 &&
                            previous.Groups.All(g => groups.Contains(g)))
                            groupIndex = groups.ToList().IndexOf(selected);
                    }
                    else if (after.Waves[waveIndex].Groups.Count > previous.Groups.Count)
                    {
                        var groups = after.Waves[waveIndex].Groups;
                        groupIndex = groups.Count - 1;
                        for (int i = 0; i < previous.Groups.Count; i++)
                            if (!previous.Groups[i].Equals(groups[i])) { groupIndex = i; break; }
                    }
                }
                return;
            }
            if (after.Routes.Count <= before.Routes.Count)
            {
                var selected = before.Routes[routeIndex];
                // A regenerated suggestion can reuse both an index and an ID for a different walk.
                routeIndex = after.IsCustom ? after.Routes.ToList().FindIndex(r => r.Id == selected.Id)
                    : after.Routes.ToList().IndexOf(selected);
                if (routeIndex < 0) routeIndex = 0;
                return;
            }
            for (int i = 0; i < after.Routes.Count; i++)
                if (!before.Routes.Any(r => r.Id == after.Routes[i].Id)) { routeIndex = i; break; }
        }

        private void ClampPlanSelection(RoadPlan plan)
        {
            if (plan == null)
            {
                wavePage = false;
                waveIndex = groupIndex = routeIndex = 0;
                return;
            }
            waveIndex = Mathf.Clamp(waveIndex, 0, plan.Waves.Count - 1);
            groupIndex = Mathf.Clamp(groupIndex, 0, plan.Waves[waveIndex].Groups.Count - 1);
            routeIndex = Mathf.Clamp(routeIndex, 0, plan.Routes.Count - 1);
        }

        private void RefreshPlan(StageDraft d)
        {
            bool editing = canvas.EditingPlan;
            bool tracing = canvas.Tracing;
            root.EnableInClassList("plan-mode", editing);
            root.Q("edit-plan").EnableInClassList("selected", editing);
            PlanShow("plan-timeline", editing && wavePage);
            if (!editing) return;

            var plan = d.Plan;
            root.Q("plan-routes").EnableInClassList("selected", !wavePage);
            root.Q("plan-waves").EnableInClassList("selected", wavePage);
            root.Q("plan-waves").SetEnabled(plan != null && !tracing);
            root.Q("plan-routes").SetEnabled(!tracing);
            canvas.ShowAirHandles = !wavePage;
            PlanShow("paths-panel", !wavePage);
            PlanShow("waves-panel", wavePage);
            if (wavePage)
            {
                RefreshWaves(plan);
                return;
            }

            bool auto = d.Sketch?.AutomaticPlan == true;
            int n = plan?.Routes.Count ?? 0;
            canvas.ActiveRoute = routeIndex;
            bool air = canvas.TracingAir || !tracing && plan?.Routes[routeIndex].IsAir == true;
            Label("path-label", air ? T("航线名称", "Flight name") : T("路线名称", "Route name"));
            Label("paths-title", canvas.TracingAir ? T("空中路线", "Air route") : tracing ? T("手选路线", "Trace route")
                : auto ? T("推荐路线", "Suggested routes") : T("路线", "Routes"));
            Label("paths-count", tracing ? LinkCount(canvas.Trace.Count) : $"{n} / 8");
            PlanShow("path-options", !tracing);
            PlanShow("path-adopt", !tracing && auto && plan != null);
            PlanShow("path-list", !tracing);
            PlanShow("path-detail", tracing || !auto);
            PlanShow("path-edit", !tracing);
            PlanShow("trace-actions", tracing);
            PlanShow("air-detail", !tracing && air);
            root.Q<Button>("path-replace").text = air ? T("调整航线", "Edit flight") : T("重选走法", "Redraw");
            root.Q<Button>("trace-apply").text = air ? T("完成航线", "Finish flight") : T("完成路线", "Finish route");
            PlanShow("path-auto", !tracing && !auto && d.Sketch != null);
            root.Q("trace-back").SetEnabled(canvas.HasEntry);
            root.Q("trace-apply").SetEnabled(canvas.ReachedCore);
            root.Q<Button>("path-add").text = auto ? T("自行选路", "Trace first") : T("+ 地面路线", "+ Ground route");
            bool endpoints = d.Network != null || (d.Sketch.Entrances.Count != 0 && d.Sketch.Core >= 0);
            root.Q("path-add").SetEnabled((auto || n < RoadNetwork.MaxRoutes) && endpoints &&
                (d.Sketch?.Roads.Count ?? d.Network.Roads.Count) != 0);
            root.Q("path-flight").SetEnabled(n < RoadNetwork.MaxRoutes && endpoints);
            if (canvas.TracingAir) { ShowFlightTrace(d); return; }
            if (tracing)
            {
                string step = canvas.ReachedCore ? T("已到核心", "Core reached") :
                    canvas.HasEntry ? T("选择下一段", "Choose next link") : T("选择入口", "Choose an entry");
                Label("plan-active", step);
                root.Q("plan-active").style.color = Mint;
                Label("plan-info", T($"已选  {canvas.Trace.Count} / 48 段", $"{canvas.Trace.Count} / 48 links"));
                Label("paths-status", T("沿金色箭头选到核心。完成后一次性保存这条走法，路形保持不变。",
                    "Follow the gold arrows to the core. Finishing records one edit and preserves the roads."));
                return;
            }
            for (int i = 0; i < routeRows.Length; i++)
            {
                var row = routeRows[i];
                row.style.display = i < n ? DisplayStyle.Flex : DisplayStyle.None;
                if (i >= n) continue;
                var r = plan.Routes[i];
                row.EnableInClassList("selected", routeIndex == i);
                ((Label)row[0]).text = (i + 1).ToString("00");
                row.EnableInClassList("flight-row", r.IsAir);
                row[0].style.color = RouteTint(plan, i);
                ((Label)row[1]).text = r.Name;
                ((Label)row[2]).text = r.IsAir ? T("空中", "Air") : LinkCount(r.Roads.Count);
            }
            if (plan == null)
            {
                Label("paths-status", SketchStatus(d.Sketch));
                Label("plan-active", T("尚无路线", "No routes yet"));
                root.Q("plan-active").style.color = Gold;
                Label("plan-info", "");
                return;
            }
            var route = plan.Routes[routeIndex];
            int uses = DraftDiagnostics.RouteUses(d, route.Id).Count;
            root.Q<Button>("route-uses").text = T($"引用编队  {uses}", $"Groups  {uses}");
            routeName.SetValueWithoutNotify(route.Name);
            Label("paths-status", auto ? T("采用推荐可保留所有路线。自行选路会从一条路线和一个编队开始。",
                    "Keep all suggested paths or trace a first route with one group.")
                : T($"共 {plan.Waves.Count} 波，{uses} 个编队使用选中路线。", $"Waves  {plan.Waves.Count}   ·   Groups on route  {uses}"));
            if (route.IsAir) ShowFlightDetail(plan, route);
            Label("plan-active", $"{routeIndex + 1:00}   {RouteLabel(route)}");
            root.Q("plan-active").style.color = RouteTint(plan, routeIndex);
            Label("plan-info", TravelInfo(route.Length, d.TravelTicks));
        }
    }
}
