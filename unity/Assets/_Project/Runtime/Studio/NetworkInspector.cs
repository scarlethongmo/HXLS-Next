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
        private int waveIndex, groupIndex;

        private void BindNetworkTools()
        {
            Bind("snap", T("方格吸附", "Snap to grid"), () => { canvas.Snap = !canvas.Snap; Refresh(); Guide(); });
            Bind("ranges", T("高台射程", "Ranges"), () => { canvas.Ranges = !canvas.Ranges; Refresh(); });
            Label("gate-label", T("阻挡", "Gate"));
            Label("platform-label", T("高台", "Platform"));
            root.Q("gate-symbol").generateVisualContent += c => Post(c.painter2D, new Vector2(11,11), 9, true);
            root.Q("platform-symbol").generateVisualContent += c => Post(c.painter2D, new Vector2(11,11), 10, false);
            root.Q<Button>("prev-group").clicked += () => SelectGroup(-1);
            root.Q<Button>("next-group").clicked += () => SelectGroup(1);
        }

        private void SelectGroup(int delta)
        {
            canvas.Finish();
            var waves = Editor.Current.Network.Waves;
            groupIndex += delta;
            if (groupIndex < 0)
            {
                waveIndex = (waveIndex + waves.Count - 1) % waves.Count;
                groupIndex = waves[waveIndex].Groups.Count - 1;
            }
            else if (groupIndex >= waves[waveIndex].Groups.Count)
            {
                waveIndex = (waveIndex + 1) % waves.Count;
                groupIndex = 0;
            }
            Refresh();
            Guide();
        }

        private void RefreshNetwork(StageDraft d)
        {
            var net = d.Network;
            var wave = net.Waves[waveIndex];
            var group = wave.Groups[groupIndex];
            root.Q("snap").EnableInClassList("selected", canvas.Snap);
            root.Q("ranges").EnableInClassList("selected", canvas.Ranges);
            Label("tool-mode", canvas.Snap ? T("吸附格心", "Snap on") : T("自由移动", "Free move"));
            var route = (char)('A' + group.Route);
            int n = waveIndex + 1;
            string suffix = wave.Groups.Count > 1 ? $"  ({groupIndex+1}/{wave.Groups.Count})" : "";
            Label("group-label", T($"第 {n} 波  ·  {route} 路", $"Wave {n} · Route {route}") + suffix);
            root.Q("group-label").style.color = Branch(group.Route);
            bool multiple = net.Waves.Count > 1 || wave.Groups.Count > 1;
            root.Q("prev-group").SetEnabled(multiple);
            root.Q("next-group").SetEnabled(multiple);
            count.Set(group.Count, T($"本波共 {wave.Count} 个", $"{wave.Count} this wave"), RoadNetwork.MaxGroupSize);
            gap.Set(group.Interval, Seconds(group.Interval) + T(" / 次", " / unit"));
            delay.Set(group.Delay, Seconds(group.Delay));
            Label("length", T($"{net.Routes.Count} 路   ·   {net.Waves.Count} 波   ·   {d.UnitCount} 个目标",
                $"{net.Routes.Count} routes   ·   {net.Waves.Count} waves   ·   {d.UnitCount} units"));
            Label("timing-label", T($"第 {n} 波时间轴   ·   等待 {Seconds(wave.Delay)}",
                $"WAVE {n}   ·   Wait {Seconds(wave.Delay)}"));
            Label("travel-value", Seconds(wave.Delay + wave.Groups.Min(g =>
                g.Delay + net.Routes[g.Route].TravelTime(d.TravelTicks))));
            Label("spawn-value", Seconds(wave.Delay + wave.Groups.Max(g => g.LastSpawn)));
        }

        private void NetworkTimeline(Painter2D p, Rect r, StageDraft d)
        {
            var net = d.Network;
            var wave = net.Waves[waveIndex];
            int end = wave.Delay + wave.Groups.Max(g => g.LastSpawn + net.Routes[g.Route].TravelTime(d.TravelTicks));
            float scale = (r.width - 12) / end;
            for (int i = 0; i < wave.Groups.Count; i++)
            {
                var group = wave.Groups[i];
                float y = (i + .5f) * r.height / wave.Groups.Count;
                float x = 6 + (wave.Delay + group.Delay) * scale;
                Line(p, new Color32(51,78,98,255), 2, new Vector2(6,y), new Vector2(r.width-6,y));
                var finish = new Vector2(x + net.Routes[group.Route].TravelTime(d.TravelTicks)*scale,y);
                Line(p, Mint, 1.5f, new Vector2(x,y), finish);
                Marker(p, finish, 4, false);
                for (int j = 0; j < group.Count; j++)
                    Dot(p, Branch(group.Route), new Vector2(x+j*group.Interval*scale,y), i == groupIndex ? 4 : 2.5f);
            }
        }
    }
}
