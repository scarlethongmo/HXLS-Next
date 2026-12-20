using System;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using Hxls.Content;
using static Hxls.Player.PlayerText;

namespace Hxls.Player
{
    public sealed partial class StageStudio
    {
        private readonly VisualElement root;
        private readonly StageDraft[] samples;
        private readonly DraftLibrary library;
        private readonly MapCatalog catalog;
        private readonly Action<Stage> trial;
        private readonly StudioDialogs dialogs;
        private readonly TextField title;
        private readonly NumberControl count, gap, speed, health, delay;
        private readonly Label hint;
        private readonly RouteCanvas canvas;
        private DraftFile file;
        private StageDraft initial;
        private bool erasing;

        public bool Visible { get; private set; }
        // Keep the return page while the studio itself is hidden during a trial.
        public bool InCatalog { get; private set; }
        public StudioDocument Document { get; private set; }
        internal DraftEditor Editor => Document?.Editor;
        public Vector2 PanelPoint(int cell) => canvas.PanelPoint(cell);
        public Vector2 PanelPoint(MapPosition at) => canvas.PanelPoint(at);

        public StageStudio(VisualElement root, StageDraft sample, StageDraft twinwake,
            StageDraft prism, DraftLibrary library, Action exit, Action<Stage> trial, params StageDraft[] moreExamples)
        {
            this.root = root;
            samples = new[] { sample, twinwake };
            this.library = library;
            this.trial = trial;
            dialogs = new StudioDialogs(root, library);
            hint = root.Q<Label>("hint");
            canvas = new RouteCanvas(root.Q("map"), OnPaint);
            // Only the central map legend reflows. Its outer height stays constant.
            var frame = root.Q("canvas-frame");
            frame.RegisterCallback<GeometryChangedEvent>(e =>
                frame.EnableInClassList("stacked", e.newRect.width < 700));
            title = root.Q<TextField>("map-title");
            title.maxLength = StageDraft.MaxTitle;
            title.isDelayed = true;
            title.RegisterValueChangedCallback(_ => Settings());
            var values = root.Q("settings");
            count = new NumberControl(values, "count", T("目标数量", "Units"), 1, StageDraft.MaxWave, Settings);
            gap = new NumberControl(values, "gap", T("出发间隔 (帧)", "Gap (ticks)"), 1, StageDraft.MaxInterval, Settings);
            delay = new NumberControl(values, "delay", T("编队延迟 (帧)", "Delay (ticks)"), 0, RoadNetwork.MaxDelay, Settings);
            root.Q("delay-row").AddToClassList("network-only");
            speed = new NumberControl(values, "speed", T("每格耗时 (帧)", "Tile time (ticks)"), 1, StageDraft.MaxTravel, Settings);
            health = new NumberControl(values, "health", T("核心生命", "Core health"), 1, StageDraft.MaxHealth, Settings);

            Label("heading", T("关卡工坊", "Studio"));
            Label("properties", T("关卡名称", "Stage name"));
            Label("wave-heading", T("波次设置", "Wave settings"));
            Label("clock", T($"{UnitStats.TicksPerSecond} 帧 = 1 秒", $"{UnitStats.TicksPerSecond} ticks = 1 s"));
            Label("timing-label", T("波次时间轴", "WAVE TIMELINE"));
            Label("travel-label", T("无阻挡首次抵达", "First arrival"));
            Label("spawn-label", T("最后一个出发", "Last spawn"));
            Label("inlet", T("入口", "Entry"));
            Label("core", T("核心", "Core"));
            Label("shortcut", T("Ctrl + S  保存     /     F5  试玩", "Ctrl + S  Save     /     F5  Playtest"));
            root.Q("logo").generateVisualContent += c => StudioArt.Logo(c.painter2D);
            root.Q("inlet-symbol").generateVisualContent += c => StudioArt.Marker(c.painter2D, new Vector2(11,11), 9, true);
            root.Q("core-symbol").generateVisualContent += c => StudioArt.Marker(c.painter2D, new Vector2(11,11), 10, false);
            root.Q("timing-graph").generateVisualContent += Timeline;

            Bind("exit", T("返回", "Back"), Leave);
            Bind("new", T("新建", "New"), () => dialogs.NewMap(NewMap));
            Bind("open", T("草稿箱", "Drafts"), () => dialogs.Library(samples, OpenSample, OpenFile));
            Bind("twinwake", T("双汐汇流", "Twinwake"), () => OpenSample(twinwake));
            BindNetworkTools();
            BindSketchTools();
            BindSiteTools();
            BindPlanTools();
            BindInspection();
            ButtonAction("stage-rules", "", () =>
            {
                lanes.Cancel();
                dialogs.EditRules(Editor, RefreshConfiguration);
            });
            ButtonAction("stage-tutorial", "", () =>
            {
                lanes.Cancel();
                ConfigureTutorial();
            });
            ButtonAction("stage-triggers", "", ConfigureTriggers);
            Bind("save", T("保存", "Save"), () => Save());
            Bind("save-copy", T("另存为新草稿", "Save as new draft"), () => Save(true));
            Bind("test", T("试玩", "Playtest"), Play);
            Bind("draw", T("绘制", "Draw"), () => Tool(false));
            Bind("erase", T("截断", "Trim"), () => Tool(true));
            Bind("undo", T("撤销", "Undo"), () => Edit(Editor.Undo));
            Bind("redo", T("重做", "Redo"), () => Edit(Editor.Redo));
            Bind("clear", T("清空", "Clear"), () => Edit(Editor.ClearRoute));
            catalog = new MapCatalog(root.Q("catalog"), library, dialogs,
                new[] { prism, twinwake, sample }.Concat(moreExamples).ToArray(),
                NewMap, OpenSample, OpenFile, StartTrial, () => { Hide(); exit?.Invoke(); });
            Load(sample.CopyAs(DraftLibrary.NewId()), null);
            InCatalog = true;
        }

