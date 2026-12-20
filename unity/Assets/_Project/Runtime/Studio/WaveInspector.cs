using Hxls.Content;
using UnityEngine;
using UnityEngine.UIElements;
using static Hxls.Player.PlayerText;
using static Hxls.Player.StudioArt;

namespace Hxls.Player
{
    internal sealed partial class StageStudio
    {
        private NumberControl waveWait, squadCount, squadGap, squadDelay;
        private WaveTimeline lanes;
        private EnemyPicker enemyPicker;
        private readonly Button[] waveTabs = new Button[RoadPlan.MaxWaves];
        private Wave CurrentWave => Editor.Current.Plan.Waves[waveIndex];
        private SpawnGroup CurrentGroup => CurrentWave.Groups[groupIndex];

        private void BindWaveTools()
        {
            Label("waves-title", T("波次", "Wave"));
            BindPatterns();
            enemyPicker = new EnemyPicker(root.Q("enemy-picker"), id =>
            {
                if (canvas.EditingPlan && wavePage) PlanEdit(Editor.SetGroupEnemy(waveIndex, groupIndex, id));
            });
            for (int i = 0; i < waveTabs.Length; i++)
            {
                int index = i;
                var tab = waveTabs[i] = new Button(() =>
                {
                    waveIndex = index;
                    groupIndex = 0;
                    OnPaint(RouteIssue.None);
                }) { name = "wave-tab-" + i, text = (i + 1).ToString() };
                root.Q("wave-tabs").Add(tab);
            }

            ButtonAction("wave-add", T("加波", "Add"), () =>
            {
                var result = Editor.AddWave(CurrentGroup.Route);
                if (result == PlanIssue.None) { waveIndex = Editor.Current.Plan.Waves.Count - 1; groupIndex = 0; }
                PlanEdit(result);
            });
            ButtonAction("wave-delete", T("删除", "Remove"), () => PlanEdit(Editor.DeleteWave(waveIndex)));
            BindOrder("wave-earlier", true, T("提前一波", "Move wave earlier"), () => ShiftWave(-1));
            BindOrder("wave-later", false, T("推后一波", "Move wave later"), () => ShiftWave(1));
            waveWait = new NumberControl(root.Q("wave-delay-box"), "wave-wait", "", 0, RoadNetwork.MaxDelay,
                () => PlanEdit(Editor.SetWaveDelay(waveIndex, waveWait.Value)));

            ButtonAction("squad-add", T("加队", "Add"), () =>
            {
                var result = Editor.AddGroup(waveIndex, CurrentGroup.Route);
                if (result == PlanIssue.None) groupIndex = CurrentWave.Groups.Count - 1;
                PlanEdit(result);
            });
            ButtonAction("squad-delete", T("删除", "Remove"), () => PlanEdit(Editor.DeleteGroup(waveIndex, groupIndex)));
            BindOrder("squad-up", true, T("上移编队", "Move group up"), () => ShiftGroup(-1));
            BindOrder("squad-down", false, T("下移编队", "Move group down"), () => ShiftGroup(1));
            root.Q<Button>("path-prev").clicked += () => Assign(-1);
            root.Q<Button>("path-next").clicked += () => Assign(1);
            root.Q<Label>("path-assignment").enableRichText = false;
            var settings = root.Q("squad-settings");
            squadCount = new NumberControl(settings, "squad-count", T("目标数量", "Units"), 1,
                RoadNetwork.MaxGroupSize, SquadSettings);
            squadGap = new NumberControl(settings, "squad-gap", T("出发间隔 (帧)", "Gap (ticks)"), 1,
                StageDraft.MaxInterval, SquadSettings);
            squadDelay = new NumberControl(settings, "squad-delay", T("编队延迟 (帧)", "Delay (ticks)"), 0,
                RoadNetwork.MaxDelay, SquadSettings);

            lanes = new WaveTimeline(root.Q("spawn-lanes"), root.Q<Button>("time-scale"), i =>
            {
                groupIndex = i;
                OnPaint(RouteIssue.None);
            }, delayTicks =>
            {
                var g = CurrentGroup;
                PlanEdit(Editor.SetGroup(waveIndex, groupIndex, g.Route, g.Count, g.Interval, delayTicks));
            });
            root.Q("spawn-lanes").Query<Label>(className: "time-name").ForEach(label => label.parseEscapeSequences = false);
            root.Q<Label>("group-label").parseEscapeSequences = hint.parseEscapeSequences = false;
        }

