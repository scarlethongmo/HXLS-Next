using System;
using System.IO;
using System.Linq;
using Hxls.Content;
using Hxls.Simulation;

static partial class Calibration
{
    static readonly int[] Steps = { 100, 50, 25, 1 };

    // Stateless tool setting. Keep the existing whole-cell and free paths as controls.
    static MapPosition Snap(DraftEditor e, int step, int x, int y)
    {
        Check(e.TryPosition(x, y, step == 100, out var p));
        if (step == 100 || step == 1) return p;
        int Round(int n) => 50 + (n - 50 + step / 2) / step * step;
        return new MapPosition(Round(p.X), Round(p.Y));
    }

    static void Platform(DraftEditor e, MapPosition p, RouteIssue expected = RouteIssue.None)
    {
        var before = e.Current;
        Check(e.CheckPlatform(p.X, p.Y, false) == expected && e.Current == before);
        Check(e.PlacePlatform(p.X, p.Y, false) == expected);
        if (expected == RouteIssue.None) Check(e.Current.SitePosition(before.Sites.Count).Equals(p));
        else Check(e.Current == before);
    }

    static void Editing(StageDraft medium, StageDraft large)
    {
        var guard = new DraftEditor(medium);
        Platform(guard, new MapPosition(1959, 655), RouteIssue.Clearance);
        Platform(guard, new MapPosition(999, 900), RouteIssue.MarkerSpacing);
        Check(!guard.CanUndo);
        Platform(guard, new MapPosition(1960, 655));
        Platform(guard, new MapPosition(1000, 900));

        var baseEditor = new DraftEditor(large);
        Check(baseEditor.RemoveSite(0) == RouteIssue.None);
        // Tangency can fall between two actual step positions.
        var tangent = new DraftEditor(baseEditor.Current);
        Platform(tangent, new MapPosition(1251, 1150));
        var far = Single(tangent.Current, 1);
        Check(far.Network.Routes[1].PositionAt(1201).DistanceSquared(far.Network.SitePosition(0)) == 700 * 700);
        Check(Fight(far, 0, 700).Start == -1);
        foreach (int step in Steps)
        {
            var e = new DraftEditor(baseEditor.Current);
            for (int x = 50; x < 3200; x += 100)
            for (int y = 50; y < 2400; y += 100)
                Check(Snap(e, step, x, y).Equals(new MapPosition(x, y)));
            Check(Snap(e, step, 0, 2399).Equals(new MapPosition(50, 2350)));
            Check(!e.TryPosition(3200, 0, false, out _));

            var p = Snap(e, step, 1286, 1127);
            Platform(e, p);
            var placed = e.Current;
            var cursor = Snap(e, step, 2686, 821);
            Check(e.CheckGroundOnRoad(1, cursor.X, cursor.Y, false, out var projected) == RouteIssue.None);
            Check(e.Current == placed && !projected.Equals(cursor));
            Check(e.PlaceGroundOnRoad(1, cursor.X, cursor.Y, false) == RouteIssue.None);
            var both = e.Current;
            Check(both.SitePosition(1).Equals(projected) && both.Sites[1].Road == 1);
            var expected = step switch
            {
                100 => (1250, 1150, 2681, 835, 4390),
                50 => (1300, 1150, 2671, 813, 4049),
                25 => (1275, 1125, 2676, 824, 4220),
                _ => (1286, 1127, 2676, 825, 4233)
            };
            Check((p.X, p.Y, projected.X, projected.Y, both.Sites[1].Along) == expected);
            foreach (int mode in Steps) Snap(e, mode, 1261, 1127);
            Check(e.Current == both && !e.CanRedo);
            e.Undo();
            Check(e.Current == placed);
            foreach (int mode in Steps) Snap(e, mode, 1261, 1127);
            Check(e.CanRedo && e.Current == placed);
            e.Undo();
            Check(!e.CanUndo && e.Current == baseEditor.Current);
            e.Redo();
            e.Redo();
            Check(e.Current == both);

            var sketch = both.Sketch;
            Check(e.SetTutorial(sketch.Points[sketch.Entrances[0]].Id, sketch.Points[sketch.Core].Id,
                both.Sites[0].Id, both.Sites[1].Id, "Start", "Tower", "Guard", "Hold", "End", out _) == TutorialEditIssue.None);
            string json = e.Current.ToJson();
            string path = Path.Combine("local", "step441", $"fork-{step}.json");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, json);
            Check(StageDraft.TryParse(File.ReadAllText(path), out var saved, out int version) && version == 9);
            Check(saved.ToJson() == json && saved.Tutorial != null && saved.SitePosition(0).Equals(p) &&
                saved.Sites[1].Along == both.Sites[1].Along && saved.SitePosition(1).Equals(projected));
            var map = new Stage(saved);
            Check(map.Network.Routes[0].PositionAt(map.Network.StopsOn(0).Single().Distance).Equals(projected));
            Check(Fight(map, 0, 700) == Fight(new Stage(both), 0, 700));
            Console.WriteLine($"step={step} v{version} P={p.X},{p.Y} cursor={cursor.X},{cursor.Y} G={projected.X},{projected.Y} along={saved.Sites[1].Along}");

            foreach (int y in new[] { 750, 1100, 1125, 1200 })
            {
                var test = new DraftEditor(baseEditor.Current);
                var site = Snap(test, step, 1250, y);
                Platform(test, site);
                var upper = Single(test.Current, 0);
                var lower = Single(test.Current, 1);
                string Pair(int r) => $"{Fight(upper, 0, r).Hits}/{Fight(lower, 0, r).Hits}";
                var hits = Ranges.Select(Pair).ToArray();
                Console.WriteLine($"aim={y} y={site.Y} hits={string.Join(" ", hits)} simultaneous700={Fight(new Stage(test.Current), 0, 700)}");
                if (y == 750)
                {
                    var watch = new Battle(upper);
                    Check(watch.Deploy(0, Roster.Watch));
                    watch.Start();
                    Console.WriteLine($"watch={Run(watch, 0)} controlled360={Fight(upper, 0, 360)}");
                }
                bool Engages(Stage lane, int range) => Fight(lane, 0, range).Start >= 0;
                if (y == 1125) Check(Engages(upper, 700) && Engages(lower, 700) == (step >= 50));
                if (y == 1200) Check(Engages(upper, 700) && Engages(lower, 700) &&
                    !Engages(upper, 600) && Engages(lower, 600) == (step == 100));
            }
        }
    }

    static void Picking(StageDraft d)
    {
        var e = new DraftEditor(d);
        foreach (int px in new[] { 16, 24, 32, 48 })
        foreach (int step in Steps)
        {
            int success = 0, n = 0, error = 0, worst = 0, residual = 0;
            for (int y = 1100; y <= 1300; y++)
            for (int noise = -2; noise <= 2; noise++)
            {
                int center = (y * px + 50) / 100;
                int Error(int pixel) => Math.Abs(Snap(e, step, 1250, (pixel * 100 + px / 2) / px).Y - y);
                int delta = Error(center + noise);
                error += delta;
                worst = Math.Max(worst, delta);
                if (delta <= 10) success++;
                else if (Error(center) > 10) residual++;
                n++;
            }
            Check(n == 1005 && (step != 1 || residual == 0));
            Console.WriteLine($"px={px} step={step} spacing={px * step / 100.0:F2} mean={error / (double)n:F2} max={worst} ok={success}/{n} actions={n + 2 * (n - success)} residual={residual}");
        }
    }
}
