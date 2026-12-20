using System;
using Hxls.Content;
using UnityEngine;
using UnityEngine.UIElements;
using static Hxls.Player.PlayerText;
using static Hxls.Player.StudioArt;

namespace Hxls.Player
{
    internal sealed partial class StageStudio
    {
        private readonly Button[] siteRows = new Button[RoadNetwork.MaxSites];
        private readonly bool[] groundIcons = new bool[RoadNetwork.MaxSites];

        private void BindSiteTools()
        {
            void ToolButton(string id, string text, SiteTool tool) =>
                Bind(id, text, () => { canvas.ChoosePlacement(tool); OnPaint(RouteIssue.None); });

            ButtonAction("edit-roads", T("路网", "Roads"), () => SitePage(false));
            ButtonAction("edit-sites", T("部署点", "Sites"), () => SitePage(true));
            ToolButton("site-select", T("选择", "Select"), SiteTool.Select);
            ToolButton("site-ground", T("地面位", "Ground"), SiteTool.Ground);
            ToolButton("site-platform", T("高台", "Platform"), SiteTool.Platform);
            ButtonAction("site-keep", T("采用推荐", "Use layout"), () => OnPaint(Editor.StartManualSites(true)));
            ButtonAction("site-empty", T("自行布设", "Start empty"), () => OnPaint(Editor.StartManualSites(false)));
            ButtonAction("site-auto", T("恢复自动推荐", "Restore automatic layout"), () =>
            {
                Editor.UseAutomaticSites();
                canvas.SelectSite(-1);
                OnPaint(RouteIssue.None);
            });
            ButtonAction("site-delete", T("移除", "Remove"), DeleteSite);
            Label("site-auto-title", T("自动推荐", "Auto"));
            var list = root.Q("site-list");
            for (int i = 0; i < siteRows.Length; i++)
            {
                int index = i;
                var row = siteRows[i] = new Button(() =>
                {
                    canvas.Finish();
                    canvas.SelectSite(index);
                    OnPaint(RouteIssue.None);
                    root.Q<ScrollView>("inspector").scrollOffset = Vector2.zero;
                }) { name = "site-row-" + i };
                var icon = new VisualElement { pickingMode = PickingMode.Ignore };
                icon.AddToClassList("glyph");
                icon.AddToClassList("with-text");
                icon.generateVisualContent += ctx => Post(ctx.painter2D, new Vector2(11, 11), 9, groundIcons[index]);
                row.Add(icon);
                var name = new Label { pickingMode = PickingMode.Ignore };
                name.AddToClassList("spacer");
                row.Add(name);
                var value = new Label { pickingMode = PickingMode.Ignore };
                value.AddToClassList("number");
                row.Add(value);
                list.Add(row);
            }
        }

        private void SitePage(bool enabled)
        {
            if (!canvas.EditingPlan && canvas.EditingSites == enabled) return;
            lanes.Cancel();
            canvas.SetPlanMode(false);
            canvas.SetSiteMode(enabled);
            root.Q<ScrollView>("inspector").scrollOffset = Vector2.zero;
            OnPaint(RouteIssue.None);
        }

        private void DeleteSite()
        {
            int index = canvas.SelectedSite;
            if (index < 0) return;
            canvas.Finish();
            var issue = Editor.RemoveSite(index);
            if (issue == RouteIssue.None) canvas.SelectSite(-1);
            OnPaint(issue);
        }

        private static string MissingSites() => T("请在「部署点」放置至少一个地面位或高台。",
            "Add a ground site or platform in Sites.");

        private static string SiteName(int index, bool ground) => ground
            ? T($"地面位  {index + 1}", $"Ground  {index + 1}")
            : T($"高台  {index + 1}", $"Platform  {index + 1}");

        private static string Location(StageDraft draft, DeploymentSite site)
        {
            var points = draft.Network?.Points ?? draft.Sketch.Points;
            var roads = draft.Network?.Roads ?? draft.Sketch.Roads;
            if (site.OnRoad)
            {
                float progress = site.Along * 100f / DeploymentSite.AlongScale;
                var road = roads[site.Road];
                return T($"路段 {road.Id}  ·  进度 {progress:0.##}%\n沿相连道路拖动，路形保持不变。",
                    $"Road {road.Id}  ·  {progress:0.##}%\nDrag along connected roads.");
            }
            if (site.Kind == SiteKind.Ground)
                return T($"路点 {points[site.Point].Id}\n拖向任意相连的路段。",
                    $"Node {points[site.Point].Id}\nDrag onto a connected road.");
            return T("路旁独立位置，离道路至少 0.75 格。", "Off-road position. Leave 0.75 tiles from roads.");
        }