        private void BindOrder(string id, bool up, string caption, System.Action action)
        {
            ButtonAction(id, "", action);
            var button = root.Q<Button>(id);
            button.tooltip = caption;
            button.RegisterCallback<PointerEnterEvent>(_ => Hint(caption));
            button.RegisterCallback<PointerLeaveEvent>(_ => Guide());
            var glyph = new VisualElement { pickingMode = PickingMode.Ignore };
            glyph.AddToClassList("order-arrow");
            glyph.generateVisualContent += c =>
            {
                var color = button.resolvedStyle.color;
                Vector2 V(float x, float y) => new Vector2(x, up ? y : 18 - y);
                Line(c.painter2D, color, 2, V(4, 9), V(9, 4), V(14, 9));
                Line(c.painter2D, color, 2, V(9, 4), V(9, 15));
            };
            button.Add(glyph);
        }

        private readonly Button[] patternButtons = new Button[4];
        private SpawnGroup previewGroup;

        private void BindPatterns()
        {
            Label("pattern-title", T("波形预设", "Formation"));
            ButtonAction("pattern-reroll", "", () =>
                PlanEdit(Editor.SetScatterSeed(waveIndex, groupIndex, CurrentGroup.Seed % SpawnGroup.MaxSeed + 1)));

            void Add(SpawnPattern pattern, string id, string name)
            {
                var button = patternButtons[(int)pattern] = root.Q<Button>("pattern-" + id);
                var glyph = new VisualElement { pickingMode = PickingMode.Ignore };
                glyph.AddToClassList("pattern-glyph");
                glyph.generateVisualContent += c =>
                {
                    if (previewGroup.Count == 0) return;
                    var g = previewGroup.Preset(pattern);
                    float scale = (glyph.contentRect.width - 8) / Mathf.Max(1, g.LastSpawn - g.Delay);
                    var color = previewGroup.Pattern == pattern ? Mint : Blue;
                    for (int i = 0; i < g.Count; i++)
                    {
                        var slot = g.At(i);
                        float x = 4 + scale * (slot.Tick - g.Delay);
                        float y = glyph.contentRect.center.y + 7f * slot.Lateral / SpawnGroup.Lane;
                        Dot(c.painter2D, color, new Vector2(x, y), pattern == SpawnPattern.Scatter ? 2.2f : 2.9f);
                    }
                };
                button.Add(glyph);
                button.Add(new Label(name) { pickingMode = PickingMode.Ignore });
                button.clicked += () => PlanEdit(Editor.ApplyPreset(waveIndex, groupIndex, pattern));
            }

            Add(SpawnPattern.Single, "single", T("单列", "Single"));
            Add(SpawnPattern.Pairs, "pairs", T("双人并排", "Pairs"));
            Add(SpawnPattern.Alternating, "alternating", T("2-1 交替", "2-1 repeat"));
            Add(SpawnPattern.Scatter, "scatter", T("散列", "Scatter"));
        }

        private void RefreshPatterns(SpawnGroup g)
        {
            previewGroup = g;
            for (int i = 0; i < patternButtons.Length; i++)
            {
                patternButtons[i].EnableInClassList("selected", i == (int)g.Pattern);
                patternButtons[i][0].MarkDirtyRepaint();
            }
            Label("pattern-total", T($"共 {g.Count} 人", g.Count == 1 ? "1 unit" : $"{g.Count} units"));
            bool scatter = g.Pattern == SpawnPattern.Scatter;
            PlanShow("pattern-reroll", scatter);
            if (scatter) root.Q<Button>("pattern-reroll").text = T($"换一组  #{g.Seed}", $"Reroll  #{g.Seed}");
            Label("squad-help", scatter
                ? T("散列会错开出发时间和横向位置。\n点「换一组」重排，保存后可复现。",
                    "Scatter varies timing and position. Reroll to change the pattern. Saved runs repeat it.")
                : T("换波形会重设人数，保留敌种和路线。\n每秒 30 帧，延迟从本波开始算起。",
                    "Formations keep enemy, route and timing.\nSize resets. 30 ticks = 1 s."));
        }

        private void ShowGroupValues(SpawnGroup g, string prefix, NumberControl size,
            NumberControl interval, NumberControl offset, string detail = null)
        {
            Label(prefix + "count-caption", g.UsesRows ? T("出发排数", "Rows") : T("敌人数量", "Enemies"));
            Label(prefix + "gap-caption", g.Pattern == SpawnPattern.Scatter
                ? T("基准间隔 (帧)", "Base gap (ticks)") : T("出发间隔 (帧)", "Gap (ticks)"));
            size.Set(g.Rows, detail, g.MaxRows);
            interval.Set(g.Interval, g.MaxJitter == 0 ? Seconds(g.Interval) :
                Seconds(g.Interval) + T($"  偏移 ±{g.MaxJitter} 帧", $"  jitter ±{g.MaxJitter} t"));
            offset.Set(g.Delay, Seconds(g.Delay));
        }

