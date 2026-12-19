using System;
using System.IO;
using System.Linq;
using Hxls.Content;
using Hxls.Simulation;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed class DeploymentTests
    {
        private static StageDraft Load(string file = "tidegate") => StageDraft.Parse(File.ReadAllText(
            Path.Combine(TestContext.CurrentContext.TestDirectory, file + ".json")));

        [Test]
        public void APlayerOwnsTheLoadoutAndCanReplaceOrWithdrawDuringBattle()
        {
            var draft = Load();
            var json = draft.ToJson();
            var stage = new Stage(draft);
            var a = new Battle(stage);
            var b = new Battle(stage);
            Assert.That(a.UnitAt(0), Is.Null);
            Assert.That(a.Deploy(-1, Roster.Snare) || a.Deploy(2, Roster.Guard) || a.Deploy(0, null), Is.False);
            Assert.That(a.Deploy(0, Roster.Beacon) || a.Deploy(1, Roster.Guard), Is.False);
            Assert.That(a.Deploy(0, Roster.Snare));
            Assert.That(a.Deploy(1, Roster.Watch));
            Assert.That(a.Deploy(0, Roster.Guard));
            Assert.That(a.Deploy(1, Roster.Beacon));
            Assert.That(a.Deploy(1, Roster.Beacon) || a.Deploy(0, Roster.Beacon), Is.False);
            Assert.That(a.UnitAt(0), Is.SameAs(Roster.Guard));
            Assert.That(a.DeploymentOrder, Is.EqualTo(new[] { 0, 1 }));
            Assert.That(a.Withdraw(0));
            Assert.That(a.Withdraw(0), Is.False);
            Assert.That(a.UnitAt(0), Is.Null);
            Assert.That(a.Deploy(0, Roster.Snare));
            Assert.That(a.DeploymentOrder, Is.EqualTo(new[] { 1, 0 }));
            a.Start();
            Assert.That(a.Withdraw(1));
            Assert.That(a.Deploy(0, Roster.Guard));
            Assert.That(a.Balance, Is.EqualTo(210));
            a.SetPaused(true);
            Assert.That(a.Deploy(1, Roster.Beacon));
            Assert.That(a.DeploymentOrder, Is.EqualTo(new[] { 0, 1 }));
            a.SetPaused(false);
            while (a.State == Phase.Running && a.Tick < 600) a.Step();
            Assert.That(a.State, Is.EqualTo(Phase.Victory));
            Assert.That(a.Withdraw(1) || a.Deploy(0, Roster.Snare), Is.False);
            Assert.That(b.Balance, Is.EqualTo(400));
            Assert.That(b.UnitAt(0), Is.Null);
            Assert.That(b.DeploymentOrder, Is.Empty);
            Assert.That(draft.ToJson(), Is.EqualTo(json));
        }

        [TestCase("tidegate")]
        [TestCase("twinwake")]
        public void VersionTwoPositionsSurviveButCannotDictateTheLoadout(string name)
        {
            var original = Load(name);
            var doc = JObject.Parse(original.ToJson());
            doc["formatVersion"] = 2;
            foreach (var site in doc["sites"])
            {
                if ((string)site["kind"] == "ground")
                {
                    site["kind"] = "block";
                    site["holdTicks"] = 125;
                }
                else site["range"] = 450;
            }
            Assert.That(StageDraft.TryParse(doc.ToString(), out var upgraded, out int source));
            Assert.That(source, Is.EqualTo(2));
            Assert.That(upgraded.ToJson(), Is.EqualTo(original.ToJson()));
            Assert.That(upgraded.ToJson(), Does.Not.Contain("range").And.Not.Contain("holdTicks"));
            Assert.That(new Battle(new Stage(upgraded)).DeploymentOrder, Is.Empty);
            doc["sites"][0]["holdTicks"] = 0;
            Assert.That(StageDraft.TryParse(doc.ToString(), out _), Is.False);
            doc["sites"][0]["holdTicks"] = 50;
            doc["sites"][1]["range"] = 801;
            Assert.That(StageDraft.TryParse(doc.ToString(), out _), Is.False);
        }

        [TestCase("unit")]
        [TestCase("range")]
        [TestCase("holdTicks")]
        [TestCase("damage")]
        public void CurrentSitesRejectCombatData(string field)
        {
            var doc = JObject.Parse(Load().ToJson());
            Assert.That((int)doc["formatVersion"], Is.EqualTo(3));
            foreach (JObject site in doc["sites"])
            {
                site[field] = 100;
                Assert.That(StageDraft.TryParse(doc.ToString(), out _), Is.False);
                site.Remove(field);
            }
        }

        [Test]
        public void DuelistOnlyHitsItsCurrentOpponentWhileTheNextRunnerPasses()
        {
            var b = new Battle(new Stage(Load()));
            Assert.That(b.Deploy(0, Roster.Guard));
            int strikes = 0;
            b.Shot += (slot, runner) =>
            {
                Assert.That((slot, runner.Id, runner.HeldAt), Is.EqualTo((0, 1, 0)));
                Assert.That(b.Tick, Is.EqualTo(63 + ++strikes * Roster.Guard.Interval));
            };
            b.Start();
            while (b.State == Phase.Running && b.Tick < 500) b.Step();
            Assert.That((strikes, b.Blocks, b.Defeated, b.Health), Is.EqualTo((4, 1, 1, 1)));
            Assert.That(b.Runners, Is.Empty);
        }

        [TestCase(false, false, 160)]
        [TestCase(false, true, 220)]
        [TestCase(true, false, 160)]
        [TestCase(true, true, 160)]
        public void HistoricalSameStageDifferentLoadouts(bool melee, bool far, int tick)
        {
            var b = HistoricalBattle.Create(new Stage(Load()));
            Assert.That(b.Deploy(0, melee ? Roster.Guard : Roster.Snare));
            Assert.That(b.Deploy(1, far ? Roster.Watch : Roster.Beacon));
            b.Start();
            while (b.State == Phase.Running && b.Tick < 600) b.Step();
            Assert.That((b.State, b.Tick, b.Defeated, b.Health), Is.EqualTo((Phase.Victory, tick, 2, 2)));
        }

        [Test]
        public void FullSizeMapResolvesEveryCombinationOfEmptySitesAndStarterUnits()
        {
            var editor = new DraftEditor(Load());
            foreach (int x in new[] { 150, 250, 350, 550, 650, 750 })
                Assert.That(editor.PlaceGroundOnRoad(0, x, 250, false), Is.EqualTo(RouteIssue.None));
            // Seven guards and a watch cost 840. Earn exactly the missing 440
            // before the first departure, with the original 72-tick spacing.
            const int preparation = 1320;
            Assert.That(editor.SetWaveDelay(0, 900), Is.EqualTo(PlanIssue.None));
            Assert.That(editor.SetGroup(0, 0, 0, 2, 72, preparation - 900), Is.EqualTo(PlanIssue.None));
            var stage = new Stage(editor.Current);
            var sites = stage.Network.Sites;
            Assert.That(sites.Count, Is.EqualTo(RoadNetwork.MaxSites));

            // One base-three digit per site. Zero leaves it empty, the other two
            // select the original pair, even if the roster grows in the future.
            int combinations = (int)Math.Pow(3, sites.Count);
            for (int layout = 0; layout < combinations; layout++)
            {
                var battle = new Battle(stage);
                if (battle.DeploymentOrder.Count != 0) Assert.Fail($"Leaked defenders into {layout}");
                battle.Start();
                for (int i = 0; i < preparation; i++) battle.Step();
                if (battle.Spawned != 0 || battle.Balance != 840) Assert.Fail($"Wrong budget for {layout}");
                int choices = layout;
                for (int slot = 0; slot < sites.Count; slot++, choices /= 3)
                {
                    int pick = choices % 3;
                    if (pick == 0) continue;
                    var unit = sites[slot].Kind == SiteKind.Ground
                        ? (pick == 1 ? Roster.Snare : Roster.Guard)
                        : (pick == 1 ? Roster.Beacon : Roster.Watch);
                    if (!battle.Deploy(slot, unit)) Assert.Fail($"Cannot deploy at {slot} for {layout}");
                }
                while (battle.State == Phase.Running && battle.Tick < preparation + 2000) battle.Step();
                // This map has two runners and two core health, so both must resolve.
                if (battle.State == Phase.Running || battle.Spawned != stage.UnitCount ||
                    battle.Defeated + stage.Health - battle.Health != stage.UnitCount ||
                    battle.Runners.Count != 0 || battle.Blocks > 7 * stage.UnitCount)
                    Assert.Fail($"Unresolved or repeated encounter for layout {layout} at {battle.Tick}");
            }
        }

        [Test]
        public void UnitDefinitionsCannotIntroduceAnEndlessDuelOrInvalidRange()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Defender.Duelist("test:bad", 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => Defender.Tower("test:bad", -1, 3));
            Assert.Throws<ArgumentOutOfRangeException>(() => Defender.Trap("test:bad", 301));
            Assert.That(Roster.For(SiteKind.Platform).All(u => u.Terrain == SiteKind.Platform));
            Assert.That(Roster.For(SiteKind.Ground).All(u => u.Terrain == SiteKind.Ground));
        }
    }
}
