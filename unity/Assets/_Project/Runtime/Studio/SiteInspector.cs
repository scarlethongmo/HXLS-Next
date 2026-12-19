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
        private NumberControl hold, range;
        private readonly Button[] siteRows = new Button[RoadNetwork.MaxSites];
        private readonly bool[] gateIcons = new bool[RoadNetwork.MaxSites];

        private void BindSiteTools()
        {
            void ButtonAction(string id, string text, Action action)
            {
                var button = root.Q<Button>(id);
                button.text = text;
                button.clicked += () => { canvas.Finish(); action(); };
            }
            void ToolButton(string id, string text, SiteTool tool) =>
                Bind(id, text, () => { canvas.ChoosePlacement(tool); OnPaint(RouteIssue.None); });

            ButtonAction("edit-roads", T("路网", "Roads"), () => SitePage(false));
            ButtonAction("edit-sites", T("部署点", "Sites"), () => SitePage(true));
            ToolButton("site-select", T("选择", "Select"), SiteTool.Select);
            ToolButton("site-block", T("阻挡位", "Gate"), SiteTool.Block);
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
            Label("site-auto-title", T("自动推荐预览", "Suggested layout"));
            var detail = root.Q("site-value");
            hold = new NumberControl(detail, "hold", T("阻挡时长 (帧)", "Hold (ticks)"), 1, DeploymentSite.MaxHold,
                () => ChangeSiteValue(SiteKind.Block, hold.Value));
            range = new NumberControl(detail, "range", T("射程 (格)", "Range (tiles)"),
                DeploymentSite.MinRange, DeploymentSite.MaxRange,
                () => ChangeSiteValue(SiteKind.Platform, range.Value), scale: MapPosition.Scale, step: 10);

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
                icon.generateVisualContent += ctx => Post(ctx.painter2D, new Vector2(11, 11), 9, gateIcons[index]);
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
            if (canvas.EditingSites == enabled) return;
            canvas.SetSiteMode(enabled);
            root.Q<ScrollView>("inspector").scrollOffset = Vector2.zero;
            OnPaint(RouteIssue.None);
        }

        private void ChangeSiteValue(SiteKind kind, int value)
        {
            int index = canvas.SelectedSite;
            if (index < 0 || Editor.Current.Sites[index].Kind != kind) return;
            OnPaint(Editor.SetSiteValue(index, value));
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

        private static string MissingSites() => T("请在「部署点」放置至少一个阻挡位或高台，即可试玩。",
            "Add a gate or platform in Sites to playtest.");

        private static string SiteName(int index, bool block) => block
            ? T($"阻挡位  {index + 1}", $"Gate  {index + 1}")
            : T($"高台  {index + 1}", $"Platform  {index + 1}");

        private static string Coverage(StageDraft draft, DeploymentSite selected)
        {
            var points = draft.Network?.Points ?? draft.Sketch.Points;
            var roads = draft.Network?.Roads ?? draft.Sketch.Roads;
            var pos = selected.Position(points, roads);
            int total = 0, covered = 0;
            bool gate = selected.Kind == SiteKind.Block;
            foreach (var other in draft.Sites)
            {
                if (selected.Kind == other.Kind) continue;
                total++;
                int radius = gate ? other.Range : selected.Range;
                if (pos.DistanceSquared(other.Position(points, roads)) <= radius * radius) covered++;
            }
            if (gate)
            {
                float fraction = selected.Along * 100f / DeploymentSite.AlongScale;
                string location = selected.OnRoad
                    ? T($"路段进度  {fraction:0.##}%", $"Along segment  {fraction:0.##}%")
                    : T("位于路点", "At a waypoint");
                return T($"{location}  ·  可沿路拖动\n有 {covered} / {total} 座高台能打到这里。",
                    $"{location}\nPlatforms in range · {covered}/{total}");
            }
            return T($"圆形射程覆盖 {covered} / {total} 个阻挡位，圆周上的目标也能被击中。",
                $"Gates in range · {covered}/{total}\nIncludes targets on the circle.");
        }

        private void RefreshSites()
        {
            bool editing = canvas.EditingSites;
            root.EnableInClassList("site-mode", editing);
            root.Q("edit-roads").EnableInClassList("selected", !editing);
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
            Active("ranges", canvas.Ranges);
            Active("site-select", canvas.PlacementTool == SiteTool.Select);
            Active("site-block", canvas.PlacementTool == SiteTool.Block);
            Active("site-platform", canvas.PlacementTool == SiteTool.Platform);
            Show("site-auto-title", auto);
            Show("site-select", !auto);
            Show("site-block", !auto);
            Show("site-platform", !auto);
            Show("site-start", auto);
            Show("site-auto", !auto && d.Sketch != null);
            Show("site-detail", selected >= 0);
            root.Q("site-keep").SetEnabled(d.IsPlayable);
            Label("sites-heading", auto ? T("自动推荐", "Suggested sites") : T("部署点", "Sites"));
            Label("site-count", $"{sites.Count} / {RoadNetwork.MaxSites}");
            root.Q("site-status").EnableInClassList("error", !d.IsPlayable);
            Label("site-status", !d.IsPlayable ? (d.Sketch != null ? SketchStatus(d.Sketch) : MissingSites())
                : auto ? T("站位会随路网自动调整。采用推荐后，就能逐个修改位置和参数。",
                    "Suggestions follow your roads. Use this layout to edit each site.")
                : T("选择地图或列表中的部署点来调整参数。", "Select a marker or a row to edit a site."));

            for (int i = 0; i < siteRows.Length; i++)
            {
                var row = siteRows[i];
                row.style.display = i < sites.Count ? DisplayStyle.Flex : DisplayStyle.None;
                if (i >= sites.Count) continue;
                var site = sites[i];
                bool block = site.Kind == SiteKind.Block;
                gateIcons[i] = block;
                row[0].MarkDirtyRepaint();
                ((Label)row[1]).text = SiteName(i, block);
                float tiles = (float)site.Range / MapPosition.Scale;
                ((Label)row[2]).text = block ? T($"{site.HoldTicks} 帧", $"{site.HoldTicks} ticks")
                    : T($"{tiles:0.00} 格", $"{tiles:0.00} tiles");
                row.SetEnabled(!auto);
                row.EnableInClassList("selected", i == selected);
            }
            if (selected < 0) return;
            var current = sites[selected];
            bool gate = current.Kind == SiteKind.Block;
            Label("site-name", SiteName(selected, gate));
            Show("hold-row", gate);
            Show("range-row", !gate);
            if (gate) hold.Set(current.HoldTicks, Seconds(current.HoldTicks));
            else range.Set(current.Range);
            Label("site-effect", Coverage(d, current));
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
                SiteTool.Block => T("点击道路放置阻挡位。拖动盾牌沿路滑动，右键取消放置。",
                    "Click a road to place a gate. Drag along the road to slide it. Right-click to cancel."),
                SiteTool.Platform => T("在路旁放置高台，离道路至少 0.75 格，距入口、核心和其他部署点至少 1 格。",
                    "Leave 0.75 tiles from roads and 1 tile from entries, the core and sites."),
                _ => T("阻挡位沿路滑动，高台可自由拖动。点击部署点调整参数。",
                    "Gates slide along roads. Drag platforms freely. Click a site to edit it.")
            });
        }
    }
}
