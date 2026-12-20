using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Hxls.Content;
using Hxls.Simulation;
using NUnit.Framework;
using static Hxls.Simulation.TutorialStep;

namespace Hxls.Tests
{
    public sealed class Step45BridgeTests
    {
        // Slots are zero-based. The ground site is authored before the platform.
        private const int Ground = 0, Platform = 1;
        private static readonly string[] Cards = { "base:guard", "base:beacon" };
        private static readonly string[] Notes =
        {
            "两溪汇入一座桥，先看南岸来敌。", "在桥北架塔，照亮桥面。", "守在桥上，让塔多打几次。",
            "看盾牌上的占用，再继续。", "查看守桥人的剩余耐久。"
        };

        private static StageDraft Draw()
        {
            var blank = StageDraft.BlankRoads("test:twin-brook", "双溪桥", 12, 9);
            Assert.That(blank.Sketch.Points, Is.Empty);
            Assert.That(blank.Sketch.Roads, Is.Empty);
            Assert.That(blank.Sites, Is.Empty);
            Assert.That(blank.Tutorial, Is.Null);
            Assert.That(blank.IsPlayable, Is.False);
            var edit = new DraftEditor(blank);

            int Place(int x, int y, int from = -1, PointKind kind = PointKind.Waypoint)
            {
                var issue = edit.PlacePoint(kind, x, y, true, out int index, from);
                Assert.That(issue, Is.EqualTo(RouteIssue.None), $"({x},{y}) from {from}");
                Assert.That(edit.Current.Sketch.Points[index].Position, Is.EqualTo(new MapPosition(x, y)));
                return index;
            }

            int a = Place(50, 150, kind: PointKind.Entrance);
            int n = Place(450, 150, a);
            int j = Place(450, 450, n);
            int g = Place(750, 450, j);
            int k = Place(1150, 450, g, PointKind.Core);
            int b = Place(50, 750, kind: PointKind.Entrance);
            int s = Place(450, 750, b);
            Assert.That(edit.Connect(s, j), Is.EqualTo(RouteIssue.None));
            Assert.That(edit.StartManualSites(false), Is.EqualTo(RouteIssue.None));
            Assert.That(edit.Current.Sites, Is.Empty);
            Assert.That(edit.PlaceGround(g), Is.EqualTo(RouteIssue.None));
            Assert.That(edit.PlacePlatform(850, 350, true), Is.EqualTo(RouteIssue.None));

            var suggested = edit.Current.Plan;
            Assert.That(suggested.IsCustom, Is.False);
            Assert.That(suggested.Routes, Has.Count.EqualTo(2));
            Assert.That(suggested.Routes[0].Nodes, Is.EqualTo(new[] { a, n, j, g, k }));
            Assert.That(suggested.Routes[1].Nodes, Is.EqualTo(new[] { b, s, j, g, k }));
            Assert.That(edit.AdoptPlan(), Is.EqualTo(PlanIssue.None));
            Assert.That(edit.SetWaveDelay(0, 0), Is.EqualTo(PlanIssue.None));
            Assert.That(edit.SetGroup(0, 0, 0, 2, 96, 0), Is.EqualTo(PlanIssue.None));
            Assert.That(edit.SetGroup(0, 1, 1, 2, 96, 48), Is.EqualTo(PlanIssue.None));
            Assert.That(edit.SetRules(210, Cards), Is.EqualTo(StageRuleIssue.None));
            var sketch = edit.Current.Sketch;
            var result = edit.SetTutorial(sketch.Points[b].Id, sketch.Points[k].Id,
                sketch.Sites[Platform].Id, sketch.Sites[Ground].Id,
                Notes[0], Notes[1], Notes[2], Notes[3], Notes[4], out var field);
            Assert.That(result, Is.EqualTo(TutorialEditIssue.None), field);
            Assert.That(edit.Current.IsPlayable);
            return edit.Current;
        }

