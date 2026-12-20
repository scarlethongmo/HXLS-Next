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
        private IEnumerator DragDeparture(bool cancel, int expectedDelay = 60, float yOffset = 0)
        {
            var plot = root.Q("spawn-lanes");
            var marks = plot.Query<Label>(className: "time-mark").ToList();
            var row = plot.Q<Label>(className: "time-name");
            var start = new Vector2(marks[0].worldBound.center.x, row.worldBound.center.y + yOffset);
            var end = new Vector2(marks[1].worldBound.center.x, start.y);
            Require(root.panel.Pick(start) == plot, "timeline hit test " + start);
            var before = Editor.Current;
            Event Mouse(EventType type, Vector2 at) => new Event { type = type, button = 0, mousePosition = at };
            using (var down = PointerDownEvent.GetPooled(Mouse(EventType.MouseDown, start))) plot.SendEvent(down);
            Require(plot.HasPointerCapture(PointerId.mousePointerId),
                $"capture start cancel={cancel} at {start}, plot={plot.worldBound}, row={row.worldBound}");
            for (int i = 1; i <= 4; i++)
            {
                yield return null;
                Require(plot.HasPointerCapture(PointerId.mousePointerId) && Editor.Current == before,
                    $"timeline frame {i}, cancel={cancel}, capture={plot.HasPointerCapture(PointerId.mousePointerId)}, history={Editor.Current != before}");
                using var move = PointerMoveEvent.GetPooled(Mouse(EventType.MouseDrag, Vector2.Lerp(start, end, i / 4f)));
                plot.SendEvent(move);
            }
            if (cancel) plot.ReleasePointer(PointerId.mousePointerId);
            else
            {
                using var up = PointerUpEvent.GetPooled(Mouse(EventType.MouseUp, end));
                plot.SendEvent(up);
            }
            yield return null;
            Require(!plot.HasPointerCapture(PointerId.mousePointerId), "timeline release");
            if (cancel) Require(Editor.Current == before, "capture loss discards drag");
            else
            {
                int actual = Editor.Current.Plan.Waves[0].Groups[0].Delay;
                Require(actual == expectedDelay, $"drag {start} to {end}, expected {expectedDelay} ticks, got {actual}");
            }
        }

        private void TapLane(int index)
        {
            var plot = root.Q("spawn-lanes");
            var point = plot.Query<Label>(className: "time-name").ToList()[index].worldBound.center;
            Require(root.panel.Pick(point) == plot, "timeline lane hit test");
            using (var down = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, mousePosition = point, button = 0 }))
                plot.SendEvent(down);
            using (var up = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, mousePosition = point, button = 0 }))
                plot.SendEvent(up);
        }

        private IEnumerator UnusedBranch()
        {
            var original = Editor.Current;
            Tap("plan-waves");
            yield return null;
            Tap("wave-tab-1");
            yield return null;
            TapLane(1);
            Require(root.Q("squad-up").enabledSelf, "second group selected");
            Click("pattern-pairs");
            Tap("edit-roads");
            yield return null;
            Require(root.Q<IntegerField>("count").value == 3, "network inspector shows whole rows");
            Click("count-plus");
            var pairs = Editor.Current.Plan.Waves[1].Groups[1];
            Require(pairs.Count == 8 && pairs.Pattern == SpawnPattern.Pairs, "network stepper preserves pairs");
            Click("undo");
            Click("undo");
            Require(Editor.Current == original && !Editor.Dirty, "undo from network inspector");
            Tap("edit-plan");
            yield return null;
            Tap("plan-waves");
            yield return null;
            Tap("wave-tab-1");
            yield return null;
            TapLane(1);
            Click("squad-delete");
            Tap("plan-routes");
            yield return null;
            Tap("path-row-1");
            Click("path-delete");
            Tap("edit-roads");
            yield return null;
            Require(Editor.Current.Network.Entrances.Count == 2 && Editor.Current.Plan.Routes.Count == 1,
                "spare entrance and roads after deletion");
            Tap("test");
            yield return null;
            host.Advance(0);
            Click("workshop");
            yield return null;
            Click("undo");
            Click("undo");
            Require(Editor.Current == original && !Editor.Dirty, "restore old authored plan");
            Click("exit");
            yield return null;
        }

        private IEnumerator OpenPlan(string key)
        {
            var entry = CatalogCard(key);
            var list = root.Q<ScrollView>("home-list");
            yield return null;
            list.ScrollTo(root.Q<Button>(entry));
            yield return null;
            yield return null;
            Tap(entry);
            yield return null;
            Tap("home-edit");
            yield return null;
            yield return null;
            Tap("edit-plan");
            yield return null;
            Require(root.Q("plan-panel").resolvedStyle.display == DisplayStyle.Flex &&
                root.Q("settings").resolvedStyle.display == DisplayStyle.None, "plan workbench");
        }

        private IEnumerator CheckPlans()
        {
            yield return OpenPlan("examples:prism-bay");
            var prism = Editor.Current;
            Tap("path-adopt");
            Require(!Editor.Current.Sketch.AutomaticPlan && Editor.Current.Sketch.AutomaticSites,
                "adopt only paths");
            Click("undo");
            yield return null;
            Tap("path-add");
            yield return null;
            Point(50, 150);
            Click("trace-cancel");
            Require(Editor.Current == prism && !Editor.Dirty && Editor.CanRedo, "cancel has no history");
            Click("exit");
            yield return null;

            Require(root.Q("home-edit").worldBound.width > 40, "catalog actions visible after leaving Plan");
            yield return OpenPlan("base:twinwake");
            yield return UnusedBranch();
            yield return OpenPlan("examples:bellport");
            var original = Editor.Current;
            Require(original.Plan.Routes.Count == 3 && original.Plan.Waves.Count == 2, "Bellport sample");
            Require(File.ReadAllText("examples/bellport.json") is string sample &&
                StageDraft.Parse(sample).CopyAs(original.Id).ToJson() == original.ToJson(), "Bellport example matches the embedded stage");
            if (preview) yield return host.CapturePreview("studio-plan");
            Click("path-delete");
            Require(Editor.Current == original && root.Q("hint").ClassListContains("error"), "route in use");
            Tap("path-add");
            yield return null;
            Require(!root.Q("save").enabledSelf && !root.Q("test").enabledSelf, "no partial walk saves");
            Point(50, 550);
            Point(950, 350);
            Require(root.Q("hint").ClassListContains("error"), "cannot skip fork");
            Point(350, 350);
            Point(650, 600);
            Point(650, 600, true);
            if (preview) yield return host.CapturePreview("studio-trace");
            Point(950, 350);
            Point(1250, 350);
            root.Q<TextField>("path-name").value = "South bridge";
            Tap("trace-apply");
            yield return null;
            var custom = Editor.Current;
            Require(custom.Plan.Routes.Count == 4 && custom.Plan.Routes[3].Roads.SequenceEqual(new[] { 1, 4, 7 }) &&
                custom.Sketch.Roads.SequenceEqual(original.Sketch.Roads), "hand trace preserves physical roads");
            Click("undo");
            Require(Editor.Current == original, "one trace one undo");
            Click("redo");
            Require(root.Q("path-row-3").ClassListContains("selected") && Editor.Current == custom,
                "redo reselects the restored route");
            root.Q<TextField>("path-name").value = "Crossing";
            Require(Editor.Current.Plan.Routes[3].Name == "Crossing", "rename in inspector");
            Click("path-replace");
            yield return null;
            Point(50, 550);
            Point(350, 350);
            Point(650, 100);
            Point(950, 350);
            Point(1250, 350);
            Tap("trace-apply");
            Require(Editor.Current.Plan.Routes[3].Roads.SequenceEqual(new[] { 1, 2, 3, 7 }), "redraw walk");
            Click("path-delete");
            Require(Editor.Current.Plan.Routes.Count == 3, "delete unused path");
            Click("undo");
            Tap("plan-waves");
            yield return null;
            yield return null;
            Require(root.Q("spawn-lanes").worldBound.height > 100 && root.Q("map").worldBound.height > 145,
                "timeline and map fit");
            var before = Editor.Current;
            yield return CheckWorkbench("tool-rail", "inspector", "map", "plan-waves", 84, 318);
            if (preview) yield return host.CapturePreview("studio-waves");
            var savedSelection = Editor.Current;
            Click("squad-add");
            for (int i = 2; i < RoadPlan.MaxWaves; i++) Click("wave-add");
            yield return null;
            Tap("wave-tab-0");
            yield return null;
            Require(Editor.Current.Plan.Waves.Count == RoadPlan.MaxWaves &&
                Editor.Current.Plan.Waves[0].Groups.Count == RoadNetwork.MaxGroups &&
                !root.Q("wave-add").enabledSelf && !root.Q("squad-add").enabledSelf &&
                root.Q("wave-tab-7").worldBound.xMax < root.Q("time-scale").worldBound.xMin, "full timeline controls fit");
            Tap("time-scale");
            Require(root.Q("spawn-lanes").Query<Label>(className: "time-mark").ToList().Last().text == "30 s",
                "full delay range");
            Tap("time-scale");
            for (int i = 0; i < RoadPlan.MaxWaves - 1; i++) Click("undo");
            Require(Editor.Current == savedSelection, "timeline limit exercise restored the plan");
            yield return null;
            yield return DragDeparture(true);
            yield return DragDeparture(false);
            Tap("undo");
            Require(Editor.Current == before, "one drag one undo");
            Tap("redo");
            Tap("path-prev");
            Require(Editor.Current.Plan.Waves[0].Groups[0].Route == 3, "route selector wraps");
            Tap("squad-down");
            Require(Editor.Current.Plan.Waves[0].Groups[1].Route == 3, "shift group priority");
            Click("squad-add");
            Click("squad-count-plus");
            Click("squad-gap-plus");
            Click("squad-delay-plus");
            var added = Editor.Current.Plan.Waves[0].Groups.Last();
            Require(added.Count == 3 && added.Delay == 97 && added.Interval == 73, "new group stepper settings");
            Click("squad-delete");
            root.Q<ScrollView>("inspector").scrollOffset = Vector2.zero;
            yield return null;
            Tap("wave-add");
            Tap("wave-earlier");
            Tap("wave-wait-plus");
            Require(Editor.Current.Plan.Waves[1].Delay == 31 && Editor.Current.Plan.Waves.Count == 3, "wave order");
            Tap("wave-delete");
            yield return null;
            Tap("wave-tab-0");
            Tap("save");
            string file = files.Files().Single().Name;
            string saved = Editor.Current.ToJson();
            Click("exit");
            yield return null;
            yield return OpenPlan(file);
            Require(!Editor.Dirty && Editor.Current.ToJson() == saved && Editor.Current.Plan.Routes.Count == 4,
                "manual schedule saved and reopened");
            Tap("plan-waves");
            yield return null;
            Tap("test");
            yield return null;
            var battle = host.ActiveBattle;
            Click("start");
            host.Advance(61);
            Require(battle.Spawned == 2 && battle.Runners.Last().Route.Name == "Crossing", "edited route and delay in play");
            Click("workshop");
            yield return null;
            Require(root.Q("waves-panel").resolvedStyle.display == DisplayStyle.Flex &&
                !Editor.Dirty && Editor.Current.ToJson() == saved, "trial returns to waves");
            Click("exit");
            yield return null;
            File.Delete(Path.Combine(files.Folder, file));
            Click("home-refresh");
            Click("dir-samples");
            yield return null;
            yield return OpenPlan("examples:bellport");
            Tap("test");
            yield return null;
            host.Advance(0);
            foreach (int slot in new[] { 0, 1, 2 })
            {
                Click("slot-" + slot);
                yield return null;
                Tap(slot == 0 ? "unit-snare" : "unit-beacon");
            }
            battle = host.ActiveBattle;
            Click("start");
            host.Advance(156);
            if (preview) yield return host.CapturePreview("bellport");
            host.Advance(1000);
            Require(battle.State == Phase.Victory && battle.Tick == 805 && battle.Spawned == 11 &&
                battle.Defeated == 10 && battle.Blocks == 10 && battle.Health == 3, "Bellport matches CLI");
            Click("workshop");
            yield return null;
            Click("exit");
            yield return null;
            Require(host.Studio.InCatalog && !files.Files().Any(), "clean plan library");
            Debug.Log("HXLS_PLAN Passed waves=2 tick=805");

            yield return OpenPlan("examples:breakwater");
            yield return CheckPatterns();
            yield return CheckGroupEnemies();
            yield return CheckMoonhook();
            yield return OpenPlan("examples:skyreach");
            yield return CheckAir();
        }
    }
}
