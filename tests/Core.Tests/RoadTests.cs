using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Hxls.Content;
using Hxls.Simulation;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed class RoadTests
    {
        private static string Json => File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, "twinwake.json"));
        private static StageDraft Sample => StageDraft.Parse(Json);

        [Test]
        public void SharedSuffixAndSitesRoundTripAsReferences()
        {
            var draft = Sample;
            var copy = StageDraft.Parse(draft.CopyAs("local:copy").ToJson());
            Assert.That(copy.Id, Is.EqualTo("local:copy"));
            Assert.That(copy.CopyAs(draft.Id).ToJson(), Is.EqualTo(draft.ToJson()));
            Assert.That(draft.Route, Is.Empty);
            Assert.That(draft.UnitCount, Is.EqualTo(11));
            var net = new Stage(copy).Network;
            var north = net.Routes[0];
            var south = net.Routes[1];
            Assert.That(north.Nodes[0], Is.Not.EqualTo(south.Nodes[0]));
            Assert.That(north.Roads.Skip(3), Is.EqualTo(south.Roads.Skip(3)));
            Assert.That(net.Roads.Count, Is.EqualTo(9));
            Assert.That(net.Sites[0].Point, Is.EqualTo(north.Nodes[3]));
            Assert.That(net.Sites[0].Point, Is.EqualTo(south.Nodes[3]));
            Assert.That(net.Sites[0].Kind, Is.EqualTo(SiteKind.Ground));
            Assert.That(net.Sites.Skip(1).All(s => !net.Routes.Any(r => r.Nodes.Contains(s.Point))));
            Assert.That(north.Offsets, Is.EqualTo(new[] { 0, 240, 449, 691, 941, 1167, 1377 }));
            Assert.That(south.Length, Is.EqualTo(1388));
            Assert.That(north.PositionAt(691), Is.EqualTo(new MapPosition(675, 450)));
            Assert.That(north.PositionAt(751), Is.EqualTo(south.PositionAt(762)));
            Assert.That(north.PositionAt(north.Length), Is.EqualTo(net.Points[net.Core].Position));
            Assert.That(north.TravelTime(copy.TravelTicks), Is.EqualTo(207));
            Assert.Throws<NotSupportedException>(() => ((IList<int>)north.Roads).Clear());
            Assert.Throws<InvalidOperationException>(() => copy.WithRoute(new[] { 1, 2 }));
        }

        [TestCase("formatVersion", "4")]
        [TestCase("formatVersion", "1")]
        [TestCase("points[0].x", "49")]
        [TestCase("points[0].y", "851")]
        [TestCase("points[0].x", "1.5")]
        [TestCase("points[0].id", "'north\\n'")]
        [TestCase("points[1].id", "'north'")]
        [TestCase("points[1].x", "101")]
        [TestCase("roads[0].to", "'missing'")]
        [TestCase("roads[0].to", "'north'")]
        [TestCase("roads[0].id", "'s1'")]
        [TestCase("routes[0].roads[1]", "'s1'")]
        [TestCase("routes[0].roads[1]", "'undeclared'")]
        [TestCase("routes[0].roads", "[]")]
        [TestCase("core", "'spillway'")]
        [TestCase("sites[0].point", "'north'")]
        [TestCase("sites[0].kind", "'platform'")]
        [TestCase("sites[1].point", "'shoal'")]
        [TestCase("sites[0].kind", "'block'")]
        [TestCase("sites[1].kind", "'tower'")]
        [TestCase("sites[2].point", "'ridge'")]
        [TestCase("waves", "[]")]
        [TestCase("waves[0].groups[0].route", "'bad'")]
        [TestCase("waves[1].delay", "-1")]
        [TestCase("waves[0].groups[0].delay", "901")]
        [TestCase("waves[0].groups[0].count", "26")]
        [TestCase("waves[0].groups[0].interval", "0")]
        [TestCase("waves[0].groups", "[null]")]
        public void InvalidNetworksAreRejectedBeforeBattle(string path, string value)
        {
            var doc = JObject.Parse(Json);
            doc.SelectToken(path).Replace(JToken.Parse(value));
            Assert.Throws<InvalidDataException>(() => Stage.Parse(doc.ToString()));
            Assert.That(StageDraft.TryParse(doc.ToString(), out _), Is.False);
        }

        [Test]
        public void DragMovesBothRoadsAndTheGateAndPreservesTrialAndUndoHistory()
        {
            var original = Sample;
            var editor = new DraftEditor(original);
            int point = original.Network.Sites[0].Point;
            var running = new Battle(new Stage(editor.Current));
            editor.BeginMove(point);
            Assert.That(editor.MoveTo(691, 463, true), Is.EqualTo(RouteIssue.None));
            Assert.That(editor.Current.Network.Points[point].Position, Is.EqualTo(new MapPosition(650, 450)));
            Assert.That(editor.MoveTo(712, 436, false), Is.EqualTo(RouteIssue.None));
            editor.EndStroke();
            var modified = editor.Current;
            foreach (var route in modified.Network.Routes)
                Assert.That(route.PositionAt(route.Offsets[3]), Is.EqualTo(new MapPosition(712, 436)));
            Assert.That(modified.Network.Points[modified.Network.Sites[0].Point].Position.X, Is.EqualTo(712));
            Assert.That(running.Map.Network.Points[point].Position.X, Is.EqualTo(675));
            Assert.That(StageDraft.Parse(modified.ToJson()).ToJson(), Is.EqualTo(modified.ToJson()));
            editor.Undo();
            Assert.That(editor.Current, Is.SameAs(original));
            Assert.That(editor.CanUndo, Is.False);
            editor.BeginMove(point);
            Assert.That(editor.MoveTo(-1, 800, true), Is.EqualTo(RouteIssue.Outside));
            Assert.That(editor.MoveTo(645, 270, false), Is.EqualTo(RouteIssue.Overlap));
            editor.EndStroke();
            Assert.That(editor.Dirty, Is.False);
            editor.Redo();
            Assert.That(editor.Current, Is.SameAs(modified));
            editor.MarkSaved();
            editor.GroupSettings("Test", 1, 1, 2, 55, 9, 17, 4);
            Assert.That(editor.Current.UnitCount, Is.EqualTo(9));
            Assert.That(editor.Current.Network.Waves[1].Groups[0].Count, Is.EqualTo(4));
            Assert.That(editor.Current.Network.Waves[1].Groups[1].Delay, Is.EqualTo(9));
            Assert.That(editor.Current.Network.Waves[0].Count, Is.EqualTo(3));
            editor.Undo();
            Assert.That(editor.Dirty, Is.False);
        }

        [Test]
        public void SharedBendInsertionRewritesBothItinerariesOnceAndRemainsReversible()
        {
            var draft = Sample;
            var e = new DraftEditor(draft);
            int road = draft.Network.Routes[0].Roads[3];
            Assert.That(e.InsertBend(road, 805, 450, false), Is.EqualTo(RouteIssue.None));
            var net = e.Current.Network;
            Assert.That(net.Roads.Count, Is.EqualTo(10));
            Assert.That(net.Points.Count, Is.EqualTo(13));
            Assert.That(net.Routes[0].Roads.Skip(3), Is.EqualTo(net.Routes[1].Roads.Skip(3)));
            Assert.That(net.Routes.Select(r => r.Length), Is.EqualTo(new[] { 1377, 1388 }));
            int bend = net.Points.Count - 1;
            e.BeginMove(bend);
            Assert.That(e.MoveTo(805, 362, false), Is.EqualTo(RouteIssue.None));
            e.EndStroke();
            var reloaded = Stage.Parse(e.Current.ToJson());
            for (int i = 0; i < 2; i++)
            {
                var route = reloaded.Network.Routes[i];
                Assert.That(route.Length, Is.GreaterThan(net.Routes[i].Length));
                Assert.That(route.PositionAt(route.Offsets[4]), Is.EqualTo(new MapPosition(805, 362)));
            }
            Assert.That(e.RemoveBend(bend), Is.EqualTo(RouteIssue.None));
            Assert.That(e.Current.ToJson(), Is.EqualTo(draft.ToJson()));
            e.Undo();
            e.Undo();
            e.Undo();
            Assert.That(e.Dirty, Is.False);
            Assert.That(e.RemoveBend(net.Sites[0].Point), Is.EqualTo(RouteIssue.Protected));
            Assert.That(e.RemoveBend(net.Core), Is.EqualTo(RouteIssue.Protected));
            Assert.That(e.InsertBend(road, 805, 590, false), Is.EqualTo(RouteIssue.Overlap));
            Assert.That(e.CanRedo);
            Assert.That(e.InsertBend(road, 805, 459, true), Is.EqualTo(RouteIssue.None));
            Assert.That(e.Current.Network.Points[bend].Position, Is.EqualTo(new MapPosition(850, 450)));
        }

        [Test]
        public void SingleBranchChangesDoNotAlterTheOtherApproachOrSiteReferences()
        {
            var draft = Sample;
            var e = new DraftEditor(draft);
            int first = draft.Network.Routes[0].Nodes[1];
            Assert.That(e.RemoveBend(first), Is.EqualTo(RouteIssue.None));
            var replay = new Battle(Stage.Parse(e.Current.ToJson()));
            var n = replay.Map.Network;
            Assert.That(n.Routes[0].Roads.Count, Is.EqualTo(5));
            Assert.That(n.Routes[1].Length, Is.EqualTo(draft.Network.Routes[1].Length));
            Assert.That(n.Points[n.Sites[0].Point].Id, Is.EqualTo("junction"));
            Assert.That(n.Points[n.Core].Id, Is.EqualTo("harbor"));
            replay.Start();
            for (int i = 0; i < 500; i++) replay.Step();
            Assert.That(replay.Tick, Is.EqualTo(n.Routes[0].TravelTime(replay.Map.TravelTicks) + 100));
            Assert.That(replay.Tick, Is.LessThan(307));
        }

        [Test]
        public void RepeatedRoadReferencesExpandTogetherAndAreBounded()
        {
            var doc = JObject.Parse(Json);
            ((JArray)doc["roads"]).Add(new JObject { ["id"] = "back", ["from"] = "wharf", ["to"] = "north" });
            var sequence = (JArray)doc["routes"][0]["roads"];
            for (int i = 0; i < 21; i++)
            {
                sequence.Insert(1, "back");
                sequence.Insert(2, "n1");
            }
            var e = new DraftEditor(StageDraft.Parse(doc.ToString()));
            Assert.That(e.InsertBend(0, 200, 150, false), Is.EqualTo(RouteIssue.NoSpace));
            Assert.That(e.Dirty, Is.False);
            while (sequence.Count > 8) { sequence.RemoveAt(1); sequence.RemoveAt(1); }
            e = new DraftEditor(StageDraft.Parse(doc.ToString()));
            Assert.That(e.InsertBend(0, 200, 150, false), Is.EqualTo(RouteIssue.None));
            Assert.That(Stage.Parse(e.Current.ToJson()).Network.Routes[0].Roads.Count, Is.EqualTo(10));
        }

        // Keep the original Twinwake reference replay as an independent unit
        // loadout. The map itself cannot pick these two historical ranges.
        private static Battle OriginalBattle() => new Battle(new Stage(Sample),
            Defender.Tower(Roster.Beacon.Id, 205, 17), Defender.Tower(Roster.Watch.Id, 215, 17));

        private static Defender Original(int slot) => slot == 0 ? Roster.Snare :
            slot == 1 ? Roster.Beacon : Roster.Watch;

        [TestCase("", Phase.Defeat, 307, 0, 0, 0)]
        [TestCase("0", Phase.Defeat, 367, 0, 0, 2)]
        [TestCase("12", Phase.Defeat, 662, 8, 0, 0)]
        [TestCase("012", Phase.Victory, 592, 11, 3, 7)]
        [TestCase("210", Phase.Victory, 592, 11, 3, 7)]
        public void TwinwakeReplay(string slots, Phase phase, int tick, int defeated, int hp, int blocks)
        {
            var battle = OriginalBattle();
            Assert.That(battle.ToggleTower(0), Is.False);
            Assert.That(battle.Deploy(3, Roster.Snare), Is.False);
            Assert.That(battle.Withdraw(-1), Is.False);
            Assert.That(battle.Deploy(0, Roster.Snare));
            Assert.That(battle.Withdraw(0));
            foreach (char slot in slots) Assert.That(battle.Deploy(slot - '0', Original(slot - '0')));
            int shots = 0;
            battle.Shot += (site, runner) =>
            {
                Assert.That(site, Is.Not.Zero);
                var net = battle.Map.Network;
                var post = net.Sites[site];
                var pos = runner.Route.PositionAt(runner.RoadProgress / battle.Map.TravelTicks);
                Assert.That(pos.DistanceSquared(net.Points[post.Point].Position), Is.LessThanOrEqualTo(battle.UnitAt(site).Range * battle.UnitAt(site).Range));
                shots++;
            };
            battle.Start();
            Assert.That(battle.DeploymentOrder, Is.EqualTo(slots.Select(s => s - '0')));
            Assert.That(battle.QuoteWithdraw(0).Allowed, Is.EqualTo(slots.Contains('0')));
            for (int i = 0; i < tick - 1; i++) battle.Step();
            Assert.That(battle.State, Is.EqualTo(Phase.Running));
            battle.Step();
            battle.Step();
            Assert.That(battle.State, Is.EqualTo(phase));
            Assert.That(battle.Tick, Is.EqualTo(tick));
            Assert.That(battle.Health, Is.EqualTo(hp));
            Assert.That(battle.Defeated, Is.EqualTo(defeated));
            Assert.That(battle.Blocks, Is.EqualTo(blocks));
            if (phase == Phase.Victory) Assert.That(shots, Is.EqualTo(44));
        }

        [Test]
        public void SecondWaveWaitsForClearThenStaggersBothRoutes()
        {
            var battle = OriginalBattle();
            for (int i = 0; i < 3; i++) battle.Deploy(i, Original(i));
            battle.Start();
            var spawns = new List<string>();
            var held = new HashSet<string>();
            for (int tick = 0; tick < 592; tick++)
            {
                int count = battle.Spawned;
                battle.Step();
                foreach (var r in battle.Runners)
                {
                    if (r.Id > count) spawns.Add(tick + "/" + r.Route.Id);
                    if (r.HeldAt >= 0) held.Add(r.Route.Id);
                }
                Assert.That(battle.Runners.Count(r => r.HeldAt >= 0), Is.LessThanOrEqualTo(1));
            }
            Assert.That(battle.WaveStartTick, Is.EqualTo(247));
            Assert.That(held, Is.EquivalentTo(new[] { "north", "south" }));
            Assert.That(spawns, Is.EqualTo(new[] { "0/north", "50/north", "100/north",
                "247/north", "267/south", "309/north", "329/south", "371/north", "391/south", "433/north", "453/south" }));
        }

        [Test]
        public void SingleCapacityBlockReleasesOnTimeAndDoesNotReacquireTheSameArrival()
        {
            var doc = JObject.Parse(Json);
            var groups = (JArray)doc["waves"][1]["groups"];
            groups[0]["delay"] = 2;
            groups[1]["delay"] = 0;
            foreach (var group in groups) group["count"] = 1;
            doc["waves"] = new JArray(new JObject { ["delay"] = 0, ["groups"] = groups });
            var b = new Battle(Stage.Parse(doc.ToString()));
            b.Deploy(0, Roster.Snare);
            b.Start();
            for (int i = 0; i < 106; i++) b.Step();
            Assert.That(b.Runners[0].Route.Id, Is.EqualTo("south"));
            Assert.That(b.Runners[0].HeldAt, Is.Zero);
            Assert.That(b.Runners[1].HeldAt, Is.EqualTo(-1));
            Assert.That(b.Runners[0].RoadProgress, Is.EqualTo(702 * 15));
            for (int i = 0; i < 60; i++) b.Step();
            Assert.That(b.Runners[0].RoadProgress, Is.EqualTo(702 * 15));
            b.Step();
            Assert.That(b.Runners[0].HeldAt, Is.EqualTo(-1));
            Assert.That(b.Runners[0].RoadProgress, Is.EqualTo(702 * 15 + MapPosition.Scale));
            for (int i = 0; i < 200; i++) b.Step();
            Assert.That(b.State, Is.EqualTo(Phase.Victory));
            Assert.That(b.Health, Is.EqualTo(1));
            Assert.That(b.Blocks, Is.EqualTo(1));
        }
    }
}