        private void ShiftWave(int offset)
        {
            var result = Editor.MoveWave(waveIndex, waveIndex + offset);
            if (result == PlanIssue.None) waveIndex += offset;
            PlanEdit(result);
        }

        private void ShiftGroup(int offset)
        {
            var result = Editor.MoveGroup(waveIndex, groupIndex, groupIndex + offset);
            if (result == PlanIssue.None) groupIndex += offset;
            PlanEdit(result);
        }

        private void Assign(int step)
        {
            var g = CurrentGroup;
            int n = Editor.Current.Plan.Routes.Count;
            int route = (g.Route + step + n) % n;
            var result = Editor.SetGroup(waveIndex, groupIndex, route, g.Count, g.Interval, g.Delay);
            PlanEdit(result);
            if (result != PlanIssue.None || g.Enemy == CurrentGroup.Enemy) return;
            string before = EnemyPicker.Name(g.Enemy), after = EnemyPicker.Name(CurrentGroup.Enemy);
            Hint(T($"地空类别已变，{before}已换为默认的{after}。撤销可同时还原路线和敌种。",
                $"Route type changed. {before} switched to the default {after}. Undo restores both."));
        }

        private void SquadSettings() => PlanEdit(Editor.SetGroup(waveIndex, groupIndex,
            CurrentGroup.Route, CurrentGroup.CountForRows(squadCount.Value), squadGap.Value, squadDelay.Value));

        private void RefreshWaves(RoadPlan plan)
        {
            var wave = CurrentWave;
            var g = CurrentGroup;
            canvas.ActiveRoute = routeIndex = g.Route;
            for (int i = 0; i < waveTabs.Length; i++)
            {
                waveTabs[i].style.display = i < plan.Waves.Count ? DisplayStyle.Flex : DisplayStyle.None;
                waveTabs[i].EnableInClassList("selected", i == waveIndex);
            }

            Label("wave-number", T($"第 {waveIndex + 1} 波", $"Wave {waveIndex + 1}"));
            Label("group-number", T($"编队 {groupIndex + 1}", $"Group {groupIndex + 1}"));
            root.Q("wave-add").SetEnabled(plan.Waves.Count < RoadPlan.MaxWaves);
            root.Q("wave-delete").SetEnabled(plan.Waves.Count > 1);
            root.Q("wave-earlier").SetEnabled(waveIndex > 0);
            root.Q("wave-later").SetEnabled(waveIndex < plan.Waves.Count - 1);
            root.Q("squad-add").SetEnabled(wave.Groups.Count < RoadNetwork.MaxGroups);
            root.Q("squad-delete").SetEnabled(wave.Groups.Count > 1);
            root.Q("squad-up").SetEnabled(groupIndex > 0);
            root.Q("squad-down").SetEnabled(groupIndex < wave.Groups.Count - 1);
            root.Q("path-prev").SetEnabled(plan.Routes.Count > 1);
            root.Q("path-next").SetEnabled(plan.Routes.Count > 1);
            string route = $"{g.Route + 1:00}   {RouteLabel(plan.Routes[g.Route])}";
            Label("path-assignment", route);
            Label("plan-active", route);
            root.Q("path-assignment").style.color = root.Q("plan-active").style.color = RouteTint(plan, g.Route);
            Label("plan-info", T($"第 {waveIndex + 1} 波   ·   {wave.Count} 个目标   ·   等待 {Seconds(wave.Delay)}",
                $"Wave {waveIndex + 1}   ·   {wave.Count} units   ·   Wait {Seconds(wave.Delay)}"));
            Label("wave-wait-caption", waveIndex == 0 ? T("开场等待 (帧)", "Initial wait") : T("清场后等待 (帧)", "After clear"));
            waveWait.Set(wave.Delay, Seconds(wave.Delay));
            enemyPicker.Bind(g, plan.Routes[g.Route], Editor.Current.Catalog);
            RefreshPatterns(g);
            ShowGroupValues(g, "squad-", squadCount, squadGap, squadDelay);
            lanes.Bind(plan, wave, groupIndex);
        }
    }
}
