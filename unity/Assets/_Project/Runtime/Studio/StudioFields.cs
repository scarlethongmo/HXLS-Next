using System;
using Hxls.Content;
using UnityEngine.UIElements;
using static Hxls.Player.PlayerText;

namespace Hxls.Player
{
    // Delayed property fields belong to the draft revision used to populate them.
    internal sealed class StudioFields
    {
        private readonly VisualElement root;
        private readonly TextField title;
        private readonly NumberControl count, gap, speed, health, delay;
        private StudioDocument owner;
        private StageDraft displayed;

        public StudioFields(VisualElement root, Action changed)
        {
            this.root = root;
            title = root.Q<TextField>("map-title");
            title.maxLength = StageDraft.MaxTitle;
            title.isDelayed = true;
            title.RegisterValueChangedCallback(_ => changed());
            var values = root.Q("settings");
            count = new NumberControl(values, "count", T("目标数量", "Units"), 1, StageDraft.MaxWave, changed);
            gap = new NumberControl(values, "gap", T("出发间隔 (帧)", "Gap (ticks)"), 1, StageDraft.MaxInterval, changed);
            delay = new NumberControl(values, "delay", T("编队延迟 (帧)", "Delay (ticks)"), 0, RoadNetwork.MaxDelay, changed);
            root.Q("delay-row").AddToClassList("network-only");
            speed = new NumberControl(values, "speed", T("每格耗时 (帧)", "Tile time (ticks)"), 1, StageDraft.MaxTravel, changed);
            health = new NumberControl(values, "health", T("核心生命", "Core health"), 1, StageDraft.MaxHealth, changed);
        }

        public bool Typing
        {
            get
            {
                var focus = root.panel?.focusController.focusedElement as VisualElement;
                return focus?.GetFirstAncestorOfType<TextField>() != null ||
                    focus?.GetFirstAncestorOfType<IntegerField>() != null ||
                    focus is TextField || focus is IntegerField;
            }
        }

        public void Commit() => root.Q("map").Focus();

        public void Apply(StudioDocument document, int waveIndex, int groupIndex)
        {
            if (owner != document || displayed != document.Current) return;
            var editor = document.Editor;
            string text = title.value.Trim();
            if (text.Length == 0) text = displayed.Title;
            if (displayed.Sketch != null)
                editor.SketchSettings(text, speed.Value, health.Value);
            else if (displayed.IsGrid)
                editor.Settings(text, count.Value, gap.Value, speed.Value, health.Value);
            else
            {
                var group = displayed.Plan.Waves[waveIndex].Groups[groupIndex];
                editor.GroupSettings(text, waveIndex, groupIndex, group.CountForRows(count.Value),
                    gap.Value, delay.Value, speed.Value, health.Value);
            }
        }

        public void Refresh(StudioDocument document)
        {
            owner = document;
            displayed = document.Current;
            var d = displayed;
            title.SetValueWithoutNotify(d.Title);
            speed.Set(d.TravelTicks, Seconds(d.TravelTicks) + T(" / 格", " / tile"));
            Label("speed-caption", !d.IsGrid ? T("单位耗时 (帧)", "Travel (ticks)") : T("每格耗时 (帧)", "Tile time (ticks)"));
            Label("wave-heading", d.Sketch != null ? T("试玩设置", "Playtest") : T("波次设置", "Wave settings"));
            health.Set(d.Health);
            if (d.IsGrid)
            {
                Label("count-caption", T("目标数量", "Units"));
                Label("gap-caption", T("出发间隔 (帧)", "Gap (ticks)"));
                count.Set(d.WaveSize, maximum: StageDraft.MaxWave);
                gap.Set(d.SpawnInterval, Seconds(d.SpawnInterval) + T(" / 次", " / unit"));
            }
        }

        public void ShowGroup(SpawnGroup group, string detail) =>
            ShowGroupValues(group, "", count, gap, delay, detail);

        public void ShowGroupValues(SpawnGroup g, string prefix, NumberControl size,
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

        private void Label(string name, string text) => root.Q<Label>(name).text = text;

        public static string Seconds(int ticks) => $"{ticks / (float)UnitStats.TicksPerSecond:0.##} s";
    }
}