        private void Label(string name, string text) => root.Q<Label>(name).text = text;

        private void Bind(string name, string caption, Action run)
        {
            var b = root.Q<Button>(name);
            bool small = b.ClassListContains("icon-btn");
            StudioArt.ButtonIcon(b, name, small ? "" : caption);
            if (small)
            {
                b.RegisterCallback<PointerEnterEvent>(_ => Hint(caption));
                b.RegisterCallback<PointerLeaveEvent>(_ => Guide());
            }
            b.clicked += () => { canvas.Finish(); run(); };
        }

        public void Show()
        {
            Visible = true;
            root.style.display = DisplayStyle.Flex;
            if (InCatalog) { ShowCatalog(); return; }
            Refresh();
            Guide();
            root.Q("map").Focus();
        }

        private void ShowCatalog()
        {
            InCatalog = true;
            root.Q("workspace").style.display = DisplayStyle.None;
            catalog.Show();
        }

        internal void LoadCatalogBatch() => catalog.LoadBatch();

        private void Hide()
        {
            catalog.Hide();
            Visible = false;
            root.style.display = DisplayStyle.None;
        }

        private void Leave() => Guard(() =>
        {
            if (Editor.Dirty) Load(initial, file);
            ShowCatalog();
        });

        // Closing the game from either the editor or a trial protects the same session.
        public bool CanQuit(Action returnToStudio, Action finishQuit)
        {
            if (InCatalog) return true;
            if (canvas.Tracing) CancelTrace();
            if (Visible && !dialogs.Visible) CommitFields();
            if (!Editor.Dirty) return true;
            if (!Visible) returnToStudio();
            Guard(finishQuit);
            return false;
        }

        private void Guard(Action replace)
        {
            if (!Editor.Dirty) { replace(); return; }
            dialogs.ConfirmChanges(replace, () => { if (Save()) replace(); });
        }

        private void Load(StageDraft draft, DraftFile saved)
        {
            catalog.Hide();
            InCatalog = false;
            root.Q("workspace").style.display = DisplayStyle.Flex;
            initial = draft;
            file = saved;
            waveIndex = groupIndex = routeIndex = 0;
            wavePage = false;
            root.EnableInClassList("network", draft.Network != null);
            root.EnableInClassList("sketch", draft.Sketch != null);
            Document = new StudioDocument(draft);
            lanes.Cancel();
            canvas.Bind(Editor);
            root.Q<ScrollView>("inspector").scrollOffset = Vector2.zero;
            Tool(false);
        }

