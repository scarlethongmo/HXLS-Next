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
        private IEnumerator CheckPatterns()
        {
            var original = Editor.Current;
            var sample = StageDraft.Parse(File.ReadAllText("examples/breakwater.json"));
            Require(original.ToJson() == sample.CopyAs(original.Id).ToJson() && original.UnitCount == 24,
                "embedded Breakwater matches the distributed sample");
            SpawnGroup Group(int index) => Editor.Current.Plan.Waves[0].Groups[index];

            Tap("plan-waves");
            yield return null;
            yield return null;
            TapLane(2);
            yield return null;
            var inspector = root.Q<ScrollView>("inspector");
            inspector.ScrollTo(root.Q("squad-help"));
            yield return null;
            yield return null;
            Require(root.Q("pattern-alternating").ClassListContains("selected") &&
                root.Q<IntegerField>("squad-count").value == 3 && Group(2).Count == 5,
                "two-one-two rows selected");
            if (preview) yield return host.CapturePreview("studio-patterns");
            Tap("squad-count-plus");
            Require(Group(2).Count == 6 && Group(2).LastSpawn == 562, "four rows are 2-1-2-1");
            Tap("undo");
            Require(Editor.Current == original, "whole rank undo");

            TapLane(0);
            yield return null;
            Tap("pattern-pairs");
            Require(Group(0).Pattern == SpawnPattern.Pairs && Group(0).Count == 6 && Group(0).Interval == 36,
                "pairs retain timing");
            yield return null;
            yield return DragDeparture(false, 210, -7);
            Require(Group(0).Pattern == SpawnPattern.Pairs && Group(0).At(1).Tick == 210 &&
                Group(0).LastSpawn == 282, "dragging one ring shifts the whole pair formation");
            Tap("undo");
            yield return null;
            Tap("squad-count-plus");
            Require(Group(0).Count == 8 && Group(0).LastSpawn == 108, "step by two enemies");
            Tap("pattern-alternating");
            Require(Group(0).Pattern == SpawnPattern.Alternating && Group(0).Count == 5, "switch to alternating");
            Tap("pattern-scatter");
            Require(Group(0).Pattern == SpawnPattern.Scatter && Group(0).Seed == 1, "switch to scatter");
            Tap("pattern-single");
            Require(Group(0).Pattern == SpawnPattern.Single && Group(0).Count == 5, "back to single");
            for (int i = 0; i < 5; i++) Click("undo");
            Require(Editor.Current == original && !Editor.Dirty, "preset changes undo atomically");

            TapLane(3);
            yield return null;
            inspector.ScrollTo(root.Q("squad-help"));
            yield return null;
            yield return null;
            Tap("pattern-reroll");
            Tap("squad-count-plus");
            yield return null;
            Require(Group(3).Count == 9 && Group(3).Seed == 3 && Group(3).Delay == 600, "scatter reroll and resize");
            if (preview) yield return host.CapturePreview("studio-scatter");
            var changed = Editor.Current;
            Tap("pattern-scatter");
            Require(Editor.Current == changed, "reselecting active preset keeps edits");
            Click("undo");
            Click("undo");
            Require(Editor.Current == original && !Editor.Dirty, "restore scatter sample");
            Click("redo");
            Click("redo");
            Require(Editor.Current == changed, "redo restores edited seed and count");
            root.Q<IntegerField>("squad-count").value = 25;
            Require(Group(3).Count == 25 && !root.Q("squad-count-plus").enabledSelf, "scatter count limit");
            Tap("save");
            string file = files.Files().Single().Name;
            var saved = Editor.Current;
            Click("exit");
            yield return null;
            yield return OpenPlan(file);
            Tap("plan-waves");
            yield return null;
            TapLane(3);
            yield return null;
            Require(!Editor.Dirty && Editor.Current.ToJson() == saved.ToJson() && Group(3).Seed == 3 &&
                root.Q<IntegerField>("squad-count").value == 25 && root.Q("pattern-scatter").ClassListContains("selected") &&
                Editor.Current.Plan.Waves[0].Departures.SequenceEqual(saved.Plan.Waves[0].Departures),
                "saved scatter schedule reopens in the inspector");
            Click("exit");
            yield return null;
            File.Delete(Path.Combine(files.Folder, file));
            Click("home-refresh");
            Click("dir-samples");
            yield return null;
            yield return OpenPlan("examples:breakwater");

            Tap("test");
            yield return null;
            host.Advance(0);
            Click("start");
            host.Advance(337);
            var battle = host.ActiveBattle;
            Require(battle.Spawned == 11 && battle.Runners.Skip(5).Select(r => r.Lateral)
                .SequenceEqual(new[] { -25, 25, -25, 25, -25, 25 }), "three pairs on the road");
            if (preview) yield return host.CapturePreview("breakwater-pairs");
            host.Advance(197);
            Require(battle.Spawned == 16 && battle.Runners.Where(r => r.Id >= 12).Select(r => r.Lateral)
                .SequenceEqual(new[] { -25, 25, 0, -25, 25 }), "alternating ranks on the road");
            if (preview) yield return host.CapturePreview("breakwater-alternating");
            Click("reset");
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
            host.Advance(790);
            // Fast-forwarding produces several seconds' worth of short-lived shot effects in one frame.
            if (preview) yield return new WaitForSeconds(.12f);
            for (int i = 0; i < 22; i++)
            {
                host.Advance(1);
                if (preview) yield return new WaitForSeconds(1f / Battle.TickRate);
            }
            Require(battle.Spawned == 24 && battle.Runners.Last().Lateral == 6, "scatter last departure");
            if (preview)
            {
                for (int i = 0; i < 13; i++)
                {
                    host.Advance(1);
                    yield return new WaitForSeconds(1f / Battle.TickRate);
                }
                yield return host.CapturePreview("breakwater-scatter");
            }
            host.Advance(1000);
            Require(battle.State == Phase.Victory && battle.Tick == 1072 && battle.Spawned == 24 &&
                battle.Defeated == 24 && battle.Blocks == 11 && battle.Health == 5, "Breakwater matches CLI");
            Click("workshop");
            yield return null;
            Click("exit");
            yield return null;
            Require(host.Studio.InCatalog && !files.Files().Any(), "clean pattern library");
            Debug.Log("HXLS_PATTERN Passed formations=4 spawned=24 blocks=11 tick=1072");
        }
    }
}