        // Check the graph against the original drawing through both saves and the repair.
        private static void CheckDocument(StageDraft draft, StageDraft original, int balance)
        {
            Assert.That((draft.Id, draft.Title, draft.Width, draft.Height, draft.TravelTicks, draft.Health),
                Is.EqualTo(("test:twin-brook", "双溪桥", 12, 9, 16, 3)));
            var graph = draft.Sketch;
            var drawn = original.Sketch;
            Assert.That(graph.AutomaticSites || graph.AutomaticPlan, Is.False);
            Assert.That(graph.Points, Is.EqualTo(drawn.Points));
            Assert.That(graph.Roads, Is.EqualTo(drawn.Roads));
            Assert.That(graph.Sites, Is.EqualTo(drawn.Sites));
            Assert.That(graph.Points.Select(p => (p.Position.X, p.Position.Y)), Is.EqualTo(new[]
            {
                (50, 150), (450, 150), (450, 450), (750, 450), (1150, 450), (50, 750), (450, 750), (850, 350)
            }));
            Assert.That(graph.Roads.Select(r => (r.From, r.To)),
                Is.EqualTo(new[] { (0, 1), (1, 2), (2, 3), (3, 4), (5, 6), (6, 2) }));
            Assert.That(graph.Entrances, Is.EqualTo(new[] { 0, 5 }));
            Assert.That(graph.Core, Is.EqualTo(4));
            Assert.That(graph.Sites.Select(s => (s.Kind, s.Point, s.OnRoad)),
                Is.EqualTo(new[] { (SiteKind.Ground, 3, false), (SiteKind.Platform, 7, false) }));
            var plan = draft.Plan;
            Assert.That(plan.Routes.Select(r => (r.Id, r.Name)),
                Is.EqualTo(original.Plan.Routes.Select(r => (r.Id, r.Name))));
            Assert.That(plan.Routes[0].Roads, Is.EqualTo(new[] { 0, 1, 2, 3 }));
            Assert.That(plan.Routes[1].Roads, Is.EqualTo(new[] { 4, 5, 2, 3 }));
            var wave = plan.Waves.Single();
            Assert.That(wave.Delay, Is.Zero);
            Assert.That(wave.Groups.Select(g => (g.Route, g.Count, g.Interval, g.Delay, g.Pattern, g.EnemyId)),
                Is.EqualTo(new[] { (0, 2, 96, 0, SpawnPattern.Single, "base:raider"),
                    (1, 2, 96, 48, SpawnPattern.Single, "base:raider") }));
            Assert.That(wave.Departures.Select(d => (d.Route, d.Tick, d.Lateral, d.EnemyId)), Is.EqualTo(new[]
            {
                (0, 0, 0, "base:raider"), (1, 48, 0, "base:raider"),
                (0, 96, 0, "base:raider"), (1, 144, 0, "base:raider")
            }));
            Assert.That(draft.Rules.InitialBalance, Is.EqualTo(balance));
            Assert.That(draft.Rules.DefenderIds, Is.EqualTo(Cards));
            var t = draft.Tutorial;
            Assert.That((t.EntryId, t.CoreId, t.PlatformSiteId, t.GroundSiteId),
                Is.EqualTo((graph.Points[5].Id, graph.Points[4].Id, graph.Sites[Platform].Id, graph.Sites[Ground].Id)));
            Assert.That(new[] { t.Briefing, t.Beacon, t.Guard, t.Block, t.Summary }, Is.EqualTo(Notes));
        }

        private static StageDraft Reopen(StageDraft draft)
        {
            Assert.That(StageDraft.TryParse(draft.ToJson(), out var copy, out int version, out var error),
                Is.True, $"{error?.Code} {error?.FieldPath}");
            Assert.That(version, Is.EqualTo(9));
            Assert.That(copy, Is.Not.SameAs(draft));
            Assert.That(copy.Tutorial, Is.Not.SameAs(draft.Tutorial));
            return copy;
        }