        private void NewMap(int width, int height, bool roads) => Guard(() =>
        {
            string id = DraftLibrary.NewId();
            string name = T("我的地图", "My map");
            var draft = roads ? StageDraft.BlankRoads(id, name, width, height)
                : new StageDraft(id, name, width, height);
            Load(draft.WithCatalog(library.Packs.Catalog), null);
        });

        private void OpenSample(StageDraft sample) => Guard(() =>
            Load(sample.CopyAs(DraftLibrary.NewId()), null));

        private void OpenFile(string name) => Guard(() =>
        {
            if (!dialogs.TryOpen(name, out var opened, out var error))
            {
                if (InCatalog) ShowCatalog();
                dialogs.OpenProblem(error);
                return;
            }
            if (!InCatalog) catalog.SelectFile(name);
            if (opened.Owned) Load(opened.Draft, opened);
            else Load(opened.Draft.CopyAs(DraftLibrary.NewId()), null);
        });

        private bool Save(bool copy = false)
        {
            if (canvas.Tracing) { PlanGuide(); return false; }
            try
            {
                var draft = Editor.Current;
                bool upgrading = !copy && file?.LegacySites == true;
                var saved = copy
                    ? library.Save(draft.CopyAs(DraftLibrary.NewId()), null)
                    : library.Save(draft, file);
                bool filed = catalog.FileSaved(saved.Name, copy || file == null);
                if (copy) Load(saved.Draft, saved);
                else
                {
                    initial = draft;
                    file = saved;
                    Editor.MarkSaved();
                    Refresh();
                }
                if (!filed)
                {
                    Hint(T("地图已保存，目录已变化，请刷新后检查归属。", "Map saved. Refresh to check its folder."), true);
                    return true;
                }
                Hint(copy ? T("已另存并打开副本。", "Saved and opened a copy.")
                    : upgrading ? T("已升级为纯点位地图，原文件已在草稿目录备份。", "Sites upgraded. Original backed up in Drafts.")
                    : T("已保存到草稿箱。", "Saved to drafts."), success: true);
                return true;
            }
            catch (Exception e) when (StudioDialogs.FileError(e))
            {
                dialogs.SaveProblem(e is DraftConflictException, copy ? null : () => Save(true));
                return false;
            }
        }

        private void Play()
        {
            if (canvas.Tracing) { Guide(); return; }
            if (!Editor.Current.IsPlayable) { Hint(ProblemText.First(Editor.Current), true); return; }
            StartTrial(new Stage(Editor.Current));
        }

        private void StartTrial(Stage stage)
        {
            Hide();
            trial(stage);
        }

        private void Settings()
        {
            string text = title.value.Trim();
            if (text.Length == 0) text = Editor.Current.Title;
            if (Editor.Current.Sketch != null)
                Edit(() => Editor.SketchSettings(text, speed.Value, health.Value));
            else if (Editor.Current.IsGrid)
                Edit(() => Editor.Settings(text, count.Value, gap.Value, speed.Value, health.Value));
            else
                Edit(() => Editor.GroupSettings(text, waveIndex, groupIndex,
                    CurrentGroup.CountForRows(count.Value), gap.Value, delay.Value,
                    speed.Value, health.Value));
        }

        private void Edit(Action action)
        {
            var before = Editor.Current;
            action();
            FollowHistory(before.Plan, Editor.Current.Plan);
            if (before.Sketch != Editor.Current.Sketch) canvas.EndLink();
            Tool(erasing);
        }

        private void Tool(bool erase)
        {
            erasing = erase;
            canvas.SetEraser(erase);
            root.Q("draw").EnableInClassList("selected", !erase);
            root.Q("erase").EnableInClassList("selected", erase);
            Refresh();
            Guide();
        }

