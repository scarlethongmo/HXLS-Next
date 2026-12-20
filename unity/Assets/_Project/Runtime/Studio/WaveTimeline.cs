using System;
using System.Linq;
using Hxls.Content;
using UnityEngine;
using UnityEngine.UIElements;
using static Hxls.Player.PlayerText;
using static Hxls.Player.StudioArt;

namespace Hxls.Player
{
    // All positions are relative to the selected wave, never to an estimated clear time.
    internal sealed class WaveTimeline
    {
        private const float Right = 64, Top = 23;
        // Keep the enemy and route number visible. Only the authored name can elide.
        private const float RouteLeft = 91;
        private float Left => Mathf.Clamp(plot.contentRect.width * .28f, 160, 240);
        private const int Divisions = 4;
        private readonly VisualElement plot;
        private readonly Button scale;
        private readonly Action<int> select, commit;
        private readonly Label[] marks = new Label[Divisions + 1];
        private readonly Label[] names = new Label[RoadNetwork.MaxGroups], times = new Label[RoadNetwork.MaxGroups];
        private readonly Label[] routes = new Label[RoadNetwork.MaxGroups];
        private Wave wave;
        private RoadPlan plan;
        private int selected, span, preview, pointer = -1;
        private float startX, ticksPerPixel;
        private bool expanded;

        private float Width => Mathf.Max(1, plot.contentRect.width - Left - Right);
        private float Row => Mathf.Max(1, (plot.contentRect.height - Top) / wave.Groups.Count);
        private float Center(int group) => Top + (group + .5f) * Row;
        private float X(int tick) => Left + tick * Width / span;
        private int Delay(int group) => pointer >= 0 && selected == group ? preview : wave.Groups[group].Delay;