        private static Stage RepairedMap()
        {
            var original = Draw();
            CheckDocument(original, original, 210);
            var edit = new DraftEditor(original);
            Assert.That(edit.SetRules(119, Cards), Is.EqualTo(StageRuleIssue.None));
            var pending = Reopen(edit.Current);
            foreach (var draft in new[] { edit.Current, pending })
            {
                CheckDocument(draft, original, 119);
                var problem = DraftDiagnostics.Inspect(draft).Single();
                Assert.That((problem.Code, problem.FieldPath),
                    Is.EqualTo((DraftProblemCode.TutorialBalance, "rules.initialBalance")));
                Assert.That(draft.IsPlayable, Is.False);
                Assert.Throws<InvalidDataException>(() => new Stage(draft));
            }

            var diagnostic = DraftDiagnostics.Inspect(pending).Single();
            TestContext.Out.WriteLine($"pending v9 balance={pending.Rules.InitialBalance} playable={pending.IsPlayable} " +
                $"{diagnostic.Code} {diagnostic.FieldPath}");
            var repair = new DraftEditor(pending);
            Assert.That(repair.SetRules(210, pending.Rules.DefenderIds), Is.EqualTo(StageRuleIssue.None));
            CheckDocument(repair.Current, original, 210);
            var saved = Reopen(repair.Current);
            CheckDocument(saved, original, 210);
            Assert.That(DraftDiagnostics.Inspect(saved), Is.Empty);
            Assert.That(saved.IsPlayable);
            return new Stage(saved);
        }

        [Test]
        public void BlankSketchSurvivesPendingAndRepairedV9Saves()
        {
            var map = RepairedMap();
            var net = map.Network;
            Assert.That(map.UnitCount, Is.EqualTo(4));
            var t = map.Tutorial;
            TestContext.Out.WriteLine($"v9 {map.Id} {map.Title} points={net.Points.Count} roads={net.Roads.Count} " +
                $"B={t.EntryId} K={t.CoreId} P={t.PlatformSiteId} G={t.GroundSiteId} balance={map.Rules.InitialBalance}");
            foreach (var d in net.Waves.Single().Departures)
                TestContext.Out.WriteLine($"entry={net.Points[net.Routes[d.Route].Nodes[0]].Id} " +
                    $"route={net.Routes[d.Route].Id} tick={d.Tick} {d.EnemyId} lateral={d.Lateral}");
        }

        private static IEnumerable<string> State(Battle b)
        {
            static string Actor(Combatant c) => $"#{c.InstanceId} hp={c.Life} xy={c.Position.X},{c.Position.Y} " +
                $"attack={c.Attack} ready={c.ReadyTick} impact={c.ImpactTick} target={c.TargetInstanceId}";
            yield return $"tick={b.Tick} phase={b.State} core={b.Health} balance={b.Balance} next={b.NextIncomeTick}";
            yield return $"wave={b.WaveIndex}@{b.WaveStartTick} spawned={b.Spawned} defeated={b.Defeated} blocks={b.Blocks}";
            foreach (int slot in b.DeploymentOrder)
            {
                var d = b.DeploymentAt(slot);
                yield return $"slot={slot} {d.Unit.Id} {Actor(d)} occupant={d.Occupant?.InstanceId}";
            }
            foreach (var r in b.Runners)
                yield return $"runner={r.Id} {r.EnemyId} {Actor(r)} route={r.Route.Id} lateral={r.Lateral} " +
                    $"progress={r.RoadProgress} advance={r.LastAdvance} previous={r.PreviousPosition.X},{r.PreviousPosition.Y} held={r.HeldAt}";
        }

        // Copy callback values immediately. A killed target can disappear before Step returns.
        private sealed class Trace
        {
            public readonly List<string> Events = new List<string>();
            private readonly List<(int Tick, long Target)> windups = new List<(int, long)>();
            private readonly List<(int Completed, long Held)> blocks = new List<(int, long)>();
            public readonly List<(int Tick, long From, long To, int Damage)> Hits =
                new List<(int, long, long, int)>();
            public readonly List<(int Tick, long Id, string Route)> Spawns = new List<(int, long, string)>();
            private readonly Battle battle;

            public Trace(Battle b)
            {
                battle = b;
                b.DeploymentChanged += (change, old, current) =>
                    Events.Add($"{b.Tick} {change} {old?.InstanceId}->{current?.InstanceId} slot={current?.Slot} balance={b.Balance}");
                b.Shot += (slot, victim) => Events.Add($"{b.Tick} shot slot={slot} victim={victim.InstanceId} hp={victim.Life}");
                b.Hit += (source, target, damage) =>
                {
                    Hits.Add((b.Tick, source.InstanceId, target.InstanceId, damage));
                    Events.Add($"{b.Tick} hit {source.InstanceId}->{target.InstanceId} damage={damage} hp={target.Life}");
                };
            }