        private void RefreshSites()
        {
            bool editing = canvas.EditingSites;
            root.EnableInClassList("site-mode", editing);
            root.Q("edit-roads").EnableInClassList("selected", !editing && !canvas.EditingPlan);
            root.Q("edit-sites").EnableInClassList("selected", editing);
            if (!editing) return;

            var d = Editor.Current;
            bool auto = d.Sketch?.AutomaticSites == true;
            var sites = auto && d.Sketch.Preview != null ? d.Sketch.Preview.Sites : d.Sites;
            int selected = canvas.SelectedSite;
            if (auto && canvas.PlacementTool != SiteTool.Select) canvas.SelectSite(-1);
            void Show(string name, bool enabled) => root.Q(name).style.display = enabled ? DisplayStyle.Flex : DisplayStyle.None;
            void Active(string name, bool enabled) => root.Q(name).EnableInClassList("selected", enabled);
            Active("snap", canvas.Snap);
            Active("site-select", canvas.PlacementTool == SiteTool.Select);
            Active("site-ground", canvas.PlacementTool == SiteTool.Ground);
            Active("site-platform", canvas.PlacementTool == SiteTool.Platform);
            Show("site-auto-title", auto);
            Show("site-select", !auto);
            Show("site-ground", !auto);
            Show("site-platform", !auto);
            Show("site-start", auto);
            Show("site-auto", !auto && d.Sketch != null);
            Show("site-detail", selected >= 0);
            root.Q("site-keep").SetEnabled(auto && d.Sketch.Preview != null);
            Label("sites-heading", auto ? T("自动推荐", "Suggested sites") : T("部署点", "Sites"));
            Label("site-count", $"{sites.Count} / {RoadNetwork.MaxSites}");
            root.Q("site-status").EnableInClassList("error", !d.IsPlayable);
            Label("site-status", !auto && sites.Count == 0 ? ProblemText.Advice(DraftProblemCode.NoSite)
                : d.Sketch != null && d.Sketch.Preview == null ? SketchStatus(d.Sketch)
                : auto && d.Tutorial != null ? T("先采用推荐，再到教学中指定高台与地面位。", "Use layout first, then select both sites in Tutorial.")
                : !d.IsPlayable ? ProblemText.First(d)
                : auto ? T("站位随道路自动调整。采用推荐后可逐个移动。",
                    "Suggestions follow your roads. Use this layout to edit each site.")
                : T("地编设位置，试玩时选单位。", "Choose units during playtest."));

            for (int i = 0; i < siteRows.Length; i++)
            {
                var row = siteRows[i];
                row.style.display = i < sites.Count ? DisplayStyle.Flex : DisplayStyle.None;
                if (i >= sites.Count) continue;
                var site = sites[i];
                bool ground = site.Kind == SiteKind.Ground;
                groundIcons[i] = ground;
                row[0].MarkDirtyRepaint();
                ((Label)row[1]).text = SiteName(i, ground);
                var pos = auto ? d.Sketch.Preview.SitePosition(i) : d.SitePosition(i);
                ((Label)row[2]).text = $"{pos.X / 100f:0.##}, {pos.Y / 100f:0.##}";
                row.SetEnabled(!auto);
                row.EnableInClassList("selected", i == selected);
            }
            if (selected < 0) return;
            var current = sites[selected];
            bool isGround = current.Kind == SiteKind.Ground;
            Label("site-name", SiteName(selected, isGround));
            Label("site-location", Location(d, current));
        }

        private void SiteGuide()
        {
            if (Editor.Current.Sketch?.AutomaticSites == true)
            {
                Hint(T("选择「采用推荐」保留当前站位，或「自行布设」从空白开始。", "Use the suggested sites or start empty."));
                return;
            }
            Hint(canvas.PlacementTool switch
            {
                SiteTool.Ground => T("点击道路放置地面位。沿路线拖动地面位，右键取消放置。",
                    "Click a road to place a ground site. Drag along the road to slide it. Right-click to cancel."),
                SiteTool.Platform => T("在路旁放置高台，离道路至少 0.75 格，距入口、核心和其他部署点至少 1 格。",
                    "Leave 0.75 tiles from roads and 1 tile from entries, the core and sites."),
                _ => T("地面位沿路滑动，高台可自由拖动。试玩时选择单位。",
                    "Ground sites slide along roads. Move platforms freely. Choose units in playtest.")
            });
        }
    }
}
