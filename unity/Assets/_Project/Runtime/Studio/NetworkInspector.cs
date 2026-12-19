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
            Bind("snap", T("吸附", "Snap"), () => { canvas.Snap = !canvas.Snap; Refresh(); Guide(); });
            Label("ground-label", T("地面", "Ground"));
            Label("platform-label", T("高台", "Platform"));
            root.Q("ground-symbol").generateVisualContent += c => Post(c.painter2D, new Vector2(11,11), 9, true);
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
            Label("tool-mode", canvas.Snap ? T("吸附格心", "Snap on") : T("自由移动", "Free move"));
            var route = (char)('A' + group.Route);
            int n = waveIndex + 1;
            string suffix = wave.Groups.Count > 1 ? $"  ({groupIndex+1}/{wave.Groups.Count})" : "";
            string waveName = T($"第 {n} 波", $"Wave {n}");
            Label("group-label", $"{waveName}{suffix} · {EnemyPicker.Name(group.Enemy)}");
            Label("group-route", net.Plan.IsCustom ? $"{group.Route + 1:00}   {RouteLabel(net.Routes[group.Route])}"
                : T($"{route} 路", $"Route {route}"));
            root.Q("group-route").style.color = net.Routes[group.Route].IsAir ? FlightBlue : Branch(group.Route);
            bool multiple = net.Waves.Count > 1 || wave.Groups.Count > 1;
            root.Q("prev-group").SetEnabled(multiple);
            root.Q("next-group").SetEnabled(multiple);
            ShowGroupValues(group, "", count, gap, delay, group.UsesRows
                ? T($"本队共 {group.Count} 人", $"{group.Count} in group")
                : T($"本波共 {wave.Count} 个", $"{wave.Count} this wave"));
            Label("length", canvas.EditingSites
                ? T($"地面位 {net.Sites.Count(s => s.Kind == SiteKind.Ground)} · 高台 {net.Sites.Count(s => s.Kind == SiteKind.Platform)}",
                    $"Sites   {net.Sites.Count} / {RoadNetwork.MaxSites}")
                : T($"{net.Routes.Count} 路 · {net.Waves.Count} 波 · {d.UnitCount} 个目标",
                    $"{net.Routes.Count} routes · {net.Waves.Count} waves · {d.UnitCount} units"));
            Label("timing-label", T($"第 {n} 波时间轴   ·   等待 {Seconds(wave.Delay)}",
                $"WAVE {n}   ·   Wait {Seconds(wave.Delay)}"));
            Label("travel-value", Seconds(wave.Delay + wave.Groups.Min(g => g.Delay + UnimpededTicks(d, g))));
            Label("spawn-value", Seconds(wave.Delay + wave.Groups.Max(g => g.LastSpawn)));
        }

        // Preview only. Interruptions and combat are unknown while authoring.
        internal static int UnimpededTicks(StageDraft draft, SpawnGroup group)
        {
            int speed = group.Enemy.Stats.MoveSpeed;
            int progress = draft.Plan.Routes[group.Route].Length * draft.TravelTicks;
            return (progress + speed - 1) / speed;
        }

        private void NetworkTimeline(Painter2D p, Rect r, StageDraft d)
        {
            var net = d.Network;
            var wave = net.Waves[waveIndex];
            int end = wave.Delay + wave.Groups.Max(g => g.LastSpawn + UnimpededTicks(d, g));
            float scale = (r.width - 12) / end;
            for (int i = 0; i < wave.Groups.Count; i++)
            {
                var group = wave.Groups[i];
                float y = (i + .5f) * r.height / wave.Groups.Count;
                float x = 6 + (wave.Delay + group.Delay) * scale;
                Line(p, new Color32(51,78,98,255), 2, new Vector2(6,y), new Vector2(r.width-6,y));
                var finish = new Vector2(x + UnimpededTicks(d, group) * scale, y);
                Line(p, Mint, 1.5f, new Vector2(x,y), finish);
                Marker(p, finish, 4, false);
                for (int j = 0; j < group.Count; j++)
                {
                    var slot = group.At(j);
                    float at = 6 + (wave.Delay + slot.Tick) * scale;
                    float lane = Mathf.Min(5, r.height / wave.Groups.Count / 4);
                    float side = slot.Lateral * lane / SpawnGroup.Lane;
                    Dot(p, net.Routes[group.Route].IsAir ? FlightBlue : Branch(group.Route), new Vector2(at, y + side), i == groupIndex ? 3.5f : 2.5f);
                }
            }
        }
    }
}