        private void OnPaint(RouteIssue issue)
        {
            Refresh();
            if (issue == RouteIssue.None) { Guide(); return; }
            Hint(issue switch
            {
                RouteIssue.RoadInUse => T("手动路线经过这里，请先在「编排」里重选走法或恢复自动编排。",
                    "A planned route uses this. Redraw it in Plan or restore the automatic plan first."),
                RouteIssue.GroundAnchor => T("地面位需放在道路中段，不能占用入口、核心或断头路。",
                    "Place a ground site on a through road, away from entrances, the core and dead ends."),
                RouteIssue.PlatformLinked => T("高台是独立部署点，不能连接道路或用作入口、核心。",
                    "A platform cannot be a waypoint, entrance or core."),
                RouteIssue.SiteLimit => T("最多布设 8 个部署点。请先移除一个。", "Remove a site before adding another. Limit 8."),
                RouteIssue.SiteOccupied => T("这里已经有部署点了。", "This point already has a site."),
                RouteIssue.Clearance => T("高台与道路的净空不足，请至少留出 0.75 格。", "Leave at least 0.75 tiles between platforms and roads."),
                RouteIssue.MarkerSpacing => T("部署点与入口、核心和其他部署点至少相距 1 格。", "Keep sites one tile from entries, the core and each other."),
                RouteIssue.Overlap => T("点之间至少留半格，入口和核心之间至少留一格。", "Leave half a tile between points, one tile between entrances and the core."),
                RouteIssue.Direction => T("道路不能通向入口，也不能从核心出发。", "Roads cannot lead into an entrance or out of the core."),
                RouteIssue.HasCore => T("已有一个核心。用移动工具拖动它，或先取消原标记。", "Use Move to drag the core, or unmark it first."),
                RouteIssue.Repeated when Editor.Current.Sketch != null =>
                    T("这条路已经接通。请换一个路点。", "Already connected. Choose a different point."),
                RouteIssue.NoSpace when Editor.Current.Sketch != null =>
                    T("最多 8 个入口、48 个路点和 48 段道路。", "Up to 8 entrances, 48 points and 48 roads."),
                RouteIssue.Outside => T("请在地图边界内放置。", "Keep the point inside the map."),
                RouteIssue.Protected => T("只能删除普通拐点。入口、核心、高台和路口会保留。", "Only ordinary bends can be removed. Junctions and platforms are protected."),
                RouteIssue.NoSpace when Editor.Current.Network != null => T("已达到路点或路段数量上限。", "Waypoint or road limit reached."),
                RouteIssue.NoSpace => T("还要留两个空位部署信标。", "Leave at least two tiles for beacons."),
                RouteIssue.Repeated => T("不能重复经过同一格。右键可从这里截断。", "Tile already used. Right-click it to trim the route."),
                _ => T("请选择与路线末端共边的格子。", "Choose a tile touching the last tile along an edge.")
            }, true);
        }

        private void Hint(string text, bool error = false, bool success = false)
        {
            hint.text = text;
            hint.EnableInClassList("error", error);
            hint.EnableInClassList("success", success);
        }

        private void Guide()
        {
            if (canvas.EditingPlan) { PlanGuide(); return; }
            if (canvas.EditingSites) { SiteGuide(); return; }
            if (Editor.Current.Sketch != null) { SketchGuide(); return; }
            if (Editor.Current.Network != null && !Editor.Current.IsPlayable) { Hint(ProblemText.First(Editor.Current), true); return; }
            if (Editor.Current.Network != null)
            {
                Hint(T("拖动路点调整路线，双击加拐点，右键删拐点。切到「部署点」调整站位。",
                    "Drag points. Double-click to add a bend, right-click to remove. Move ground sites in Sites."));
                return;
            }
            int length = Editor.Current.Route.Count;
            if (erasing)
                Hint(T("点击路线上的格子，移除它和后面的路径。", "Select a route tile to remove it and everything after it."));
            else if (length == 0)
                Hint(T("点击入口位置，按住拖动绘制路线。至少连接两格就能试玩。", "Click to place the entrance. Drag across at least two tiles to playtest."));
            else if (length == 1)
                Hint(T("再选一个相邻的格子作为核心。", "Choose a neighbouring tile for the core."));
            else if (length == Editor.Current.Width * Editor.Current.Height - 2)
                Hint(T("已留出两个部署位，路线达到上限。右键可截断。", "Two build sites reserved. Right-click to trim the route."));
            else
                Hint(T("点击 + 延伸路线，或从末端拖动绘制。右键截断路线。", "Click + or drag from the core to extend the route. Right-click to trim."));
        }

