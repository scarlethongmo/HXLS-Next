using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Hxls.Content;
using Hxls.Packs;
using Hxls.Simulation;
using Hxls.Verification;
using UnityEngine;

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
            var trace = new MoonhookTrace(battle);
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
            while (battle.State == Phase.Running)
            {
                while (battle.PendingTrigger is TriggerNotice notice)
                {
                    Click("lesson-confirm");
                    Require(battle.PendingTrigger != notice, "acknowledge pack map trigger");
                }
                int before = battle.Tick;
                host.Advance(1);
                Require(battle.Tick == before + 1, "pack replay clock");
                trace.Frame();
            }
            Require(variants.Contains("shoal:guard") && variants.Contains("shoal:iron"), "both skiff variants spawned");
            SaveTrace(trace, "packs-unity.trace");
            Debug.Log($"HXLS_PACKS Passed {battle.State} tick={battle.Tick} units={battle.Spawned} balance={battle.Balance}");
            Click("workshop");
            yield return null;
            Require(host.Studio.InCatalog, "pack replay returns to library");
        }
    }
}
