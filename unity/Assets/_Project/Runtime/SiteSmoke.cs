using System.Collections;
using System.IO;
using System.Linq;
using Hxls.Content;
using Hxls.Simulation;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hxls.Player
{
    internal sealed partial class StudioSmoke
    {
        // Exercise the same UI events as a creator, in the smoke player's isolated draft library.
        private IEnumerator CheckSites()
        {
            IEnumerator Open(string id)
            {
                Click(CatalogCard(id));
                yield return null;
                Tap("home-edit");
                yield return null;
                yield return null;
                Tap("edit-sites");
                yield return null;
                Require(root.Q("logo").worldBound.xMax < root.Q("heading").worldBound.xMin &&
                    root.Q("heading").worldBound.xMax < root.Q("edit-pages").worldBound.xMin &&
                    root.Q("edit-pages").worldBound.xMax <= root.Q("twinwake").worldBound.xMin &&
                    root.Q("test").worldBound.xMax < root.worldBound.xMax,
                    $"editor header fits: {root.Q("edit-pages").worldBound.xMax} to " +
                    $"{root.Q("twinwake").worldBound.xMin}, right edge {root.Q("test").worldBound.xMax} / {root.worldBound.xMax}");
                Require(root.Q("platform-label").worldBound.xMax + 5 < root.Q("map-meta").worldBound.xMin &&
                    root.Q("map-meta").worldBound.xMax <= root.Q("canvas-frame").worldBound.xMax &&
                    root.Q("map-meta").worldBound.height <= 44, "site legend and map details fit");
                Require(root.Q("range") == null && root.Q("hold") == null &&
                    root.Q("ranges") == null, "no combat tuning in map tools");
                Require(root.Q("site-panel").resolvedStyle.display == DisplayStyle.Flex &&
                    root.Q("settings").resolvedStyle.display == DisplayStyle.None, "switch to site tools");
            }

            yield return Open("examples:prism-bay");
            var prism = Editor.Current;
            Require(prism.Sketch.AutomaticSites && !root.Q("site-row-0").enabledSelf, "read-only suggestion");
            if (preview) yield return host.CapturePreview("studio-suggest");
            Tap("site-keep");
            yield return null;
            Require(!Editor.Current.Sketch.AutomaticSites && Editor.Current.Sites.SequenceEqual(prism.Sketch.Preview.Sites),
                "freeze suggestions");
            Click("site-auto");
            Require(Editor.Current.ToJson() == prism.ToJson(), "restore implicit layout");
            Click("undo");
            Require(Editor.Current.Sites.Count == 3, "undo restores manual layout");
            Click("undo");
            yield return null;
            Tap("site-empty");
            Require(!Editor.Current.IsPlayable && Editor.Current.Sites.Count == 0, "choose an empty plan");
            Click("undo");
            Require(Editor.Current == prism && !Editor.Dirty, "undo returns to the original sketch");
            Click("exit");
            yield return null;

            yield return Open("base:twinwake");
            var twin = Editor.Current;
            Require(root.Q("site-auto").resolvedStyle.display == DisplayStyle.None, "authored routes have no auto mode");
            Tap("site-ground");
            Point(805, 450);
            Require(Editor.Current.Sites.Count == 4 && Editor.Current.Network.Routes.All(r => r.Roads.Count == 6) &&
                Editor.Current.Network.Roads.SequenceEqual(twin.Network.Roads), "shared segment is never split by a block");
            Click("undo");
            MovePoint(twin.SitePosition(0), new MapPosition(805, 480));
            Require(Editor.Current.SitePosition(0).Equals(new MapPosition(805, 450)) &&
                Editor.Current.Network.Points.SequenceEqual(twin.Network.Points) &&
                Editor.Current.Network.StopsOn(0).Single().Site == Editor.Current.Network.StopsOn(1).Single().Site,
                "slide a junction block onto the shared road");
            var straight = Editor.Current;
            MovePoint(straight.SitePosition(0), new MapPosition(1003, 368));
            var bend = Editor.Current.Network;
            Require(bend.Roads[bend.Sites[0].Road].Id == "rise" && bend.Routes == twin.Network.Routes &&
                bend.Points == twin.Network.Points, "slide across a bend without changing either route");
            yield return null;
            if (preview) yield return host.CapturePreview("studio-gate-bend");
            Click("undo");
            Require(Editor.Current == straight, "one undo restores the straight section");
            Click("undo");
            Require(Editor.Current == twin, "one undo restores the junction block");
            Click("exit");
            yield return null;

            yield return Open("examples:tidegate");
            var original = Editor.Current;
            var gate = new MapPosition(450, 250);
            var pier = new MapPosition(450, 150);
            Require(original.Sites.Count == 2 && original.Sites[1].Kind == SiteKind.Platform, "Tidegate sample");
            Click("site-auto");
            yield return null;
            var direct = Editor.Current.Sketch;
            Require(direct.AutomaticSites && direct.Points.Count == 2 && direct.Preview.Sites[0].OnRoad &&
                direct.Preview.SitePosition(0).Equals(gate), "recommend a gate without a bend");
            Tap("site-keep");
            yield return null;
            MovePoint(gate, new MapPosition(250, 320));
            Require(Editor.Current.SitePosition(0).Equals(new MapPosition(250, 250)) &&
                Editor.Current.Sketch.Roads.Count == 1, "slide the adopted recommendation");
            Click("undo");
            Click("undo");
            Click("undo");
            Require(Editor.Current == original && !Editor.Dirty, "adoption and slide leave the example intact");
            yield return null;
            Tap("site-row-0");
            yield return null;
            if (preview) yield return host.CapturePreview("studio-gate");
            Require(root.Q<Label>("site-location").text.Contains("50%"), "road progress");
            MovePoint(gate, new MapPosition(550, 350));
            var sketch = Editor.Current.Sketch;
            Require(Editor.Current.SitePosition(0).Equals(new MapPosition(550, 250)) &&
                sketch.Points.SequenceEqual(original.Sketch.Points) && sketch.Roads.SequenceEqual(original.Sketch.Roads) &&
                sketch.Preview.Routes.Single().Length == 800, "gate follows the line, road stays straight");
            yield return null;
            if (preview) yield return host.CapturePreview("studio-gate-slide");
            Click("undo");
            MovePoint(pier, new MapPosition(650, 200));
            Require(Editor.Current == original && Editor.CanRedo && root.Q("hint").ClassListContains("error"),
                "rejected platform drag preserves history");
            Tap("site-platform");
            Point(650, 200);
            yield return null;
            Require(Editor.Current == original && root.Q("hint").ClassListContains("error"), "platform clearance");
            if (preview) yield return host.CapturePreview("studio-clearance");
            Point(650, 150);
            Require(Editor.Current.Sites.Count == 3, "place a platform beside the road");
            Click("undo");
            Tap("site-ground");
            Point(125, 250);
            Require(Editor.Current == original && root.Q("hint").ClassListContains("error"), "gate too near an entrance");
            Point(250, 250);
            Require(Editor.Current.Sketch.Roads.Count == 1 && Editor.Current.Sites.Count == 3, "two gates on one road");
            Click("undo");

            Point(pier.X, pier.Y);
            yield return null;
            Tap("site-delete");
            Require(Editor.Current.Sketch.Points.Count == 2, "remove platform and its own point");
            Point(gate.X, gate.Y);
            yield return null;
            Tap("site-delete");
            Require(!root.Q("test").enabledSelf && Editor.Current.Sketch.Points.Count == 2 &&
                Editor.Current.Sketch.Roads.Count == 1, "empty draft retains road");
            Tap("save");
            string file = files.Files().Single().Name;
            Click("exit");
            yield return null;
            Require(!root.Q("home-play").enabledSelf && files.Read(file).Draft.Sites.Count == 0, "empty layout persisted");
            yield return Open(file);
            Require(!Editor.Current.Sketch.AutomaticSites && !Editor.Current.IsPlayable, "no regenerated stations");
            Tap("snap");
            Tap("site-ground");
            Point(454, 261);
            Tap("site-platform");
            Point(461, 155);
            yield return null;
            Require(Editor.Current.Sites.Count == 2 && Editor.Current.Sketch.Points.Last().Position.Equals(pier),
                "recreate both sites with snap");
            Require(root.Q("test").enabledSelf, "sites make the draft playable");
            Tap("save");
            Click("exit");
            yield return null;
            yield return Open(file);
            var saved = files.Read(file).Source;
            Require(!saved.Contains("range") && !saved.Contains("holdTicks") &&
                Editor.Current.Sites[1].Kind == SiteKind.Platform && !Editor.Dirty, "positions survived reopen");
            Point(pier.X, pier.Y);
            yield return null;
            if (preview) yield return host.CapturePreview("studio-sites");

            IEnumerator Play(bool duel, int tick)
            {
                var snapshot = Editor.Current;
                Tap("test");
                yield return null;
                yield return null;
                host.Advance(0);
                var battle = host.ActiveBattle;
                Require(battle.DeploymentOrder.Count == 0 && root.Q("loadout").resolvedStyle.display == DisplayStyle.Flex,
                    "trial starts without units");
                yield return null;
                Tap("pin-1");
                Require(root.Q("slot-1").ClassListContains("current") && battle.DeploymentOrder.Count == 0,
                    "map number selects the matching platform without deploying");
                Require(host.PointAtBoard(host.ScreenPoint(0), true) == 0 && battle.UnitAt(0) == null,
                    "select ground without placing a unit");
                yield return null;
                Require(root.Q("unit-beacon").resolvedStyle.display == DisplayStyle.None, "ground choices only");
                Tap("unit-snare");
                Require(battle.UnitAt(0) == Roster.Snare, "selected snare");
                Tap("unit-guard");
                Require(battle.UnitAt(0) == Roster.Guard && battle.DeploymentOrder.Count == 1, "replace with a duelist");
                Tap("withdraw");
                Require(battle.UnitAt(0) == null, "withdraw");
                Tap(duel ? "unit-guard" : "unit-snare");
                if (preview && duel) yield return host.CapturePreview("deploy-ground");
                Tap("slot-1");
                yield return null;
                Require(battle.UnitAt(1) == null && root.Q("unit-guard").resolvedStyle.display == DisplayStyle.None,
                    "platform choices only");
                Tap("unit-beacon");
                Tap("unit-watch");
                Require(battle.UnitAt(1) == Roster.Watch && battle.DeploymentOrder.Count == 2, "replace tower");
                host.Advance(0);
                yield return null;
                Require(root.Q<Label>("selected-slot").text.EndsWith("10/10") &&
                    !root.Q<Label>("selected-slot").isElided, "watchtower life fits in the dock");
                if (preview && duel) yield return host.CapturePreview("deploy-platform");
                Tap("start");
                yield return null;
                Require(root.Q("loadout").resolvedStyle.display == DisplayStyle.Flex &&
                    root.Q<Button>("withdraw").text.Contains("+70") && root.Q("slot-1").enabledInHierarchy,
                    "live panel and half refund at tick zero");
                var quote = battle.QuoteWithdraw(1);
                Require(quote.Allowed && quote.Trade.Value.Refund == 70 && battle.UnitAt(1) == Roster.Watch &&
                    battle.Balance == (duel ? 160 : 200), "launch at tick zero switches to half refund");
                if (preview && duel)
                {
                    host.Advance(74);
                    yield return host.CapturePreview("tidegate");
                }
                host.Advance(600);
                Require(battle.State == Phase.Victory && battle.Tick == tick && battle.Blocks == 2,
                    "player loadout replay " + tick);
                Require(!root.Q("withdraw").enabledInHierarchy && !root.Q("unit-beacon").enabledInHierarchy &&
                    host.PointAtBoard(host.ScreenPoint(0), true) == -1, "victory disables trading");
                Click("workshop");
                yield return null;
                Require(root.Q("site-panel").resolvedStyle.display == DisplayStyle.Flex &&
                    Editor.Current == snapshot && !Editor.Dirty && files.Read(file).Source == saved,
                    "trial keeps editor and saved sites intact");
            }
            yield return Play(false, 224);
            yield return Play(true, 164);
            // Fill both rows of the picker from a real edit. Switching rows must
            // change the choice list without placing a unit on the previous site.
            var layout = Editor.Current;
            var extra = new[] { 150, 250, 350, 550, 650, 750 };
            foreach (int x in extra)
            {
                Tap("site-ground");
                Point(x, 250);
            }
            Require(Editor.Current.Sites.Count == RoadNetwork.MaxSites, "full map");
            // This lineup costs 660. Leave time to earn 260 through ordinary ticks.
            root.Q<IntegerField>("wave-wait").value = 900;
            Require(Editor.Current.Plan.Waves[0].Delay == 900, "wait for reinforcements");
            yield return null;
            Tap("test");
            yield return null;
            host.Advance(0);
            yield return null;
            var full = host.ActiveBattle;
            Require(root.Q("slot-7").worldBound.yMin > root.Q("slot-0").worldBound.yMax, "second row");
            // Exercise every card through the real picker, including the second row.
            // Refund the last three purchases before spending the starting 400.
            foreach (int i in new[] { 5, 6, 7, 0, 1, 2, 3, 4 })
            {
                Tap("slot-" + i);
                yield return null;
                Require(full.UnitAt(i) == null, "selecting another site does not deploy");
                Tap(i == 1 ? "unit-beacon" : i % 2 == 0 ? "unit-snare" : "unit-guard");
                Require(full.UnitAt(i) == (i == 1 ? Roster.Beacon : i % 2 == 0 ? Roster.Snare : Roster.Guard),
                    "purchase at site " + i);
                if (i >= 5)
                {
                    Tap("withdraw");
                    Require(full.Balance == 400 && full.UnitAt(i) == null, "planning refund");
                }
            }
            Require(full.Balance == 0 && full.DeploymentOrder.Count == 5 &&
                full.QuoteDeploy(5, Roster.Guard).Issue == TradeIssue.InsufficientFunds, "starting budget");
            string Funds() => root.Q<Label>("balance").text;
            var dock = root.Q("loadout").worldBound;
            var gatePoint = host.ScreenPoint(0);
            Tap("start");
            host.Advance(779);
            Require(full.Tick == 779 && full.Spawned == 0 && full.Balance == 250 && Funds().Contains("250 /"),
                "income before first wave");
            Require(host.PointAtBoard(host.ScreenPoint(5), true) == 5, "running selection on the board");
            yield return null;
            Tap("unit-guard");
            Tap("slot-6");
            yield return null;
            Tap("unit-snare");
            Tap("slot-7");
            yield return null;
            var guard = root.Q<Button>("unit-guard");
            Require(full.QuoteDeploy(7, Roster.Guard).Trade.Value.Shortfall == 10 &&
                !guard.enabledInHierarchy && guard.Q<Label>(className: "unit-state").text.Contains("10") &&
                full.UnitAt(7) == null && full.Balance == 90 && Funds().Contains("90 /"), "one tick short");
            if (preview) yield return host.CapturePreview("battle-short");
            host.Advance(1);
            Tap("start");
            host.Advance(60);
            Require(full.IsPaused && full.Tick == 780 && full.Balance == 100 && full.Spawned == 0 &&
                guard.enabledInHierarchy && Funds().Contains("100 /"), "pause on the income boundary");
            Tap("unit-guard");
            Require(full.Balance == 0 && full.DeploymentOrder.SequenceEqual(Enumerable.Range(0, RoadNetwork.MaxSites)) &&
                full.UnitAt(7) == Roster.Guard && full.UnitAt(1) == Roster.Beacon, "deploy on all eight sites");
            host.Advance(0);
            yield return null;
            Require(dock == root.Q("loadout").worldBound && gatePoint == host.ScreenPoint(0) &&
                root.Q("withdraw").worldBound.yMax <= dock.yMax &&
                host.PointAtBoard(new Vector2(dock.center.x, Screen.height - dock.center.y), true) == -1,
                "dock stays fixed and intercepts board clicks");
            if (preview) yield return host.CapturePreview("deploy-full");
            Tap("withdraw");
            Require(full.UnitAt(7) == null && full.DeploymentOrder.Count == 7 &&
                full.Balance == 50 && full.Tick == 780, "withdraw last unit at half price while paused");
            Require(host.PointAtBoard(host.ScreenPoint(1), true) == 1, "select platform while paused");
            yield return null;
            // CapturePreview may have resumed at end of frame. Allow a full
            // layout pass for the newly visible tower cards before sampling.
            yield return null;
            var beacon = full.DeploymentAt(1);
            var watch = root.Q<Button>("unit-watch");
            Require(!watch.enabledInHierarchy && watch.Q<Label>(className: "unit-state").text.Contains("30"),
                "replacement shortfall accounts for the old receipt");
            var at = watch.worldBound.center;
            Require(dock.Contains(at) && watch.worldBound.width > 100 && root.panel.Pick(at) == watch,
                $"visible tower card at {watch.worldBound} in {dock}");
            Require(host.PointAtBoard(new Vector2(at.x, Screen.height - at.y), false) == -1,
                "hover a disabled card without picking the map");
            host.Advance(0);
            var range = GameObject.Find("Beacon reach").transform;
            Require(Mathf.Approximately(range.localScale.x, Roster.Watch.Range / (float)MapPosition.Scale) &&
                full.DeploymentAt(1) == beacon, $"preview alternate range without trading at {at}, radius {range.localScale.x}");
            host.PointAtBoard(host.ScreenPoint(1), false);
            host.Advance(0);
            Require(Mathf.Approximately(range.localScale.x, Roster.Beacon.Range / (float)MapPosition.Scale),
                "leaving the card restores deployed range");
            Tap("pace");
            Tap("start");
            host.Advance(45);
            Require(full.Tick == 870 && full.Balance == 80 && full.DeploymentAt(1) == beacon &&
                watch.Q<Label>(className: "unit-state").text.Contains("-80"), "affordable net quote at double speed");
            yield return null;
            Require(watch[0][0].worldBound.xMax + 5 <= watch[0][1].worldBound.xMin,
                "unit price and swap quote have separate space");
            if (preview) yield return host.CapturePreview("battle-swap");
            Tap("unit-watch");
            var tower = full.DeploymentAt(1);
            Require(tower != beacon && tower.Unit == Roster.Watch && full.Balance == 0 &&
                !watch.enabledInHierarchy, "running swap and duplicate guard");
            Tap("withdraw");
            Require(full.Balance == 70 && full.UnitAt(1) == null, "running refund");
            Tap("pace");
            host.Advance(45);
            Require(full.Tick == 1050 && full.Balance == 130 && full.Spawned > 0, "quad speed after first departure");
            Tap("unit-beacon");
            Require(full.UnitAt(1) == Roster.Beacon && full.DeploymentAt(1) != beacon && full.Balance == 10,
                "buy a tower after departures");
            Tap("pace");
            Tap("reset");
            host.Advance(0);
            Require(host.ActiveBattle.State == Phase.Planning && host.ActiveBattle.Balance == BattleEconomy.InitialBalance &&
                !host.ActiveBattle.DeploymentOrder.Any() && root.Q("slot-0").ClassListContains("current"),
                "fresh planning after reset");
            Debug.Log("HXLS_TRADE Passed short=10 paused=780 swap=80 rearmed=1050");
            Click("workshop");
            yield return null;
            Click("undo"); // first-wave delay
            foreach (int x in extra) Click("undo");
            Require(Editor.Current == layout && !Editor.Dirty && files.Read(file).Source == saved,
                "full test restored the two-site draft");
            Debug.Log("HXLS_LOADOUT Passed snareWatch=224 guardWatch=164 sites=8 cost=660 tick=780 refund=50");
            Tap("edit-roads");
            yield return null;
            Tap("link");
            Point(450, 150);
            Require(root.Q("hint").ClassListContains("error"), "platform cannot start a road");
            Tap("save");
            Click("exit");
            yield return null;
            File.Delete(Path.Combine(files.Folder, file));
            Click("home-refresh");
            Click("dir-samples");
            yield return null;
            Require(host.Studio.InCatalog && !files.Files().Any(), "leave temporary examples");
            Debug.Log("HXLS_SITES Passed");
        }
    }
}