            public void Step()
            {
                int tick = battle.Tick, before = battle.Spawned, held = battle.Blocks;
                var tower = battle.DeploymentAt(Platform);
                bool winding = tower?.Attack == AttackPhase.Windup;
                int firstEvent = Events.Count;
                battle.Step();
                // No spawn callback. These entrants survive their first move on this map.
                foreach (var r in battle.Runners.Where(r => r.Id > before))
                {
                    Spawns.Add((tick, r.InstanceId, r.Route.Id));
                    Events.Insert(firstEvent++, $"spawn tick={tick} #{r.InstanceId} route={r.Route.Id} {r.EnemyId} lateral={r.Lateral}");
                    Assert.That((r.EnemyId, r.Lateral), Is.EqualTo(("base:raider", 0)));
                }
                Assert.That(Spawns.Count, Is.EqualTo(battle.Spawned), $"departures at {tick}");
                if (!winding && tower?.Attack == AttackPhase.Windup)
                    windups.Add((tick, tower.TargetInstanceId.Value));
                if (battle.Blocks != held)
                {
                    var occupant = battle.DeploymentAt(Ground).Occupant;
                    Assert.That(occupant.HeldAt, Is.EqualTo(Ground), $"block at {battle.Tick}");
                    blocks.Add((battle.Tick, occupant.InstanceId));
                }
            }

            public void CheckDepartures()
            {
                var routes = battle.Map.Network.Routes;
                Assert.That(Spawns.Select(s => (s.Tick, s.Route)), Is.EqualTo(new[]
                    { (0, routes[0].Id), (48, routes[1].Id), (96, routes[0].Id), (144, routes[1].Id) }));
                TestContext.Out.WriteLine("Spawns (tick, instance, route) " + string.Join(" ", Spawns));
            }

            public void CheckHits(Deployment tower, Deployment guard)
            {
                var ranged = Hits.Where(h => h.From == tower.InstanceId).ToArray();
                var melee = Hits.Where(h => h.From == guard.InstanceId).ToArray();
                var incoming = Hits.Where(h => h.To == guard.InstanceId).ToArray();
                Assert.That((Hits.Count, ranged.Length, melee.Length, incoming.Length), Is.EqualTo((20, 12, 4, 4)));
                Assert.That(Hits.All(h => h.Damage == 1));
                Assert.That((windups.First().Tick, ranged.First().Tick, melee.First().Tick), Is.EqualTo((148, 150, 183)));
                Assert.That(windups.Select(w => (w.Tick + tower.Stats.WindupTicks, w.Target)),
                    Is.EqualTo(ranged.Select(h => (h.Tick, h.To))));
                Assert.That(blocks.Select(x => x.Held), Is.EqualTo(Spawns.Select(s => s.Id)));
                Assert.That(guard.Stats.MaxHealth - guard.Life, Is.EqualTo(incoming.Sum(h => h.Damage)));
                foreach (var spawn in Spawns)
                {
                    var shots = ranged.Where(h => h.To == spawn.Id).ToArray();
                    var blows = melee.Where(h => h.To == spawn.Id).ToArray();
                    var counters = incoming.Where(h => h.From == spawn.Id).ToArray();
                    Assert.That((shots.Length, blows.Length, counters.Length), Is.EqualTo((3, 1, 1)), $"#{spawn.Id}");
                    Assert.That(shots.Concat(blows).Sum(h => h.Damage), Is.EqualTo(EnemyCatalog.Raider.Stats.MaxHealth));
                    var starts = windups.Where(w => w.Target == spawn.Id).Select(w => w.Tick);
                    int contact = blocks.Single(x => x.Held == spawn.Id).Completed;
                    TestContext.Out.WriteLine($"#{spawn.Id} {spawn.Route} tower windup={string.Join(",", starts)} " +
                        $"block completed={contact} hit ticks tower={string.Join(",", shots.Select(h => h.Tick))} " +
                        $"guard={blows.Single().Tick} enemy={counters.Single().Tick}");
                }
            }
        }