        public WaveTimeline(VisualElement plot, Button scale, Action<int> select, Action<int> commit)
        {
            this.plot = plot;
            plot.focusable = true;
            this.scale = scale;
            this.select = select;
            this.commit = commit;

            Label Add(string type)
            {
                var label = new Label { pickingMode = PickingMode.Ignore, enableRichText = false };
                label.AddToClassList(type);
                plot.Add(label);
                return label;
            }
            for (int i = 0; i < marks.Length; i++) marks[i] = Add("time-mark");
            for (int i = 0; i < names.Length; i++)
            {
                names[i] = Add("time-name");
                routes[i] = Add("time-route");
                routes[i].style.left = RouteLeft;
                times[i] = Add("time-value");
            }
            scale.clicked += () => { Cancel(); expanded = !expanded; Scale(); };
            plot.generateVisualContent += Paint;
            plot.RegisterCallback<GeometryChangedEvent>(e =>
            {
                if (e.oldRect.size != e.newRect.size) Cancel();
                PlaceLabels();
            });
            plot.RegisterCallback<PointerDownEvent>(Down);
            plot.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (pointer != e.pointerId) return;
                Drag(e.localPosition.x);
                e.StopPropagation();
            });
            plot.RegisterCallback<PointerUpEvent>(e =>
            {
                if (pointer != e.pointerId) return;
                Drag(e.localPosition.x);
                int delay = preview;
                Cancel();
                commit(delay);
                e.StopPropagation();
            });
            plot.RegisterCallback<PointerCancelEvent>(e => { if (pointer == e.pointerId) Cancel(); });
            plot.RegisterCallback<PointerCaptureOutEvent>(e =>
            {
                if (pointer == e.pointerId && !plot.HasPointerCapture(pointer)) Cancel();
            });
        }

        public void Bind(RoadPlan plan, Wave value, int index)
        {
            if (wave != value || selected != index) Cancel();
            selected = index;
            wave = value;
            this.plan = plan;
            for (int i = 0; i < names.Length; i++)
            {
                bool show = i < wave.Groups.Count;
                names[i].style.display = routes[i].style.display = times[i].style.display =
                    show ? DisplayStyle.Flex : DisplayStyle.None;
                if (!show) continue;
                var group = wave.Groups[i];
                names[i].text = $"{i + 1}   {EnemyPicker.Name(group.Enemy)}";
                names[i].EnableInClassList("selected", i == selected);
                routes[i].style.color = RouteTint(plan, group.Route);
                times[i].style.color = i == selected ? Mint : (Color)new Color32(161, 188, 208, 255);
            }
            Scale();
        }

        private void Scale()
        {
            if (wave == null) return;
            int last = wave.Groups.Max(g => g.LastSpawn);
            // Fit to whole seconds. A full-range mode also covers all 900 possible start ticks.
            int step = UnitStats.TicksPerSecond * Divisions;
            span = Mathf.Max(2, (last + step - 1) / step) * step;
            scale.style.display = span < RoadNetwork.MaxDelay ? DisplayStyle.Flex : DisplayStyle.None;
            if (expanded) span = Mathf.Max(span, RoadNetwork.MaxDelay);
            scale.text = expanded ? T("适应内容", "Fit") : T("展开 30 秒", "Show 30 s");
            PlaceLabels();
        }

        private void PlaceLabels()
        {
            if (wave == null || !float.IsFinite(plot.contentRect.width) || plot.contentRect.height <= 0) return;
            for (int i = 0; i < marks.Length; i++)
            {
                marks[i].text = $"{span * i / (float)(Divisions * UnitStats.TicksPerSecond):0.#} s";
                marks[i].style.left = Left + i * Width / Divisions - 30;
                marks[i].style.top = 0;
            }
            for (int i = 0; i < wave.Groups.Count; i++)
            {
                int path = wave.Groups[i].Route;
                var route = plan.Routes[path];
                // At small widths even short names elide. The full label remains on the inspector.
                string caption = Left >= 190 ? RouteLabel(route) : route.IsAir ? T("空", "Air") : T("地", "Road");
                routes[i].text = $"{path + 1:00}  {caption}";
                routes[i].style.width = Left - RouteLeft - 15;
                names[i].style.top = routes[i].style.top = times[i].style.top = Center(i) - 11;
                times[i].text = pointer >= 0 && i == selected ? T($"{preview} 帧", $"{preview} t")
                    : $"{Delay(i) / (float)UnitStats.TicksPerSecond:0.##} s";
            }
            plot.MarkDirtyRepaint();
        }

        private void Down(PointerDownEvent e)
        {
            // UI Toolkit can deliver a capture-out notification on the next input event.
            if (pointer >= 0 && !plot.HasPointerCapture(pointer)) Cancel();
            if (wave == null || pointer >= 0 || e.button != 0 || e.localPosition.y < Top) return;
            int row = Mathf.FloorToInt((e.localPosition.y - Top) / Row);
            if (row >= wave.Groups.Count) return;
            startX = e.localPosition.x;
            plot.Focus();
            select(row);
            preview = wave.Groups[row].Delay;
            if (Mathf.Abs(startX - X(preview)) <= 15)
            {
                pointer = e.pointerId;
                plot.CapturePointer(pointer);
                ticksPerPixel = span / Width;
                PlaceLabels();
            }
            e.StopPropagation();
        }

        // Labels align to whole pixels, whereas a division can be at (for example) 183.5 px.
        // Tolerate one pixel of rounding between the down and up events at a ruler mark.
        internal static int DraggedDelay(int delay, float pixels, float ticksPerPixel, int span)
        {
            float moved = pixels * ticksPerPixel;
            int delta = Mathf.RoundToInt(moved);
            if (delta == 0) return delay;
            int step = span / Divisions;
            int mark = Mathf.RoundToInt((delay + moved) / step) * step;
            bool onMark = mark != delay && Mathf.Abs(delay + moved - mark) <= ticksPerPixel;
            return Mathf.Clamp(onMark ? mark : delay + delta, 0, Mathf.Min(span, RoadNetwork.MaxDelay));
        }

        private void Drag(float x)
        {
            preview = DraggedDelay(wave.Groups[selected].Delay, x - startX, ticksPerPixel, span);
            PlaceLabels();
        }

        public bool Cancel()
        {
            if (pointer < 0) return false;
            int id = pointer;
            pointer = -1;
            if (plot.HasPointerCapture(id)) plot.ReleasePointer(id);
            PlaceLabels();
            return true;
        }

        private void Paint(MeshGenerationContext c)
        {
            if (wave == null || plot.contentRect.height <= Top || span < 1) return;
            var p = c.painter2D;
            float y = Center(selected);
            float h = Mathf.Min(32, Row - 2);
            Line(p, new Color32(28, 57, 75, 255), h, new Vector2(h / 2, y), new Vector2(plot.contentRect.width - h / 2, y));
            for (int i = 0; i <= Divisions; i++)
            {
                float x = Left + i * Width / Divisions;
                Line(p, new Color32(56, 83, 102, 255), 1, new Vector2(x, Top), new Vector2(x, plot.contentRect.height));
            }
            for (int i = 0; i < wave.Groups.Count; i++)
            {
                var group = wave.Groups[i];
                y = Center(i);
                Line(p, new Color32(63, 94, 114, 255), 2, new Vector2(Left, y), new Vector2(Left + Width, y));
                int delay = Delay(i);
                var color = RouteTint(plan, group.Route);
                var at = new Vector2(X(delay), y);
                if (group.LastSpawn > group.Delay && delay < span)
                {
                    float end = Mathf.Min(Left + Width, X(delay + group.LastSpawn - group.Delay));
                    Color bar = color;
                    if (group.Pattern != SpawnPattern.Single) bar.a = .5f;
                    Line(p, bar, group.Pattern == SpawnPattern.Single ? 3 : 2, at, new Vector2(end, y));
                }
                for (int j = 0; j < group.Count; j++)
                {
                    var slot = group.At(j);
                    int tick = delay + slot.Tick - group.Delay;
                    if (tick > span) break;
                    float side = slot.Lateral * 7f / SpawnGroup.Lane;
                    var point = new Vector2(X(tick), y + side);
                    if (tick == delay)
                    {
                        Dot(p, color, point, i == selected ? 6.5f : 5);
                        Dot(p, Ink, point, 2.5f);
                    }
                    else Dot(p, color, point, 3.8f);
                }
            }
        }
    }
}
