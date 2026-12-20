using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Hxls.Content;
using Hxls.Packs;
using Hxls.Simulation;
using Hxls.Verification;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hxls.Player
{
    internal sealed partial class StudioSmoke
    {
        // Repository-only headless check. Drive the real HUD, independently of Sim's command parser.
        private IEnumerator CheckPackReplay()
        {
            var packs = new InstalledPacks("content/step47/packs");
            Require(packs.Issues.Count == 0, "sample pack discovery");
            var map = Stage.Parse(File.ReadAllText("content/step47/maps/jetty-shoal.json"), packs.Catalog);
            Require(map.RequiredPackages.Select(p => p.Id).SequenceEqual(new[] { "jetty", "shoal" }), "map dependencies");
            Click("home-exit");
            host.StartTrial(map);
            yield return null;
            var battle = host.ActiveBattle;
            var trace = new MoonhookTrace(battle, input: line => Debug.Log(line));
            var variants = new HashSet<string>();
            battle.FactCommitted += fact =>
            {
                if (fact.Kind == BattleFactKind.Spawned) variants.Add(fact.UnitId);
            };
            void Buy(string site, string unit)
            {
                int index = map.Network.Sites.Select(s => s.Id).ToList().IndexOf(site);
                bool found = map.Catalog.TryGetDefender(unit, out var definition);
                Require(index >= 0 && found, "sample deployment");
                int before = battle.Balance;
                Click("slot-" + index);
                Click("unit-" + unit);
                Require(battle.UnitAt(index)?.Id == unit && before - battle.Balance == definition.Price, "purchase " + unit);
            }

            Buy("platform1", "jetty:lamp");
            Buy("ground1", "jetty:guard");
            Click("start");
            Require(battle.State == Phase.Running, "start two-pack replay");
            trace.Frame();
            var tide = battle.PendingTrigger;
            Require(tide != null && tide.Rule.Id == "tide" && tide.Fact.Kind == BattleFactKind.Started &&
                !battle.IsPaused && battle.PendingTriggerCount == 1, "one non-blocking opening hint");
            int confirmations = 0;
            void RecordInput(PlayerActionResult result)
            {
                if (result.Kind != PlayerActionKind.ConfirmTrigger) return;
                trace.Input(result);
                Require(result.Accepted && result.Source == battle.Actions && result.ExpectedTrigger == tide &&
                    battle.Tick == tide.Fact.Tick, "acknowledge the opening hint at its own boundary");
                confirmations++;
            }
            host.ActionProcessed += RecordInput;
            try { Click("lesson-confirm"); }
            finally { host.ActionProcessed -= RecordInput; }
            Require(confirmations == 1 && battle.PendingTriggerCount == 0, "one real HUD confirmation");
            while (battle.State == Phase.Running)
            {
                int before = battle.Tick;
                host.Advance(1);
                Require(battle.Tick == before + 1, "pack replay clock");
                trace.Frame();
            }
            Require(battle.TriggerHistory.Count == 1 && battle.PendingTriggerCount == 0, "pack map hint history");
            Require(variants.Contains("shoal:guard") && variants.Contains("shoal:iron"), "both skiff variants spawned");
            SaveTrace(trace, "packs-unity.trace");
            Debug.Log($"HXLS_PACKS Passed {battle.State} tick={battle.Tick} units={battle.Spawned} balance={battle.Balance}");
            Click("workshop");
            yield return null;
            Require(host.Studio.InCatalog, "pack replay returns to library");
        }

        private IEnumerator CheckContactReplay()
        {
            const string example = "inlet:crossing";
            Require(!Directory.Exists(files.PackFolder) && files.Packs.Bundled?.Id == "inlet" &&
                files.Packs.Issues.Count == 0, "bundled contact pack in fresh profile");
            Click("dir-samples");
            Click(CatalogCard(example));
            Click("home-play");
            yield return null;
            var battle = host.ActiveBattle;
            Require(battle.Map.Id == example, "launch bundled Inlet from Examples");
            var trace = new MoonhookTrace(battle);
            int firstImpact = -1;
            var victims = new List<Runner>();
            battle.Shot += (slot, victim) =>
            {
                if (slot != 1) return;
                if (firstImpact < 0) firstImpact = battle.Tick;
                if (battle.Tick == firstImpact) victims.Add(victim);
            };
            Click("slot-0");
            Click("unit-inlet:warden");
            Click("slot-1");
            Click("unit-inlet:burst");
            var guard = battle.DeploymentAt(0);
            var tower = battle.DeploymentAt(1);
            Require(guard?.Unit.Id == "inlet:warden" && tower?.Unit.Id == "inlet:burst", "contact loadout");
            Click("start");
            Click("slot-1");
            trace.Frame();
            bool sighted = false, pair = false, weighted = false;
            Combatant first = null;
            while (battle.State == Phase.Running)
            {
                int before = battle.Tick;
                host.Advance(1);
                Require(battle.Tick == before + 1 && battle.Tick <= 1600, "contact replay clock");
                trace.Frame();
                if (first == null && tower.AimPoint.HasValue) first = tower.Target;
                if (!sighted && tower.AimPoint is MapPosition aim &&
                    aim.DistanceSquared(first.Position) > tower.Unit.AreaRadius * tower.Unit.AreaRadius)
                {
                    sighted = true;
                    if (preview) yield return host.CapturePreview("contact-aim");
                    Click("slot-0");
                }
                if (guard.Occupants.Count < 2) continue;
                Require(guard.BlockUsed == guard.Occupants.Sum(r => r.Enemy.BlockCost) &&
                    guard.BlockUsed <= guard.Unit.BlockCapacity, "live capacity");
                if (!pair && tower.AimPoint.HasValue)
                {
                    pair = true;
                    Require(guard.Occupants.All(r => r.Position.X < guard.Position.X), "intercept before site");
                    if (preview) yield return host.CapturePreview("contact-pair");
                }
                if (!weighted && guard.BlockUsed > guard.Occupants.Count)
                {
                    weighted = true;
                    if (preview) yield return host.CapturePreview("contact-weight");
                }
            }
            Require(sighted && pair && weighted && first is Runner original && original.EnemyId == "inlet:free" &&
                victims.Count >= 2 && !victims.Contains(original), "fixed point reselects new victims");
            SaveTrace(trace, "contact-unity.trace");
            Debug.Log($"HXLS_CONTACT Passed {battle.State} tick={battle.Tick} blocks={battle.Blocks} reselected={victims.Count}");
            Click("workshop");
            yield return null;
            Require(host.Studio.InCatalog, "contact replay returns to library");
            Require(root.Q<Button>(CatalogCard(example)).ClassListContains("chosen"),
                "contact replay restores the selected example");
        }
    }
}