        private static void Open(Battle battle)
        {
            var actions = battle.Actions;
            var lesson = battle.Tutorial;
            Assert.That(battle.DeploymentOrder, Is.Empty);
            Assert.That(actions.OpeningIntelViewed, Is.False);
            if (lesson != null)
            {
                Assert.That(lesson.Plan, Is.SameAs(battle.Map.Tutorial));
                Assert.That(lesson.Step, Is.EqualTo(Briefing));
                Assert.That(actions.AdvanceTutorial(Briefing).Accepted);
                Assert.That(lesson.Step, Is.EqualTo(Intel));
                Assert.That(actions.ConfirmStart().Issue, Is.EqualTo(PlayerActionIssue.IntelRequired));
            }
            var all = actions.ViewIntel(0);
            Assert.That(all.Accepted);
            Assert.That((all.Intel.Count, all.Intel.Groups.Count), Is.EqualTo((4, 2)));
            var south = actions.ViewIntel(0, battle.Map.Tutorial.EntryId);
            Assert.That(south.Accepted);
            Assert.That((south.Intel.WaveTotal, south.Intel.Count), Is.EqualTo((4, 2)));
            Assert.That(south.Intel.Groups.Single().Route, Is.SameAs(battle.Map.Network.Routes[1]));
            // The caller owns the panel. Viewing intel by itself cannot start the wave.
            battle.Step();
            Assert.That((battle.State, battle.Tick, battle.Spawned), Is.EqualTo((Phase.Planning, 0, 0)));
            if (lesson != null) Assert.That(lesson.Step, Is.EqualTo(Start));
            Assert.That(actions.ConfirmStart().Accepted);
            Assert.That(battle.State, Is.EqualTo(Phase.Running));
        }

        private static Deployment Buy(Battle b, int slot, Defender card, int before, int after)
        {
            Assert.That(b.Balance, Is.EqualTo(before));
            var purchase = b.Actions.Deploy(slot, card);
            Assert.That(purchase.Accepted, Is.True, $"{b.Tick} {card.Id} {purchase.Issue}");
            var placed = b.DeploymentAt(slot);
            Assert.That(purchase.Change, Is.EqualTo(DeploymentChange.Placed));
            Assert.That(purchase.InstanceId, Is.EqualTo(placed.InstanceId));
            Assert.That(purchase.SiteId, Is.EqualTo(b.Map.Network.Sites[slot].Id));
            Assert.That(placed.Unit, Is.SameAs(card));
            Assert.That(purchase.Quote.Value.Trade.Value.BalanceDelta, Is.EqualTo(after - before));
            Assert.That(b.Balance, Is.EqualTo(after));
            if (b.Tutorial != null)
                TestContext.Out.WriteLine($"tick={b.Tick} {purchase.SiteId} {card.Id} #{placed.InstanceId} " +
                    $"balance={before}->{b.Balance} step={b.Tutorial.Step}");
            return placed;
        }

        private static void CheckStop(Battle guided, TutorialStep expected)
        {
            Assert.That(guided.Tutorial.Step, Is.EqualTo(expected), $"tick={guided.Tick}");
            Assert.That(guided.Tutorial.PausesClock && !guided.PlayerPaused);
            var frozen = State(guided).ToArray();
            guided.Step();
            Assert.That(State(guided), Is.EqualTo(frozen), $"paused at {expected}");
            Assert.That(guided.Tutorial.Step, Is.EqualTo(expected));
        }