        private static string Seconds(int ticks) => $"{ticks / (float)UnitStats.TicksPerSecond:0.##} s";

        private void RefreshConfiguration()
        {
            Refresh();
            Guide();
        }

        private void Refresh()
        {
            var d = Editor.Current;
            ClampPlanSelection(d.Plan);
            RefreshInspection(d);
            canvas.Refresh();
            title.SetValueWithoutNotify(d.Title);
            var rules = root.Q<Button>("stage-rules");
            rules.style.display = d.IsGrid ? DisplayStyle.None : DisplayStyle.Flex;
            rules.SetEnabled(!d.IsGrid && !canvas.Tracing);
            root.Q("stage-guidance").style.display = rules.style.display;
            var tutorial = root.Q<Button>("stage-tutorial");
            tutorial.style.display = rules.style.display;
            tutorial.SetEnabled(!d.IsGrid && !canvas.Tracing);
            bool needsRepair = d.Tutorial != null && ProblemText.NeedsTutorialRepair(d);
            tutorial.text = (d.Tutorial == null ? T("教学 · 未启用", "Tutorial · Off")
                : needsRepair ? T("教学待修", "Fix tutorial") : T("可选教学", "Tutorial · On")) + "  ›";
            tutorial.tooltip = T("基础防守教学", "Basic defense tutorial");
            tutorial.EnableInClassList("blocked", needsRepair);
            var triggers = root.Q<Button>("stage-triggers");
            triggers.style.display = rules.style.display;
            triggers.SetEnabled(!d.IsGrid && !canvas.Tracing);
            triggers.text = T($"触发器 · {d.Triggers.Count}  ›", $"Triggers · {d.Triggers.Count}  ›");
            triggers.tooltip = T("战斗触发器", "Battle triggers");
            triggers.EnableInClassList("blocked", ProblemText.NeedsTriggerRepair(d));
            int balance = d.Rules.InitialBalance, size = d.Rules.DefenderIds.Count;
            rules.text = T($"初始余额 {balance}   ·   守方名册 {size}   ›", $"Balance {balance}   ·   Roster {size}   ›");
            speed.Set(d.TravelTicks, Seconds(d.TravelTicks) + T(" / 格", " / tile"));
            Label("speed-caption", !d.IsGrid ? T("单位耗时 (帧)", "Travel (ticks)") : T("每格耗时 (帧)", "Tile time (ticks)"));
            Label("wave-heading", d.Sketch != null ? T("试玩设置", "Playtest") : T("波次设置", "Wave settings"));
            health.Set(d.Health);
            bool pending = Editor.Dirty || file == null;
            Label("saved", pending ? T("未保存", "Unsaved") : T("已保存", "Saved"));
            root.Q("saved").EnableInClassList("pending", pending);
            Label("dimensions", $"{d.Width} × {d.Height}");
            if (d.Sketch != null) RefreshSketch(d.Sketch);
            else if (d.Network != null) RefreshNetwork(d);
            else
            {
                Label("count-caption", T("目标数量", "Units"));
                Label("gap-caption", T("出发间隔 (帧)", "Gap (ticks)"));
                count.Set(d.WaveSize, maximum: StageDraft.MaxWave);
                gap.Set(d.SpawnInterval, Seconds(d.SpawnInterval) + T(" / 次", " / unit"));
                Label("timing-label", T("波次时间轴", "WAVE TIMELINE"));
                Label("length", T($"路线  {d.Route.Count} 格", $"Route  {d.Route.Count} tiles"));
                Label("travel-value", d.IsPlayable ? Seconds((d.Route.Count - 1) * d.TravelTicks) : "—");
                Label("spawn-value", Seconds((d.WaveSize - 1) * d.SpawnInterval));
            }
            RefreshSites();
            root.Q("timing-graph").MarkDirtyRepaint();
            RefreshPlan(d);
            root.Q("test").SetEnabled(d.IsPlayable && !canvas.Tracing);
            root.Q("undo").SetEnabled(Editor.CanUndo && !canvas.Tracing);
            root.Q("redo").SetEnabled(Editor.CanRedo && !canvas.Tracing);
            root.Q("clear").SetEnabled(d.Route.Count != 0);
        }

