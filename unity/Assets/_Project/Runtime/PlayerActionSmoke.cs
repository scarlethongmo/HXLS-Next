using System.Collections;
using System.Collections.Generic;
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
        // Use the ordinary HUD and the production camera. The test clock advances
        // explicitly, so opening a panel cannot hide an extra simulation step.
        private IEnumerator CheckPlayerActions()
        {
            var results = new List<PlayerActionResult>();
            void Record(PlayerActionResult result)
            {
                Require(result.Source == host.ActiveBattle.Actions, "action from a retired battle");
                results.Add(result);
            }
            host.ActionProcessed += Record;
            try
            {
                yield return CheckQuayActions(results);
                yield return CheckIntelGroups();
                yield return CheckIntelChange(results, true);
                yield return CheckIntelChange(results, false);
                yield return DirectTrial("examples:skyreach");
                Tap("intel-open");
                yield return null;
                Tap("intel-entry-0");
                Require(results.Last().Intel.Count == 7 &&
                    root.Q<Label>("intel-group-0").text.Contains("[seawall]") &&
                    root.Q<Label>("intel-group-1").text.Contains("[glide]"), "one entry, ground and air");
                Tap("intel-close");
                yield return null;
                Tap("workshop");
                yield return null;
                yield return CheckTutorial();
                Click(CatalogCard("examples:prism-bay"));
                yield return null;
                Require(host.Studio.InCatalog && !files.Files().Any(), "action checks leave the catalog intact");
                Debug.Log("HXLS_ACTIONS Passed sites=3 direct=1 intel=1 groups=4 north=3,4 south=0,4");
            }
            finally { host.ActionProcessed -= Record; }
        }

        private IEnumerator CheckTutorial()
        {
            yield return DirectTrial("examples:quay-drill");
            Tap("lesson-begin");
            yield return null;
            host.Advance(0);
            yield return null;
            var game = host.ActiveBattle;
            var guide = game.Tutorial;
            void Check(TutorialStep expected, int tick, int balance)
            {
                Require(guide.Step == expected && game.Tick == tick && game.Balance == balance,
                    $"tutorial {expected}: got {guide.Step} at {game.Tick} with {game.Balance}");
                Debug.Log($"HXLS_LESSON {guide.Step} {game.State} {game.Tick} {game.PlayerPaused} " +
                    $"{guide.PausesClock} {game.Balance} {guide.BeaconInstanceId ?? 0} " +
                    $"{guide.GuardInstanceId ?? 0} {guide.ResultReleased}");
            }

            Check(TutorialStep.Briefing, 0, 210);
            if (preview) yield return host.CapturePreview("lesson-briefing");
            Tap("lesson-confirm");
            Check(TutorialStep.Intel, 0, 210);
            yield return null;
            Tap("intel-open");
            yield return null;
            Tap("intel-close");
            Check(TutorialStep.Start, 0, 210);
            yield return null;
            Tap("start");
            Tap("start", 2);
            host.Advance(1000);
            Check(TutorialStep.PlaceBeacon, 0, 210);
            Require(!game.PlayerPaused && guide.PausesClock, "double press did not add a player pause");
            yield return null;
            Tap("slot-0");
            Tap("cancel-selection");
            Tap("slot-1");
            yield return null;
            Tap("unit-beacon");
            Check(TutorialStep.WaitForFunds, 0, 90);
            host.Advance(1000);
            Check(TutorialStep.PlaceGuard, 30, 100);
            yield return null;
            Tap("start");
            Tap("slot-0");
            host.Advance(0);
            yield return null;
            Check(TutorialStep.PlaceGuard, 30, 100);
            Require(game.PlayerPaused && guide.PausesClock, "two independent pauses");
            if (preview) yield return host.CapturePreview("lesson-paused");
            Tap("unit-guard");
            host.Advance(1000);
            Check(TutorialStep.WaitForBlock, 30, 0);
            Require(game.PlayerPaused && !guide.PausesClock, "player pause survived deployment");
            Tap("start");
            Check(TutorialStep.WaitForBlock, 30, 0);
            host.Advance(1000);
            Check(TutorialStep.ExplainBlock, 154, 40);
            Require(guide.Guard.Occupied == 1, "actual first block");
            yield return null;
            if (preview) yield return host.CapturePreview("lesson-block");
            Tap("lesson-confirm");
            Check(TutorialStep.Observe, 154, 40);
            host.Advance(1000);
            Check(TutorialStep.InspectGuard, 322, 90);
            Require(game.State == Phase.Victory && !guide.ResultReleased, "victory before inspection");
            yield return null;
            Tap("slot-1");
            Require(guide.Step == TutorialStep.InspectGuard, "wrong target cannot release the result");
            yield return null;
            if (preview) yield return host.CapturePreview("lesson-inspect");
            Tap("slot-0");
            Check(TutorialStep.Summary, 322, 90);
            yield return null;
            string details = root.Q<Label>("choice-help").text;
            Require(guide.Guard.Life == 6 && details.Contains("0/1") && details.Contains("50"), "guard receipt");
            if (preview) yield return host.CapturePreview("lesson-summary");
            Tap("lesson-confirm");
            Check(TutorialStep.Completed, 322, 90);
            Require(guide.ResultReleased, "read-only release");
            yield return null;
            Tap("reset");
            yield return null;
            host.Advance(0);
            yield return null;
            Require(host.ActiveBattle != game && host.ActiveBattle.Tutorial.Step == TutorialStep.Briefing,
                "retry creates a fresh tutorial");
            Tap("workshop");
            yield return null;
            Debug.Log("HXLS_TUTORIAL Passed income=30 block=154 victory=322");
        }

        private IEnumerator DirectTrial(string id)
        {
            Require(host.Studio.Visible && host.Studio.InCatalog, "direct play from catalog");
            Click(CatalogCard(id));
            yield return null;
            Tap("home-play");
            yield return null;
            host.Advance(0);
            yield return null;
            var battle = host.ActiveBattle;
            Require(battle.Map.Id == id && battle.State == Phase.Planning && battle.Tick == 0 &&
                !battle.Actions.RequiresOpeningIntel && !battle.Actions.OpeningIntelViewed, "free start " + id);
            var title = root.Q("loadout-title").worldBound;
            var count = root.Q("loadout-count").worldBound;
            var cancel = root.Q("cancel-selection").worldBound;
            var viewport = root.Q<ScrollView>("loadout").contentViewport.worldBound;
            Require(title.xMax + 3 <= count.xMin && count.xMax + 3 <= cancel.xMin &&
                cancel.xMax <= viewport.xMax + 1, $"deployment header clipped: {title} {count} {cancel} in {viewport}");
        }

        private IEnumerator CheckQuayActions(List<PlayerActionResult> results)
        {
            yield return DirectTrial("examples:quay-drill");
            var first = host.ActiveBattle;
            Require(results.Count == 0 && host.Loadout.Selected == 0, "preselection is not a player action");
            Tap("start");
            Tap("start", 2);
            Require(first.State == Phase.Running && !first.IsPaused && first.DeploymentOrder.Count == 0 &&
                !first.Actions.OpeningIntelViewed && results.Single().Kind == PlayerActionKind.ConfirmStart,
                "double press starts an empty trial exactly once");
            Tap("start");
            Require(first.IsPaused, "independent pause after double press");
            Tap("start");
            Require(!first.IsPaused, "resume after double press");
            Tap("reset");
            yield return null;
            host.Advance(0);
            yield return null;
            var b = host.ActiveBattle;
            Require(b != first && b.Balance == 210 && host.PointAtBoard(host.ScreenPoint(0), true) == 0,
                "map selects the first site");
            Tap("pin-1");
            Tap("slot-1");
            Require(results.Skip(1).Select(a => a.SiteId).SequenceEqual(new[] { "gate", "post", "post" }) &&
                results.Skip(1).All(a => a.Kind == PlayerActionKind.SelectSite && a.Accepted) && b.Balance == 210,
                "three deliberate selections, no purchases");
            yield return null;
            Tap("unit-beacon");
            var tower = b.DeploymentAt(1);
            Require(tower != null && results.Last().Change == DeploymentChange.Placed &&
                results.Last().InstanceId == tower.InstanceId && b.Balance == 90, "paid for the real beacon");
            Tap("cancel-selection");
            host.Advance(0);
            yield return null;
            Require(host.Loadout.Selected == -1 && host.Loadout.Preview == null && b.DeploymentAt(1) == tower &&
                results.Last().Kind == PlayerActionKind.CancelSelection && b.Balance == 90, "deselect keeps the tower");
            if (preview) yield return host.CapturePreview("actions-deselected");
            Tap("slot-0");
            host.Advance(0);
            yield return null;
            yield return null;
            Require(!root.Q("unit-guard").enabledInHierarchy &&
                root.Q("unit-guard").Q<Label>(className: "unit-state").text.Contains("10"), "short 10 on reselection");
            if (preview) yield return host.CapturePreview("actions-short");
            int before = results.Count;
            Tap("intel-open");
            yield return null;
            var sheet = root.Q("intel-panel");
            foreach (string name in new[] { "workshop", "start", "unit-guard", "slot-1", "pin-1" })
            {
                var control = root.Q(name);
                var hit = root.panel.Pick(control.worldBound.center);
                Require(!control.enabledInHierarchy && (hit == sheet || (hit != null && sheet.Contains(hit))),
                    "modal blocks " + name);
            }
            var post = host.ScreenPoint(1);
            Require(host.PointAtBoard(post, true) == -1 && results.Last().Intel.Count == 4, "modal blocks the map");
            Tap("intel-close");
            Require(host.PointAtBoard(post, true) == -1 && host.Loadout.Selected == 0 &&
                results.Count == before + 1 && b.State == Phase.Planning && b.Tick == 0 && b.Balance == 90,
                "closing does not pass through, buy or start");
            yield return null;
            Require(host.PointAtBoard(post, false) == 1, "same map position is pickable after the closing frame");
            Tap("start");
            Require(b.State == Phase.Running && b.DeploymentAt(1) == tower && b.Actions.OpeningIntelViewed &&
                b.Balance == 90 && b.Tick == 0, "separate start retains planning purchases");
            Tap("workshop");
            yield return null;
        }

        private IEnumerator CheckIntelGroups()
        {
            Click(CatalogCard("examples:moonhook"));
            yield return null;
            Tap("home-edit");
            yield return null;
            yield return null;
            var draft = Editor.Current;
            Tap("test");
            yield return null;
            host.Advance(0);
            Tap("intel-open");
            yield return null;
            yield return null;
            var scroll = root.Q<ScrollView>("intel-scroll");
            var rows = root.Q("intel-groups").Children().Cast<Label>().ToList();
            int[] counts = { 2, 2, 3, 2 };
            Require(rows.Count == 4 && host.ActiveBattle.Map.Id == draft.Id &&
                root.Q<Label>("intel-summary").text.Contains("9"), "four Moonhook groups from the editor");
            for (int i = 0; i < rows.Count; i++)
                Require(rows[i].name == "intel-group-" + i && rows[i].text.Contains("× " + counts[i]) &&
                    rows[i].text.Contains(i < 2 ? T("地面", "Ground") : T("空中", "Air")), "group " + i);
            var view = scroll.contentViewport.worldBound;
            Require(view.Contains(rows[0].worldBound.center), "first group visible");
            if (preview) yield return host.CapturePreview("intel-moonhook");
            scroll.ScrollTo(rows.Last());
            yield return null;
            yield return null;
            Require(rows.Last().worldBound.yMax <= view.yMax + 1 && view.Contains(rows.Last().worldBound.center),
                $"last group reachable: {rows.Last().worldBound} in {view}");
            if (preview) yield return host.CapturePreview("intel-moonhook-last");
            Tap("intel-close");
            yield return null;
            // Exercise the 32-character ID limit on an in-memory copy only.
            string entry = "entry-" + new string('w', 26);
            string route = "route-" + new string('w', 26);
            var wide = Stage.Parse(draft.ToJson().Replace("\"p1\"", $"\"{entry}\"")
                .Replace("\"path1\"", $"\"{route}\""));
            host.Attach(new Battle(wide));
            host.Advance(0);
            yield return null;
            yield return null;
            Tap("intel-open");
            yield return null;
            yield return null;
            Tap("intel-entry-0");
            yield return null;
            var first = root.Q<Label>("intel-group-0");
            Require(first.text.Contains(entry) && first.text.Contains(route) &&
                first.worldBound.xMax <= scroll.contentViewport.worldBound.xMax + 1, "long route IDs");
            if (preview) yield return host.CapturePreview("intel-long");
            var last = root.Q("intel-group-3");
            scroll.ScrollTo(last);
            yield return null;
            yield return null;
            Require(last.worldBound.yMax <= scroll.contentViewport.worldBound.yMax + 1, "long list scrolls to last group");
            if (preview) yield return host.CapturePreview("intel-long-last");
            Tap("intel-close");
            yield return null;
            Tap("workshop");
            yield return null;
            Require(host.Studio.Visible && !host.Studio.InCatalog && Editor.Current == draft && !Editor.Dirty,
                "intel returns to the same draft");
            Tap("exit");
            yield return null;
        }

        private IEnumerator CheckIntelChange(List<PlayerActionResult> results, bool bellport)
        {
            yield return DirectTrial(bellport ? "examples:bellport" : "base:twinwake");
            var b = host.ActiveBattle;
            for (int i = 0; i < 3; i++)
            {
                Tap("slot-" + i);
                yield return null;
                Tap(i == 0 ? "unit-snare" : "unit-beacon");
            }
            Tap("start");
            Tap("intel-open");
            yield return null;
            var all = root.Q("intel-all").worldBound.center;
            var close = root.Q("intel-close").worldBound.center;
            void CheckAnchors()
            {
                Require(Vector2.Distance(all, root.Q("intel-all").worldBound.center) <= 1 &&
                    Vector2.Distance(close, root.Q("intel-close").worldBound.center) <= 1,
                    "filtering or refreshing moved the intel controls");
            }
            Tap("intel-entry-1");
            if (bellport)
            {
                Require(results.Last().Intel.Count == 2, "south two");
                Tap("intel-all");
                Require(results.Last().Intel.Count == 5, "all five");
                Tap("intel-entry-0");
            }
            var seen = results.Last();
            Require(seen.Intel.Count == (bellport ? 3 : 0) && seen.Accepted == bellport &&
                (bellport || (seen.Issue == PlayerActionIssue.NoGroups && root.Q("intel-empty") != null)),
                "north three or a registered empty south");
            yield return null;
            CheckAnchors();
            if (preview) yield return host.CapturePreview(bellport ? "intel-north" : "intel-empty");
            int before = results.Count;
            host.Advance(bellport ? 380 : 205);
            yield return null;
            yield return null;
            var heading = root.Q<Label>("intel-heading").text;
            var summary = root.Q<Label>("intel-summary").text;
            CheckAnchors();
            Require(b.WaveIndex == 1 && b.WaveStartTick == b.Tick + 45 && heading.Contains("2 / 2") &&
                summary.Contains("4") && summary.Contains(bellport ? "6" : "8") &&
                root.Q(bellport ? "intel-entry-0" : "intel-entry-1").ClassListContains("current") &&
                root.Q("intel-empty") == null && results.Count == before && !b.Actions.OpeningIntelViewed,
                $"passive wave update at {b.Tick}/{b.WaveStartTick}: {heading} {summary}");
            if (preview) yield return host.CapturePreview(bellport ? "intel-north-next" : "intel-south-next");
            Tap("intel-close");
            yield return null;
            if (bellport)
            {
                Tap("start");
                int funds = b.Balance;
                Tap("intel-open");
                host.Advance(60);
                yield return null;
                Tap("intel-close");
                Require(b.IsPaused && b.Tick == 380 && b.Balance == funds, "paused inspection");
                Tap("slot-1");
                yield return null;
                var old = b.DeploymentAt(1);
                Tap("unit-watch");
                var current = b.DeploymentAt(1);
                Require(current != old && results.Last().Change == DeploymentChange.Replaced &&
                    results.Last().InstanceId == current.InstanceId, "paused replacement identity");
                Tap("withdraw");
                Require(b.IsPaused && b.DeploymentAt(1) == null && results.Last().Change == DeploymentChange.Withdrawn &&
                    results.Last().InstanceId == current.InstanceId && results.Last().SiteId == "north",
                    "paused withdrawal refers to the replacement");
            }
            Tap("workshop");
            yield return null;
        }
    }
}