        [Test]
        public void SamePurchasesMatchEveryStepThroughVictoryAndRetry()
        {
            var map = RepairedMap();
            var free = new Battle(map);
            var guided = Battle.CreateTutorial(map);
            Assert.That(free.Tutorial, Is.Null);
            Assert.That(free.Actions.RequiresOpeningIntel, Is.False);
            var normal = new Trace(free);
            var lesson = new Trace(guided);

            void Compare(string boundary)
            {
                string where = $"{boundary} completed={free.Tick}";
                Assert.That(State(guided), Is.EqualTo(State(free)), $"state {where}");
                Assert.That(lesson.Events, Is.EqualTo(normal.Events), $"events {where}");
                normal.Events.Clear();
                lesson.Events.Clear();
            }

            Compare("planning");
            Open(guided);
            Assert.That(free.State, Is.EqualTo(Phase.Planning));
            Open(free);
            Compare("start");
            var t = guided.Tutorial;
            var actions = guided.Actions;
            CheckStop(guided, PlaceBeacon);
            Assert.That(actions.SelectSite(Ground).Accepted);
            Assert.That(actions.Deploy(Ground, Roster.Beacon).Quote.Value.Placement, Is.EqualTo(PlacementIssue.WrongTerrain));
            Assert.That(actions.Deploy(Ground, Roster.Guard).Quote.Value.Placement, Is.EqualTo(PlacementIssue.TutorialLocked));
            Assert.That(actions.CancelSelection(Ground).Accepted);
            Assert.That(actions.SelectSite(Platform).Accepted);
            Assert.That(actions.CancelSelection(Platform).Accepted);
            Assert.That(t.BeaconInstanceId, Is.Null);
            Assert.That(t.GuardInstanceId, Is.Null);
            CheckStop(guided, PlaceBeacon);
            Compare("wrong selection and cancel");

            Assert.That(guided.Tick, Is.Zero);
            var tower = Buy(guided, Platform, Roster.Beacon, 210, 90);
            Buy(free, Platform, Roster.Beacon, 210, 90);
            Assert.That(t.BeaconInstanceId, Is.EqualTo(tower.InstanceId));
            Assert.That(actions.Deploy(Ground, Roster.Guard).Quote.Value.Issue, Is.EqualTo(TradeIssue.InsufficientFunds));
            Assert.That(t.GuardInstanceId, Is.Null);
            Assert.That(t.Step, Is.EqualTo(WaitForFunds));
            Compare("tower and shortfall");

            Deployment guard = null;
            int steps = 0, contact = -1;
            while (free.State == Phase.Running)
            {
                Assert.That(steps, Is.LessThan(1000), "No terminal outcome");
                Assert.That(guided.IsPaused, Is.False, $"tick={steps}");
                normal.Step();
                lesson.Step();
                Compare("step");
                steps++;
                Assert.That(guided.Tick, Is.EqualTo(steps));

                if (guard == null)
                {
                    if (!free.QuoteDeploy(Ground, Roster.Guard).Allowed)
                    {
                        Assert.That((guided.Balance, t.Step), Is.EqualTo((90, WaitForFunds)), $"tick={steps}");
                        continue;
                    }
                    CheckStop(guided, PlaceGuard);
                    Assert.That(guided.Tick, Is.EqualTo(30));
                    guard = Buy(guided, Ground, Roster.Guard, 100, 0);
                    Buy(free, Ground, Roster.Guard, 100, 0);
                    Assert.That(t.GuardInstanceId, Is.EqualTo(guard.InstanceId));
                    Compare("guard");
                }

                if (contact < 0 && free.DeploymentAt(Ground).Occupant != null)
                {
                    contact = guided.Tick;
                    CheckStop(guided, ExplainBlock);
                    Assert.That((guided.Blocks, t.Guard.Occupied, t.Guard.Capacity), Is.EqualTo((1, 1, 1)));
                    Assert.That(guard.Occupant.InstanceId, Is.EqualTo(lesson.Spawns.First().Id));
                    Assert.That(guard.Occupant.HeldAt, Is.EqualTo(Ground));
                    Assert.That(guard.Occupant.Position, Is.EqualTo(guard.Position));
                    Assert.That(actions.AdvanceTutorial(ExplainBlock).Accepted);
                    Compare("resume");
                }
                if (guided.State == Phase.Running)
                    Assert.That(t.Step, Is.EqualTo(contact < 0 ? WaitForBlock : Observe), $"tick={steps}");
            }

            Assert.That((contact, steps, guided.State), Is.EqualTo((160, 338, Phase.Victory)));
            Assert.That((guided.Health, guided.Defeated, guided.Blocks, guard.Life, guided.Balance),
                Is.EqualTo((3, 4, 4, 6, 100)));
            lesson.CheckDepartures();
            lesson.CheckHits(tower, guard);
            TestContext.Out.WriteLine($"guard #{guard.InstanceId} hp={guard.Life} first block={contact} compared={steps} " +
                string.Join(" ", State(guided).Take(2)));
            Assert.That(guided.DeploymentAt(Ground), Is.SameAs(guard));
            Assert.That((t.Guard.InstanceId, t.Guard.Life, t.Guard.Occupied), Is.EqualTo((guard.InstanceId, 6, 0)));
            Assert.That(actions.Withdraw(Ground).Quote.Value.Issue, Is.EqualTo(TradeIssue.BattleEnded));
            Assert.That(actions.InspectGuard(Ground, tower.InstanceId).Issue, Is.EqualTo(PlayerActionIssue.WrongTarget));
            Assert.That(actions.InspectGuard(Platform, guard.InstanceId).Issue, Is.EqualTo(PlayerActionIssue.WrongTarget));
            Assert.That(actions.AdvanceTutorial(Summary).Accepted, Is.False);
            Assert.That(t.Step, Is.EqualTo(InspectGuard));
            Assert.That(t.ResultReleased, Is.False);
            var inspected = actions.InspectGuard(Ground, guard.InstanceId);
            Assert.That(inspected.Accepted);
            Assert.That(inspected.InstanceId, Is.EqualTo(guard.InstanceId));
            Assert.That((t.Step, t.ResultReleased), Is.EqualTo((Summary, false)));
            Assert.That(actions.AdvanceTutorial(Summary).Accepted);
            Assert.That(actions.AdvanceTutorial(Summary).Accepted, Is.False);
            Assert.That((t.Step, t.ResultReleased), Is.EqualTo((Completed, true)));
            guided.Step();
            Compare("read-only result");
            CheckRetry(guided, guard.InstanceId);
        }

