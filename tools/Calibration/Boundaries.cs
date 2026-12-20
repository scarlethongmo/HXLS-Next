using System;
using System.Linq;
using Hxls.Content;
using Hxls.Simulation;

static partial class Calibration
{
    static Stage Line(int start, int end, int x, int offset, int ticks, bool air = false, bool pair = false)
    {
        var e = new DraftEditor(StageDraft.BlankRoads("lab:line", "Line", 32, 16));
        e.SketchSettings("Line", ticks, 1);
        Check(e.StartManualSites(false) == RouteIssue.None);
        int entry = Point(e, start, 500, PointKind.Entrance);
        Point(e, end, 500, PointKind.Core, entry);
        Check(e.PlacePlatform(x, 500 + offset, false) == RouteIssue.None);
        Check(e.AdoptPlan() == PlanIssue.None);
        if (air) Check(e.AddAirRoute("Air", entry, Array.Empty<MapPosition>()) == PlanIssue.None);
        if (pair) Check(e.ApplyPreset(0, 0, SpawnPattern.Pairs) == PlanIssue.None);
        Check(e.SetGroup(0, 0, air ? 1 : 0, pair ? 2 : 1, 48, 0) == PlanIssue.None);
        return new Stage(e.Current);
    }

    static void Boundaries()
    {
        foreach (int r in Ranges)
        {
            foreach (bool air in new[] { false, true })
            foreach (int delta in new[] { -1, 0, 1 })
            {
                var b = Armed(Line(100, 1600, 100, r + delta, 16, air), 0, r);
                b.Step();
                var unit = b.Runners.Single();
                var tower = b.DeploymentAt(0);
                Check(unit.Airborne == air && tower.Position.DistanceSquared(unit.PreviousPosition) == (r + delta) * (r + delta));
                Check((tower.Target == unit) == (delta <= 0));
                Console.WriteLine($"R{r} air={air} distance={r + delta} attack={tower.Attack}");
            }

            var pair = Armed(Line(100, 1600, 100, r, 16, pair: true), 0, r);
            pair.Step();
            Check(pair.Runners[0].Lateral == -25 && pair.Runners[1].Lateral == 25 &&
                pair.DeploymentAt(0).Target == pair.Runners[1]);
            foreach (int ticks in new[] { 10, 9 })
            {
                int start = ticks == 10 ? r : r - 1;
                var line = Line(100 + start, 1600, 100, 0, ticks);
                var fight = Run(Armed(line, 0, r, lockProbe: true), 0);
                Check(fight.Start == 0 && fight.Hits == (ticks == 10 ? 1 : 0) && fight.Hit == (ticks == 10 ? 2 : -1));
                Console.WriteLine($"R{r} impactDistance={start + 200 / ticks} {fight}");
            }
        }

        var small = Line(100, 1500, 700, 200, 16);
        var big = Line(200, 3000, 1400, 400, 8);
        var a = Fight(small, 0, 300);
        var b2 = Fight(big, 0, 600);
        foreach (var map in new[] { small, big })
        {
            var empty = new Battle(map);
            empty.Start();
            for (int i = 0; i < 224; i++) empty.Step();
            Check(empty.Tick == 224 && empty.State == Phase.Defeat);
        }
        Check(a == b2 && a.Hits > 0);
        Console.WriteLine($"2x travel=224 {a}");
    }
}
