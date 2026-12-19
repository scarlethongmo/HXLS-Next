using System;
using Hxls.Content;
using UnityEngine.UIElements;
using static Hxls.Player.PlayerText;
using static Hxls.Player.StudioArt;

namespace Hxls.Player
{
    internal sealed partial class StageStudio
    {
        private void BindFlightTools()
        {
            ButtonAction("path-flight", T("+ 空中路线", "+ Air route"), () => StartTrace(-1, true));
            ButtonAction("air-straight", T("改为直飞", "Straighten"), () =>
            {
                var route = Editor.Current.Plan.Routes[routeIndex];
                PlanEdit(Editor.ReplaceAirRoute(routeIndex, route.Name, route.Nodes[0], Array.Empty<MapPosition>()));
            });
            ButtonAction("air-assign", "", FlightGroups);
            canvas.FlightEdited = (route, path) => PlanEdit(
                Editor.ReplaceAirRoute(routeIndex, route.Name, route.Nodes[0], path.Controls));
        }

        // Show an existing group if one is assigned. Otherwise the button says
        // exactly which wave will receive a new group. A full plan stays intact.
        private (int wave, int group, string label) FlightTarget(RoadPlan plan)
        {
            var waves = plan.Waves;
            var uses = DraftDiagnostics.RouteUses(Editor.Current, plan.Routes[routeIndex].Id);
            if (uses.Count > 1) return (-1, -1, T("引用编队", "Groups"));
            if (uses.Count == 1)
            {
                var use = uses[0];
                return (use.WaveIndex, use.GroupIndex, T($"查看第 {use.WaveIndex + 1} 波", $"View wave {use.WaveIndex + 1}"));
            }
            for (int offset = 0; offset < waves.Count; offset++)
            {
                int w = (waveIndex + offset) % waves.Count;
                if (waves[w].Groups.Count < RoadNetwork.MaxGroups)
                    return (w, -1, T($"+ 加入第 {w + 1} 波", $"+ To wave {w + 1}"));
            }
            return waves.Count < RoadPlan.MaxWaves
                ? (waves.Count, -1, T("+ 新增波次", "+ New wave"))
                : (waveIndex, groupIndex, T("去波次换路", "Assign in Waves"));
        }

        private void FlightGroups()
        {
            var plan = Editor.Current.Plan;
            var target = FlightTarget(plan);
            if (target.wave < 0) { ShowUses(); return; }
            var result = PlanIssue.None;
            if (target.wave == plan.Waves.Count) result = Editor.AddWave(routeIndex);
            else if (target.group < 0) result = Editor.AddGroup(target.wave, routeIndex);
            if (result != PlanIssue.None) { PlanEdit(result); return; }
            waveIndex = target.wave;
            groupIndex = target.group < 0 ? CurrentWave.Groups.Count - 1 : target.group;
            PlanPage(true);
        }

        private void ShowFlightDetail(RoadPlan plan, RoadRoute route)
        {
            int n = route.Air.Controls.Count;
            string shape = n == 0 ? T("直飞", "Straight") :
                T($"弧线  ·  {n} 个控制点", n == 1 ? "Curve  ·  1 handle" : $"Curve  ·  {n} handles");
            Label("air-shape", shape);
            Label("air-note", T("飞越地面阻挡，只有远程攻击能命中。", "Flies over blockers. Only ranged attacks can hit."));
            root.Q("air-straight").SetEnabled(n != 0);
            root.Q<Button>("air-assign").text = FlightTarget(plan).label;
        }

        private void ShowFlightTrace(StageDraft d)
        {
            var path = canvas.FlightTrace;
            int n = path?.Controls.Count ?? 0;
            Label("paths-count", T($"控制点  {n} / {AirPath.MaxControls}", $"Handles  {n} / {AirPath.MaxControls}"));
            Label("plan-active", path == null ? T("选择起飞入口", "Choose an entry")
                : n == 0 ? T("直飞核心", "Direct flight") : T("弧线飞行", "Curved flight"));
            root.Q("plan-active").style.color = FlightBlue;
            Label("plan-info", path == null ? "" : TravelInfo(path.Length, d.TravelTicks));
            Label("paths-status", path == null
                ? T("点亮起的入口，航线会自动连到核心。可以直接飞过道路和部署点。",
                    "Choose an entry. The flight leads straight to the core and can cross roads and sites.")
                : T("点地图加控制点，拖动金色圆环调整弧度。点其他入口可更换起点。右键退一步。",
                    "Click to add handles. Drag a gold ring to bend the flight. Click an entry to switch. Right-click to step back."));
        }

        private static string TravelInfo(int length, int travelTicks)
        {
            string time = Seconds(RoadRoute.TravelTime(length, travelTicks));
            return T($"{length / (float)MapPosition.Scale:0.##} 格   ·   无干扰约 {time}", $"{length / (float)MapPosition.Scale:0.##} tiles   ·   ~{time} unblocked");
        }
    }
}