        private static void CheckRetry(Battle b, long oldId)
        {
            var stale = b.Actions;
            b.Reset();
            var t = b.Tutorial;
            Assert.That((b.State, b.Tick, b.Balance, b.Blocks, b.Spawned), Is.EqualTo((Phase.Planning, 0, 210, 0, 0)));
            Assert.That((t.Step, t.ResultReleased), Is.EqualTo((Briefing, false)));
            Assert.That(t.BeaconInstanceId, Is.Null);
            Assert.That(t.GuardInstanceId, Is.Null);
            Assert.That(stale.AdvanceTutorial(Summary).Issue, Is.EqualTo(PlayerActionIssue.StaleRun));

            void UntilStop()
            {
                for (int i = 0; i < 1000 && b.State == Phase.Running && !b.IsPaused; i++) b.Step();
            }

            Open(b);
            Buy(b, Platform, Roster.Beacon, 210, 90);
            UntilStop();
            CheckStop(b, PlaceGuard);
            var current = Buy(b, Ground, Roster.Guard, 100, 0);
            UntilStop();
            CheckStop(b, ExplainBlock);
            Assert.That(b.Actions.AdvanceTutorial(ExplainBlock).Accepted);
            UntilStop();
            Assert.That((b.State, b.Tick, t.Step), Is.EqualTo((Phase.Victory, 338, InspectGuard)));
            Assert.That(current.InstanceId, Is.Not.EqualTo(oldId));
            Assert.That(stale.InspectGuard(Ground, current.InstanceId).Issue, Is.EqualTo(PlayerActionIssue.StaleRun));
            Assert.That(b.Actions.InspectGuard(Ground, oldId).Issue, Is.EqualTo(PlayerActionIssue.WrongTarget));
            Assert.That(t.ResultReleased, Is.False);
            Assert.That(b.Actions.InspectGuard(Ground, current.InstanceId).Accepted);
            Assert.That(b.Actions.AdvanceTutorial(Summary).Accepted);
            Assert.That(t.ResultReleased);
            TestContext.Out.WriteLine($"retry previous=#{oldId} current=#{current.InstanceId} {t.Step}");
        }

