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
        private IEnumerator RevealPlanControl(string id)
        {
            yield return null;
            var inspector = root.Q<ScrollView>("inspector");
            inspector.ScrollTo(root.Q(id));
            yield return null;
            yield return null;
        }

        private IEnumerator CheckFirstFlight()
        {
            Tap("home-new");
            yield return null;
            Tap("road-mode");
            root.Q<IntegerField>("width").value = 11;
            root.Q<IntegerField>("height").value = 7;
            yield return null;
            Tap("create");
            yield return null;
            yield return null;
            root.Q<TextField>("map-title").value = PlayerText.T("高空试航", "First flight");
            Tap("place-core");
            Point(950, 450);
            Tap("place-entry");
            Point(150, 450);
            Point(150, 450, true);
            Require(Editor.Current.Sketch.Roads.Count == 0 && !Editor.Current.IsPlayable, "air-only endpoints");
            Tap("edit-plan");
            yield return null;
            Require(!root.Q("path-add").enabledSelf && root.Q("path-flight").enabledSelf, "no road required");
            Tap("path-flight");
            yield return null;
            Point(150, 450);
            Point(350, 50);
            Point(700, 150);
            yield return RevealPlanControl("trace-apply");
            if (preview) yield return host.CapturePreview("studio-first-flight");
            Tap("trace-apply");
            var authored = Editor.Current;
            Require(authored.IsPlayable && authored.Plan.Routes.Single().IsAir &&
                authored.Plan.Waves.Single().Groups.Single().Route == 0, "automatic first flying group");
            Tap("undo");
            Require(!Editor.Current.IsPlayable && Editor.Current.Plan == null, "undo first air route");
            Tap("redo");
            Require(Editor.Current == authored, "restore first air route");
            Tap("save");
            string file = files.Files().Single().Name;
            Click("exit");
            yield return null;
            yield return null;
            Require(files.Read(file).Draft.ToJson() == authored.ToJson(), "saved roadless stage");
            if (preview) yield return host.CapturePreview("studio-air-library");
            Tap("home-play");
            yield return null;
            host.Advance(0);
            var battle = host.ActiveBattle;
            var net = battle.Map.Network;
            Require(net.Roads.Count == 0 && net.Sites.Count > 0 && net.Sites.All(s => s.Kind == SiteKind.Platform),
                "only platforms are recommended without ground roads");
            Click("start");
            host.Advance(93);
            Require(battle.Runners.Count == 2 && battle.Runners.All(r => r.Airborne), "roadless air battle");
            if (preview) yield return host.CapturePreview("first-flight");
            Click("workshop");
            yield return null;
            File.Delete(Path.Combine(files.Folder, file));
            Click("home-refresh");
            Click("dir-samples");
            yield return null;
        }

        private IEnumerator CheckStriker(Battle battle)
        {
            host.Advance(100);
            var striker = battle.Runners.Single(r => r.Enemy == EnemyCatalog.Striker);
            var brute = battle.Runners.Single(r => r.Enemy == EnemyCatalog.Brute);
            var plane = GameObject.Find("Striker").transform;
            var heavy = GameObject.Find("Brute").transform;
            var heading = plane.forward;
            var stopped = plane.position;
            Require(striker.Attack == AttackPhase.Windup && striker.LastAdvance == 0 &&
                striker.TargetInstanceId == battle.DeploymentAt(1).InstanceId &&
                GameObject.Find("Glider") && GameObject.Find("Raider"), "four silhouettes and tower lock");
            if (preview) yield return host.CapturePreview("battle-windup");
            var heavyStart = heavy.position;
            host.Advance(.5);
            Require(brute.LastAdvance == brute.Stats.MoveSpeed && heavy.position.x > heavyStart.x &&
                Mathf.Abs(heavy.position.x - heavyStart.x -
                    (brute.Position.X - brute.PreviousPosition.X) / (2f * MapPosition.Scale)) < .001f,
                "heavy interpolates the actual partial step");
            host.Advance(8);
            Require(plane.position == stopped && plane.forward == heading &&
                battle.Tick == striker.ImpactTick, "striker holds its heading through windup");
            host.Advance(1);
            Require(striker.Attack == AttackPhase.Cooldown && striker.LastAdvance > 0 &&
                plane.position != stopped && battle.DeploymentAt(1).Life == 6 &&
                root.Q<Label>("selected-slot").text.Contains("6/8"), "impact damages tower and resumes flight");
            if (preview) yield return host.CapturePreview("battle-impact");
            host.Advance(90);
            Require(GameObject.Find("Beacon") == null, "destroyed tower removed");
            Debug.Log("HXLS_STRIKER Passed windup=100 impact=109 destroyed=199");
        }

        private IEnumerator CheckCancel()
        {
            var b = host.ActiveBattle;
            Tap("unit-snare");
            Tap("slot-1");
            yield return null;
            Tap("unit-beacon");
            var first = GameObject.Find("Beacon");
            var post = b.DeploymentAt(1);
            Tap("start");
            host.Advance(100);
            var striker = b.Runners.Single(r => r.Enemy == EnemyCatalog.Striker);
            var plane = GameObject.Find("Striker").transform;
            var stopped = plane.position;
            Require(striker.TargetInstanceId == post.InstanceId, "lock original beacon");
            Tap("start");
            Tap("withdraw");
            Tap("unit-beacon");
            host.Advance(30);
            Require(b.Tick == 100 && plane.position == stopped && striker.Target == null &&
                b.DeploymentAt(1).InstanceId != post.InstanceId && GameObject.Find("Beacon") != first &&
                b.DeploymentAt(1).Life == post.Stats.MaxHealth, "same type has a fresh model and cancels lock");
            Tap("start");
            host.Advance(1.5);
            Require(plane.position != stopped && striker.LastAdvance > 0 && striker.Attack == AttackPhase.Cooldown,
                "cancelled attack resumes immediately");
            host.Advance(8);
            Require(b.DeploymentAt(1).Life == post.Stats.MaxHealth, "old attack never strikes the new instance");
            Debug.Log("HXLS_CANCEL Passed paused=100 resumed=101");
        }

        private IEnumerator CheckAir()
        {
            var original = Editor.Current;
            var example = StageDraft.Parse(File.ReadAllText("examples/skyreach.json"));
            Require(original.ToJson() == example.CopyAs(original.Id).ToJson() && original.UnitCount == 16,
                "embedded Skyreach matches the distributed sample");
            RoadRoute Flight() => Editor.Current.Plan.Routes[1];
            Tap("path-row-1");
            yield return RevealPlanControl("air-detail");
            Require(Flight().IsAir && Flight().Length == 1466, "curved air route selected");
            if (preview) yield return host.CapturePreview("studio-air");
            Tap("air-straight");
            Require(Flight().Length == 1300 && Flight().Air.Controls.Count == 0, "direct flight");
            MovePoint(new MapPosition(750, 650), new MapPosition(750, 260));
            Require(Flight().Length > 1300 && Flight().Air.Controls.Count == 1, "bend direct flight");
            Tap("undo");
            Tap("undo");
            Require(Editor.Current == original && !Editor.Dirty, "one undo per flight adjustment");
            yield return null;
            MovePoint(new MapPosition(750, 50), new MapPosition(650, 210));
            Require(Flight().Length < 1466 && Flight().Air.Controls.Single().X < 670, "drag flight handle");
            Tap("undo");
            yield return RevealPlanControl("path-replace");
            Tap("path-replace");
            yield return null;
            Point(1080, 210);
            Click("trace-cancel");
            Require(Editor.Current == original && !Editor.Dirty, "cancel flight edit without history");

            yield return RevealPlanControl("path-flight");
            Tap("path-flight");
            yield return null;
            Point(100, 650);
            Point(400, 120);
            Point(900, 400);
            Point(900, 400, true);
            Point(1050, 250);
            yield return RevealPlanControl("trace-apply");
            Tap("trace-apply");
            var changed = Editor.Current;
            Require(changed.Plan.Routes.Count == 3 && changed.Plan.Routes[2].Air.Controls.Count == 2 &&
                changed.Sketch.Roads.SequenceEqual(original.Sketch.Roads), "new two-handle flight preserves roads");
            yield return RevealPlanControl("air-assign");
            Tap("air-assign");
            yield return null;
            Require(Editor.Current.Plan.Waves[0].Groups.Count == 3 && Editor.Current.Plan.Waves[0].Groups[2].Route == 2,
                "assign new flight to wave one");
            yield return RevealPlanControl("pattern-scatter");
            Tap("pattern-scatter");
            Tap("save");
            string file = files.Files().Single().Name;
            var saved = Editor.Current;
            Click("exit");
            yield return null;
            yield return OpenPlan(file);
            Require(!Editor.Dirty && Editor.Current.ToJson() == saved.ToJson() &&
                Editor.Current.Plan.Waves[0].Groups[2].Pattern == SpawnPattern.Scatter,
                "custom flight and scatter survive save and reopen");
            Click("exit");
            yield return null;
            File.Delete(Path.Combine(files.Folder, file));
            Click("home-refresh");
            Click("dir-samples");
            yield return null;
            yield return OpenPlan("examples:skyreach");

            Tap("path-row-1");
            yield return RevealPlanControl("air-assign");
            Tap("air-assign");
            yield return null;
            Require(root.Q("use-0-1") != null && root.Q("use-1-0") != null, "choose either air wave");
            Tap("use-0-1");
            yield return null;
            Require(!Editor.Dirty && Editor.Current.Plan.Waves[0].Groups.Count == 2 &&
                root.Q("plan-timeline").resolvedStyle.display == DisplayStyle.Flex &&
                root.Q("wave-tab-0").ClassListContains("selected") && root.Q<Label>("group-number").text.EndsWith("2"),
                "navigate to existing air wave");
            if (preview) yield return host.CapturePreview("studio-air-waves");
            Tap("test");
            yield return null;
            host.Advance(0);
            Click("slot-0");
            yield return null;
            Tap("unit-guard");
            Click("start");
            host.Advance(239);
            var battle = host.ActiveBattle;
            var flying = battle.Runners.Where(r => r.Airborne).ToArray();
            Require(flying.Length == 3 && flying.All(r => r.Life == 4 && r.HeldAt < 0) &&
                battle.Runners.Any(r => !r.Airborne && r.HeldAt == 0) && battle.Blocks == 1,
                "unharmed flight directly over a duel");
            var fleet = GameObject.Find("Glider").transform.parent.Cast<Transform>()
                .Where(t => t.name == "Glider" && t.gameObject.activeSelf).OrderBy(t => t.position.x).ToArray();
            Require(fleet.Length == 3 && fleet[0].forward.z > .25f && fleet[2].forward.z < -.25f &&
                fleet.All(t => t.forward.x > .7f && t.position.y > 1.5f &&
                    t.Find("Projection").position.y < .2f), "gliders turn along the arc above their projections");
            if (preview) yield return host.CapturePreview("skyreach");
            Click("reset");
            yield return null;
            host.Advance(0);
            foreach (int slot in new[] { 0, 1, 2 })
            {
                Click("slot-" + slot);
                yield return null;
                Tap(slot == 0 ? "unit-snare" : "unit-beacon");
            }
            if (preview) yield return host.CapturePreview("skyreach-deploy");
            battle = host.ActiveBattle;
            int airHits = 0;
            battle.Shot += (slot, unit) =>
            {
                if (!unit.Airborne) return;
                Require(battle.UnitAt(slot).IsRanged && unit.HeldAt < 0, "ranged air strike");
                airHits++;
            };
            Click("start");
            if (preview)
            {
                // Capture a hit on its simulation step.
                host.Advance(45);
                while (airHits == 0 && battle.Tick < 130)
                {
                    host.Advance(1);
                    yield return null;
                }
                yield return host.CapturePreview("skyreach-hit");
            }
            host.Advance(1200);
            Require(battle.State == Phase.Victory && battle.Tick == 988 && battle.Blocks == 6 &&
                battle.Defeated == 16 && battle.Health == 5 && airHits == 28, "Skyreach matches CLI");
            Click("workshop");
            yield return null;
            Click("exit");
            yield return null;
            Require(host.Studio.InCatalog && !files.Files().Any(), "clean air route library");
            yield return CheckFirstFlight();
            Debug.Log("HXLS_AIR Passed roadless=1 flights=7 airHits=28 blocks=6 tick=988");
        }
    }
}
