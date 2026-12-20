using System.Collections;
using System.IO;
using System.Linq;
using Hxls.Content;
using Hxls.Simulation;
using UnityEngine;
using UnityEngine.UIElements;
using static Hxls.Player.PlayerText;

namespace Hxls.Player
{
    internal sealed partial class StudioSmoke
    {
        private static string EnemyName(EnemyDefinition enemy) => T(enemy.NameZh, enemy.NameEn);

        private IEnumerator CheckGroupEnemies()
        {
            // Fixed networks expose a second, read-only route summary in Roads.
            yield return OpenPlan("base:twinwake");
            var fixedPlan = Editor.Current;
            Tap("plan-waves");
            yield return null;
            yield return null;
            Tap("enemy-brute");
            Tap("path-next");
            var heavyGroup = Editor.Current.Plan.Waves[0].Groups[0];
            Require(heavyGroup.Route == 1 && heavyGroup.Enemy == EnemyCatalog.Brute,
                "same-class route assignment preserves the enemy");
            Tap("edit-roads");
            yield return null;
            Require(root.Q<Label>("group-label").text.Contains(EnemyName(EnemyCatalog.Brute)) &&
                root.Q<Label>("group-route").text.Contains(fixedPlan.Plan.Routes[1].Name),
                "fixed network summary identifies both enemy and route");
            if (preview) yield return host.CapturePreview("studio-enemy-road");
            Tap("undo");
            Tap("undo");
            Require(Editor.Current == fixedPlan && !Editor.Dirty, "restore fixed plan from Roads");
            Tap("exit");
            yield return null;

            yield return OpenPlan("examples:skyreach");
            // Exercise the real bindings on a legacy mixed plan, including a long authored name.
            var field = root.Q<TextField>("path-name");
            string longName = T("北岸防波堤到南港灯塔的沿海巡逻路线", "Western breakwater patrol route");
            field.value = longName;
            Tap("plan-waves");
            yield return null;
            yield return null;
            SpawnGroup Group(int index) => Editor.Current.Plan.Waves[0].Groups[index];
            string Text(string id) => root.Q<Label>(id).text;
            var panel = root.Q("enemy-picker");
            var lanes = root.Q("spawn-lanes");
            var labels = lanes.Query<Label>(className: "time-name").ToList();
            var routes = lanes.Query<Label>(className: "time-route").ToList();
            void Selection(int index, EnemyDefinition enemy)
            {
                string name = EnemyName(enemy);
                Require(Group(index).Enemy == enemy && Text("enemy-current").Contains(name) &&
                    labels[index].text.Contains(name) && labels[index].ClassListContains("selected"),
                    "selected group, enemy inspector and timeline agree " + enemy.Id);
                Require(panel.Query<Button>(className: "selected").ToList().Single().Q<Label>().text == name &&
                    root.Q("enemy-brute").enabledInHierarchy == !enemy.Stats.IsAir &&
                    root.Q("enemy-raider").enabledInHierarchy == !enemy.Stats.IsAir &&
                    root.Q("enemy-glider").enabledInHierarchy == enemy.Stats.IsAir &&
                    root.Q("enemy-striker").enabledInHierarchy == enemy.Stats.IsAir,
                    "only compatible enemy buttons enabled " + enemy.Id);
            }

            Selection(0, EnemyCatalog.Raider);
            Require(Text("path-assignment").Contains(longName) && routes[0].text.StartsWith("01") &&
                !routes[0].enableRichText, "long route stays separate from enemy name");
            var before = Editor.Current;
            Tap("enemy-brute");
            Selection(0, EnemyCatalog.Brute);
            var stats = EnemyCatalog.Brute.Stats;
            Require(Text("enemy-vitals").Contains($"{stats.MoveSpeed}%") &&
                Text("enemy-vitals").Contains(stats.MaxHealth.ToString()) &&
                Text("enemy-timing").Contains(stats.AttackIntervalTicks.ToString()) &&
                Text("enemy-geometry").Contains($"{stats.AttackRange / (float)MapPosition.Scale:0.##}"),
                "heavy ground stats");
            var heavy = Editor.Current;
            Tap("undo");
            Require(Editor.Current == before, "one undo restores original enemy");
            Selection(0, EnemyCatalog.Raider);
            Tap("redo");
            Require(Editor.Current == heavy, "redo restores enemy");
            Tap("path-next");
            Selection(0, EnemyCatalog.Glider);
            Require(Text("hint").Contains(T("重装兵", "Brute")) && Text("hint").Contains(T("滑翔机", "Glider")) &&
                Text("enemy-vitals").Contains(T("不攻击", "Unarmed")), "air route explains replacement");
            if (preview) yield return host.CapturePreview("studio-enemy-switch");
            Tap("undo");
            Require(Editor.Current == heavy && Group(0).Route == 0, "route and enemy undo together");
            Selection(0, EnemyCatalog.Brute);

            TapLane(1);
            Selection(1, EnemyCatalog.Glider);
            Tap("enemy-striker");
            Selection(1, EnemyCatalog.Striker);
            yield return RevealPlanControl("pattern-scatter");
            Tap("pattern-scatter");
            yield return null;
            Tap("pattern-reroll");
            Require(Group(1).Pattern == SpawnPattern.Scatter && Group(1).Seed == 2, "edited scatter");
            Selection(1, EnemyCatalog.Striker);
            yield return RevealPlanControl("squad-add");
            Tap("squad-add");
            Selection(2, EnemyCatalog.Glider);
            Tap("squad-add");
            Tap("path-prev");
            Selection(3, EnemyCatalog.Raider);
            Require(Text("hint").Contains(T("突袭兵", "Raider")), "ground route explains replacement");
            yield return null;
            TapLane(0);
            yield return RevealPlanControl("enemy-picker");
            Selection(0, EnemyCatalog.Brute);
            var zero = lanes.Q<Label>(className: "time-mark").worldBound.center.x;
            for (int i = 0; i < RoadNetwork.MaxGroups; i++)
                Require(labels[i].text.Contains(EnemyName(Group(i).Enemy)) &&
                    routes[i].text.StartsWith((Group(i).Route + 1).ToString("00")) &&
                    labels[i].worldBound.xMax <= routes[i].worldBound.xMin && routes[i].worldBound.xMax < zero,
                    "all four timeline names fit before the first handle");
            Require(root.Q("path-assignment").worldBound.xMax <= root.Q("path-next").worldBound.xMin &&
                root.Q("path-next").worldBound.xMax <= root.Q("inspector").worldBound.xMax,
                "long route leaves the next button reachable");
            if (preview) yield return host.CapturePreview("studio-enemies");
            TapLane(1);
            yield return null;
            Selection(1, EnemyCatalog.Striker);
            if (preview) yield return host.CapturePreview("studio-enemies-air");

            Tap("save");
            string file = files.Files().Single().Name;
            var saved = Editor.Current;
            Require(StageDraft.TryParse(files.Read(file).Source, out _, out int version) && version == 7,
                "non-default choices saved in v7");
            Tap("save-copy");
            var copy = Editor.Current;
            string copyFile = DraftLibrary.FileName(copy.Id);
            Require(copy.Id != saved.Id && saved.CopyAs(copy.Id).ToJson() == copy.ToJson() &&
                files.Read(file).Draft.ToJson() == saved.ToJson(), "save as preserves original schedule");
            Tap("exit");
            yield return null;
            yield return null;
            Tap("home-edit");
            yield return null;
            Tap("edit-plan");
            yield return null;
            Tap("plan-waves");
            yield return null;
            yield return null;
            Require(!Editor.Dirty && Editor.Current.ToJson() == copy.ToJson() &&
                new Stage(Editor.Current).Network.Waves[0].Departures.SequenceEqual(saved.Plan.Waves[0].Departures),
                "saved copy reopens with exact enemy ids, formation, timing and lanes");
            Selection(0, EnemyCatalog.Brute);
            TapLane(1);
            Selection(1, EnemyCatalog.Striker);
            Require(root.Q("pattern-scatter").ClassListContains("selected") && Group(1).Seed == 2,
                "enemy and scatter seed restored together");
            Tap("exit");
            yield return null;
            File.Delete(Path.Combine(files.Folder, file));
            File.Delete(Path.Combine(files.Folder, copyFile));
            Click("home-refresh");
            Click("dir-samples");
            yield return null;
            Debug.Log("HXLS_ENEMIES Passed types=4 groups=4 version=7");
            yield return CheckCrosswind();
        }