        private void Timeline(MeshGenerationContext c)
        {
            var d = Editor.Current;
            if (d.Sketch != null) return;
            var r = c.visualElement.contentRect;
            if (d.Network != null) { NetworkTimeline(c.painter2D, r, d); return; }
            float travel = Mathf.Max(0, d.Route.Count - 1) * d.TravelTicks;
            float last = (d.WaveSize - 1) * d.SpawnInterval;
            float scale = (r.width - 12) / Mathf.Max(1, travel + last);
            var pen = c.painter2D;
            var start = new Vector2(6, r.center.y);
            StudioArt.Line(pen, new Color32(51,78,98,255), 2, start, new Vector2(r.width-6, start.y));
            if (travel > 0)
            {
                var finish = start + Vector2.right * (travel * scale);
                StudioArt.Line(pen, StudioArt.Mint, 2, start, finish);
                StudioArt.Marker(pen, finish, 6, false);
            }
            for (int i = 0; i < d.WaveSize; i++)
            {
                var at = start + Vector2.right * (i * d.SpawnInterval * scale);
                StudioArt.Line(pen, StudioArt.Coral, 2, at-Vector2.up*6, at+Vector2.up*6);
            }
        }

        private void CommitFields()
        {
            root.Q("map").Focus();
            canvas.Finish();
        }

        public void Shortcuts(Keyboard keys)
        {
            if (keys == null) return;
            if (dialogs.Visible)
            {
                if (keys.escapeKey.wasPressedThisFrame) dialogs.Close();
                return;
            }
            if (InCatalog)
            {
                if (keys.escapeKey.wasPressedThisFrame) catalog.Escape();
                else if (keys.f5Key.wasPressedThisFrame) catalog.PreviewTrial();
                return;
            }
            var focus = root.panel.focusController.focusedElement as VisualElement;
            bool typing = focus?.GetFirstAncestorOfType<TextField>() != null ||
                focus?.GetFirstAncestorOfType<IntegerField>() != null ||
                focus is TextField || focus is IntegerField;
            if (keys.escapeKey.wasPressedThisFrame)
            {
                if (typing) CommitFields();
                else if (canvas.EndFlightDrag(false)) Guide();
                else if (canvas.Tracing) CancelTrace();
                else if (lanes.Cancel()) Guide();
                else if (canvas.EditingSites || canvas.EditingPlan) SitePage(false);
                else if (canvas.Linking) { canvas.EndLink(); Refresh(); Guide(); }
                else { canvas.Finish(); Leave(); }
            }
            else if (canvas.Tracing)
            {
                if (!typing && keys.ctrlKey.isPressed && keys.zKey.wasPressedThisFrame) canvas.StepBack();
            }
            else if (!typing && canvas.EditingSites && keys.deleteKey.wasPressedThisFrame) DeleteSite();
            else if (keys.f5Key.wasPressedThisFrame) { CommitFields(); Play(); }
            else if (keys.ctrlKey.isPressed)
            {
                if (keys.sKey.wasPressedThisFrame) { CommitFields(); Save(keys.shiftKey.isPressed); }
                else if (!typing && keys.zKey.wasPressedThisFrame)
                {
                    canvas.Finish();
                    if (keys.shiftKey.isPressed) Edit(Editor.Redo); else Edit(Editor.Undo);
                }
                else if (!typing && keys.yKey.wasPressedThisFrame) { canvas.Finish(); Edit(Editor.Redo); }
            }
        }
    }
}