        [Test]
        public void EmptyFieldLosesOnThirdArrival()
        {
            var b = new Battle(RepairedMap());
            var trace = new Trace(b);
            Assert.That(b.Actions.ConfirmStart().Accepted);
            var losses = new List<(int Tick, int Health)>();
            for (int i = 0; i < 1000 && b.State == Phase.Running; i++)
            {
                int health = b.Health;
                trace.Step();
                if (b.Health < health) losses.Add((b.Tick, b.Health));
                foreach (var r in b.Runners)
                {
                    int age = b.Tick - trace.Spawns[r.Id - 1].Tick;
                    Assert.That(r.RoadProgress, Is.EqualTo(age * 100), $"tick={b.Tick} #{r.InstanceId}");
                    Assert.That(r.Position, Is.EqualTo(r.Route.PositionAt(age * 100 / 16)));
                }
            }
            trace.CheckDepartures();
            Assert.That(losses, Is.EqualTo(new[] { (224, 2), (272, 1), (320, 0) }));
            Assert.That((b.State, b.Tick, b.Defeated, b.Blocks), Is.EqualTo((Phase.Defeat, 320, 0, 0)));
            Assert.That(b.Runners.Single().InstanceId, Is.EqualTo(trace.Spawns.Last().Id));
            Assert.That(b.DeploymentOrder, Is.Empty);
            Assert.That(trace.Hits, Is.Empty);
            TestContext.Out.WriteLine($"{b.State} (completed, health) {string.Join(" ", losses)}");
        }

        [Test]
        public void ReopenedRoutesSeparateSpatialCoverageFromUnblockedTime()
        {
            var map = RepairedMap();
            var net = map.Network;
            var ground = net.SitePosition(Ground);
            var platform = net.SitePosition(Platform);
            Assert.That(ground.DistanceSquared(platform), Is.EqualTo(20000));
            int Length(int road)
            {
                var edge = net.Roads[road];
                var a = net.Points[edge.From].Position;
                var b = net.Points[edge.To].Position;
                return (int)Math.Sqrt(a.DistanceSquared(b));
            }

            var north = net.Routes[0].Roads;
            var south = net.Routes[1].Roads;
            Assert.That(north.Intersect(south).Sum(Length), Is.EqualTo(700));
            Assert.That(north.Union(south).Sum(Length), Is.EqualTo(2100));
            int speed = EnemyCatalog.Raider.Stats.MoveSpeed;
            Assert.That((MapPosition.Scale, Battle.TickRate, speed, Roster.Beacon.Range), Is.EqualTo((100, 30, 100, 205)));
            for (int i = 0; i < net.Routes.Count; i++)
            {
                var route = net.Routes[i];
                var stop = net.StopsOn(i).Single();
                Assert.That((route.Length, stop.Site, stop.Distance), Is.EqualTo((1400, Ground, 1000)));
                var positions = Enumerable.Range(0, route.Length + 1).Select(s => route.PositionAt(s)).ToArray();
                Assert.That(positions[stop.Distance], Is.EqualTo(ground));
                Assert.That(positions.Min(p => p.DistanceSquared(ground)), Is.Zero);
                Assert.That(positions.Min(p => p.DistanceSquared(platform)), Is.EqualTo(10000));
                int travel = (route.Length * map.TravelTicks + speed - 1) / speed;
                Assert.That(travel, Is.EqualTo(224));
                Assert.That(route.TravelTime(map.TravelTicks), Is.EqualTo(travel));

                // Endpoints count in space. Movement starts at age zero and ends before age 224.
                void Measure(int radius, int first, int last, int enter, int exit)
                {
                    bool Inside(int s) => positions[s].DistanceSquared(platform) <= radius * radius;
                    var covered = Enumerable.Range(0, positions.Length).Where(Inside).ToArray();
                    var ages = Enumerable.Range(0, travel).Where(age => Inside(age * speed / map.TravelTicks)).ToArray();
                    string label = $"{route.Id} radius={radius}";
                    Assert.That(covered, Is.EqualTo(Enumerable.Range(first, last - first + 1)), label);
                    Assert.That(ages, Is.EqualTo(Enumerable.Range(enter, exit - enter + 1)), label);
                    TestContext.Out.WriteLine($"{label} s={covered.First()}..{covered.Last()} {covered.Length}/{positions.Length} " +
                        $"age={ages.First()}..{ages.Last()} {ages.Length}/{travel} steps {ages.Length / (double)Battle.TickRate:F2}s");
                }

                Measure(Roster.Beacon.Range, 922, 1278, 148, 204);
                Measure(360, 755, 1400, 121, 223);
                Measure(600, i == 0 ? 235 : 353, 1400, i == 0 ? 38 : 57, 223);
                Measure(700, i == 0 ? 130 : 226, 1400, i == 0 ? 21 : 37, 223);
            }
        }
    }
}