        private IEnumerator CheckCrosswind()
        {
            // Exercise the same external v7 example included in the release ZIP.
            string path = Path.Combine(files.Folder, "crosswind.json");
            File.Copy("examples/crosswind.json", path);
            Click("home-refresh");
            Click("dir-all");
            yield return null;
            Tap("home-play");
            yield return null;
            foreach (bool duel in new[] { false, true })
            {
                if (duel) { Click("reset"); yield return null; }
                var b = host.ActiveBattle;
                Require(b.Map.Id == "examples:crosswind" && b.Map.Network.Waves[0].Departures
                    .Select(x => x.EnemyId).Distinct().Count() == 4, "import all four enemies");
                host.Advance(0);
                Tap("slot-0");
                yield return null;
                Tap(duel ? "unit-guard" : "unit-snare");
                Tap("slot-1");
                yield return null;
                Tap(duel ? "unit-watch" : "unit-beacon");
                int lost = duel ? 0 : 1;
                var defender = b.DeploymentAt(lost);
                Require(defender != null && b.Balance == (duel ? 160 : 220), "paid Crosswind lineup");
                Click("start");
                if (duel)
                {
                    Tap("slot-0");
                    host.Advance(270);
                }
                else yield return CheckStriker(b);
                Require(defender.Life == 0 && b.DeploymentAt(lost) == null &&
                    b.Balance == (duel ? 250 : 280), "destroyed defender removed without a refund");
                Require(!root.Q("slot-" + lost).ClassListContains("current") &&
                    !root.Q("withdraw").enabledInHierarchy && !root.Q("unit-watch").enabledInHierarchy,
                    "death invalidates selected instance");
                if (!duel && preview) yield return host.CapturePreview("battle-lost");
                host.Advance(400);
                Require(b.Spawned == 6 && b.Blocks == 2 && b.State == (duel ? Phase.Victory : Phase.Defeat) &&
                    b.Tick == (duel ? 316 : 334) && b.Defeated == (duel ? 2 : 1) && b.Health == (duel ? 1 : 0) &&
                    b.Balance == (duel ? 260 : 330), "Crosswind outcome and income");
            }
            Tap("start");
            yield return null;
            host.Advance(0);
            Require(host.ActiveBattle.State == Phase.Planning && host.ActiveBattle.Balance == BattleEconomy.InitialBalance &&
                !host.ActiveBattle.Runners.Any(), "play again clears the old battle");
            yield return CheckCancel();
            Click("workshop");
            yield return null;
            Require(host.Studio.InCatalog && files.Files().Single().FullName == path, "import trial preserved library");
            File.Delete(path);
            Click("home-refresh");
            Click("dir-samples");
            yield return null;
            Debug.Log("HXLS_CROSSWIND Passed enemies=4 defeat=334 victory=316");
        }
    }
}
