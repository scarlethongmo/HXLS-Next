using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Hxls.Content;
using Hxls.Simulation;

static partial class Calibration
{
    static readonly int[] Ranges = { 205, 360, 600, 700 };

    static void Check(bool ok, [CallerMemberName] string test = "", [CallerLineNumber] int line = 0)
    {
        if (!ok) throw new InvalidDataException($"{test} failed at line {line}");
    }

    static void Main()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        Check(MapPosition.Scale == 100 && Battle.TickRate == 30);
        Console.WriteLine($"Beacon={Roster.Beacon.Range} interval={Roster.Beacon.Interval} windup={Roster.Beacon.Stats.WindupTicks} Watch={Roster.Watch.Range}");
        var quay = StageDraft.Parse(File.ReadAllText("examples/quay-drill.json"));
        var medium = Fork(24);
        var large = Fork(32);
        Measure(quay, 1, 983, 983, 11250, new[] { 421, 767, 984, 984 });
        Measure(medium, 0, 2500, 4700, 160000, new[] { 0, 0, 895, 1149 });
        Measure(large, 0, 3516, 6732, 422500, new[] { 0, 0, 0, 519 });
        Boundaries();
        Editing(medium, large);
        Picking(large);
        Console.WriteLine("PASS");
    }

    static int Point(DraftEditor e, int x, int y, PointKind kind, int from = -1)
    {
        Check(e.PlacePoint(kind, x, y, false, out int index, from) == RouteIssue.None);
        return index;
    }

    static StageDraft Fork(int width)
    {
        int mid = width * 75 / 2, gap = width == 24 ? 400 : 650, end = width * 100 - 50;
        var e = new DraftEditor(StageDraft.BlankRoads("lab:fork", "Fork", width, width * 3 / 4));
        e.SketchSettings("Fork", 16, 1);
        Check(e.StartManualSites(false) == RouteIssue.None);
        int join = Point(e, end - 300, mid, PointKind.Waypoint);
        foreach (int y in new[] { mid - gap, mid + gap })
        {
            int start = Point(e, 50, y, PointKind.Entrance);
            int bend = Point(e, end - 600, y, PointKind.Waypoint, start);
            Check(e.Connect(bend, join) == RouteIssue.None);
        }
        Point(e, end, mid, PointKind.Core, join);
        Check(e.PlacePlatform(mid + (width == 24 ? 0 : 100), mid, false) == RouteIssue.None);
        Check(e.AdoptPlan() == PlanIssue.None && e.Current.Plan.Routes.Count == 2);
        for (int i = 0; i < 2; i++) Check(e.SetGroup(0, i, i, 1, 48, 0) == PlanIssue.None);
        Check(e.Current.Plan.Routes[0].PositionAt(0).Y == mid - gap);
        return e.Current;
    }

    static Stage Single(StageDraft d, int route)
    {
        var e = new DraftEditor(d);
        if (d.Plan.Routes.Count == 2) Check(e.DeleteGroup(0, 1) == PlanIssue.None);
        Check(e.SetGroup(0, 0, route, 1, 48, 0) == PlanIssue.None);
        return new Stage(e.Current);
    }

    // Only the existing test fixture constructor is non-public. Buy the real roster entry.
    static Battle Armed(Stage map, int slot, int range, bool lockProbe = false)
    {
        var tower = Roster.Beacon;
        Battle b;
        if (range == tower.Range && !lockProbe) b = new Battle(map);
        else
        {
            var variant = Defender.Tower(tower.Id, range, tower.Interval, lockProbe ? 2 : tower.Stats.WindupTicks, tower.Stats.MaxHealth);
            Check(variant.Stats.AttackPower == tower.Stats.AttackPower && variant.Stats.CollisionRadius == tower.Stats.CollisionRadius);
            var ctor = typeof(Battle).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic,
                null, new[] { typeof(Stage), typeof(Defender[]) }, null);
            b = (Battle)ctor.Invoke(new object[] { map, new[] { variant } });
            Check(b.QuoteDeploy(slot, variant).Placement == PlacementIssue.Unlisted);
        }
        var quote = b.QuoteDeploy(slot, tower);
        Check(b.Deploy(slot, tower) && b.UnitAt(slot).Range == range && b.Balance == quote.Trade.Value.BalanceAfter);
        b.Start();
        return b;
    }

    record Result(int Start, int Hit, int Hits, int Leaks, Phase State, int End, int PaidBalance, int EndBalance);

    static Result Fight(Stage map, int slot, int range) => Run(Armed(map, slot, range), slot);

    static Result Run(Battle b, int slot)
    {
        int start = -1, first = -1, hits = 0, balance = b.Balance;
        var damage = new Dictionary<long, int>();
        b.Hit += (actor, target, amount) =>
        {
            damage[target.InstanceId] = damage.GetValueOrDefault(target.InstanceId) + amount;
            Check(actor == b.DeploymentAt(slot) && target is Runner && amount > 0 &&
                target.Stats.MaxHealth - target.Life == damage[target.InstanceId]);
            if (hits++ == 0) first = b.Tick;
        };
        while (b.State == Phase.Running)
        {
            Check(b.Tick < 2000);
            b.Step();
            if (start < 0 && (b.DeploymentAt(slot).Attack == AttackPhase.Windup || hits > 0)) start = b.Tick - 1;
        }
        // Simultaneous arrivals can exceed the remaining core health.
        int leaks = b.Spawned - b.Defeated - b.Runners.Count;
        Check(leaks >= 0 && b.Health == Math.Max(0, b.Map.Health - leaks));
        Check(hits == 0 || (start >= 0 && first >= start + b.UnitAt(slot).Stats.WindupTicks));
        return new Result(start, first, hits, leaks, b.State, b.Tick, balance, b.Balance);
    }

    static void Measure(StageDraft d, int slot, int length, int unique, int minimum, int[] expected)
    {
        var map = new Stage(d);
        var routes = map.Network.Routes;
        var edges = routes.SelectMany(r => r.Roads.Select((id, i) => (id, len: r.Offsets[i + 1] - r.Offsets[i])));
        int net = edges.Distinct().Sum(edge => edge.len);
        Check(net == unique && d.TravelTicks == 16);
        Console.WriteLine($"width={d.Width} unique={net} shared={routes.Sum(r => r.Length) - net}");
        for (int i = 0; i < routes.Count; i++)
        {
            var one = Single(d, i);
            var route = routes[i];
            var p = d.SitePosition(slot);
            int[] squares = Enumerable.Range(0, route.Length + 1).Select(a => p.DistanceSquared(route.PositionAt(a))).ToArray();
            Console.WriteLine($"lane={i} length={route.Length} min2={squares.Min()} min={Math.Sqrt(squares.Min()):F4}");
            Check(route.Length == length && squares.Min() == minimum);
            var empty = new Battle(one);
            empty.Start();
            int travel = route.TravelTime(d.TravelTicks);
            for (int t = 0; t < travel; t++)
            {
                empty.Step();
                if (t + 1 < travel) Check(empty.Runners.Single().Position.Equals(route.PositionAt((t + 1) * 100 / 16)));
            }
            Check(empty.Tick == travel && empty.Health == d.Health - 1 && empty.State != Phase.Running);
            foreach (int r in Ranges)
            {
                int count = squares.Count(s => s <= r * r);
                var ages = Enumerable.Range(0, travel).Where(t => squares[t * 100 / 16] <= r * r).ToArray();
                var result = Fight(one, slot, r);
                Console.WriteLine($"R{r} {count}/{squares.Length} ticks={ages.Length}/{travel} last={ages.LastOrDefault(-1)} {result}");
                Check(count == expected[Array.IndexOf(Ranges, r)] && result.Start == ages.FirstOrDefault(-1));
            }
        }
        foreach (int r in Ranges) Console.WriteLine($"full R{r} {Fight(map, slot, r)}");
    }
}
