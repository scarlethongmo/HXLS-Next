using System.Collections;
using System.IO;
using System.Linq;
using Hxls.Content;
using Hxls.Simulation;
using Hxls.Verification;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Layouts;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UIElements;
using static Hxls.Player.PlayerText;

namespace Hxls.Player
{
    internal sealed partial class StudioSmoke
    {
        private IEnumerator CheckMoonhook()
        {
            yield return OpenPlan("examples:moonhook");
            var original = Editor.Current;
            var example = StageDraft.Parse(File.ReadAllText("examples/moonhook.json"));
            Require(example.Id == "examples:moonhook" && example.CopyAs(original.Id).ToJson() == original.ToJson(),
                "Moonhook catalog and distributed copy match");
            Tap("plan-waves");
            yield return null;
            yield return null;
            TapLane(3);
            yield return null;
            Require(original.UnitCount == 9 && root.Q("enemy-striker").ClassListContains("selected") &&
                root.Q("pattern-scatter").ClassListContains("selected"), "Moonhook fourth group");
            if (preview) yield return host.CapturePreview("studio-moonhook");

            yield return CheckTrialShortcuts(original);
            Tap("test");
            yield return null;
            (Phase, int, int, int, int, int)? reference = null;
            foreach (int speed in new[] { 1, 2, 4 })
            {
                if (speed > 1) { Click("reset"); Click("pace"); yield return null; }
                yield return MoonhookTrades(speed);
                var end = host.ActiveBattle;
                var outcome = (end.State, end.Tick, end.Health, end.Defeated, end.Blocks, end.Balance);
                reference ??= outcome;
                Require(outcome == reference.Value, $"Moonhook {speed}x outcome differs");
            }

            Click("reset");
            yield return null;
            host.Advance(0);
            for (int i = 0; i < 3; i++)
            {
                Tap("slot-" + i);
                yield return null;
                Tap(i == 0 ? "unit-guard" : "unit-beacon");
            }
            var b = host.ActiveBattle;
            Tap("start");
            while (b.State == Phase.Running && !b.IsPaused && b.Tick < 120 * Battle.TickRate) host.Advance(1);
            CheckClosedSite(b, "fixed");
            if (preview) yield return host.CapturePreview("moonhook-end");
            Tap("workshop");
            yield return null;
            Require(Editor.Current == original && !Editor.Dirty, "battles never edit the sample");
            yield return MoonhookCapacity();
            Debug.Log("HXLS_MOONHOOK Passed speeds=1,2,4 cap=6000 swap=2320");
        }

        // Graphical smoke runs in a hidden window. Only the test device should
        // receive input there. Leave the desktop keyboard and focus policy alone.
        [InputControlLayout(canRunInBackground = true)]
        private sealed class TrialKeyboard : Keyboard { }

        private IEnumerator CheckTrialShortcuts(StageDraft original)
        {
            // Exercise the same polling path as Update, including a press and release
            // between frames. The test keyboard never sends keys to the desktop.
            InputSystem.RegisterLayout<TrialKeyboard>();
            var keyboard = InputSystem.AddDevice<TrialKeyboard>();
            IEnumerator Press(Key key)
            {
                host.HandleShortcuts(keyboard);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
                Require(keyboard[key].wasPressedThisFrame, $"Input System missed {key}");
                host.HandleShortcuts(keyboard);
                yield return null;
            }
            try
            {
                Require(keyboard.enabled && keyboard.canRunInBackground, "test keyboard active");
                yield return null;
                yield return Press(Key.F5);
                var trial = host.ActiveBattle;
                Require(!host.Studio.Visible && trial.Map.Id == original.Id, "F5 starts the edited map");
                yield return Press(Key.F5);
                Require(host.ActiveBattle == trial && trial.State == Phase.Planning && trial.Tick == 0 &&
                    !trial.Actions.OpeningIntelViewed, "F5 in a trial never confirms or views");
                Tap("slot-0");
                yield return null;
                Tap("unit-guard");
                Require(trial.Balance == 300, "paid before keyboard reset");
                Tap("intel-open");
                yield return null;
                Require(trial.Actions.OpeningIntelViewed && !root.Q("start").enabledInHierarchy,
                    "intel open before reset");
                yield return Press(Key.R);
                Require(host.ActiveBattle != trial && host.ActiveBattle.Map == trial.Map &&
                    host.ActiveBattle.Balance == 400 && host.ActiveBattle.DeploymentOrder.Count == 0 &&
                    !host.ActiveBattle.Actions.OpeningIntelViewed && root.Q("start").enabledInHierarchy,
                    "R restores an empty trial");
                var held = root.Q<Button>("unit-guard");
                var point = held.worldBound.center;
                Require(root.panel.Pick(point) == held, "guard card before keyboard reset");
                Event Mouse(EventType type) => new Event { type = type, button = 0, mousePosition = point, clickCount = 1 };
                using (var down = PointerDownEvent.GetPooled(Mouse(EventType.MouseDown))) held.SendEvent(down);
                var previous = host.ActiveBattle;
                yield return Press(Key.R);
                using (var up = PointerUpEvent.GetPooled(Mouse(EventType.MouseUp))) held.SendEvent(up);
                var fresh = host.ActiveBattle;
                Require(fresh != previous && held.panel == null && fresh.DeploymentOrder.Count == 0 &&
                    fresh.Balance == 400 && previous.DeploymentOrder.Count == 0, "R retires a held purchase");
                Tap("intel-open");
                yield return Press(Key.Escape);
                Require(!host.Studio.Visible && host.ActiveBattle == fresh && fresh.State == Phase.Planning &&
                    root.Q("intel-panel").resolvedStyle.display == DisplayStyle.None &&
                    root.focusController.focusedElement == root.Q("intel-open"), "first Esc only closes intel");
                yield return Press(Key.Escape);
                Require(host.Studio.Visible && Editor.Current == original && !Editor.Dirty, "Esc returns to editor");
                Debug.Log("HXLS_INTEL_KEYS Passed F5=planning R=clear Esc=panel,editor");
                Debug.Log("HXLS_KEYS Passed play=F5 reset=R editor=Esc");
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                InputSystem.RemoveLayout(nameof(TrialKeyboard));
            }
        }

        private IEnumerator MoonhookTrades(int speed)
        {
            var b = host.ActiveBattle;
            var trace = speed == 1 ? new MoonhookTrace(b) : null;
            // Keep the 1x transcript for .NET comparison. At higher speeds batch
            // steps up to the next input or observation, never across it.
            void Until(int tick, bool finish = false)
            {
                while (b.Tick < tick && b.State == Phase.Running && !b.IsPaused)
                {
                    int before = b.Tick;
                    int batch = System.Math.Min(speed, tick - before);
                    host.Advance((double)batch / speed);
                    Require(b.Tick == before + batch ||
                        (finish && b.State != Phase.Running && b.Tick > before && b.Tick < before + batch),
                        $"Moonhook {speed}x after {before}");
                    trace?.Frame();
                }
                if (!finish) Require(b.Tick == tick, $"Moonhook {speed}x boundary {tick}");
            }

            host.Advance(0);
            Tap("slot-0");
            yield return null;
            Tap("unit-guard");
            Tap("start");
            trace?.Frame();
            Until(30);
            Tap("slot-1");
            yield return null;
            Tap("unit-beacon");
            Require(b.Balance == 190 && b.UnitAt(1) == Roster.Beacon, "buy after first income");
            Until(145);
            var jet = b.Runners.Single(r => r.Id == 7);
            Require(jet.Enemy == EnemyCatalog.Striker && jet.Target == b.DeploymentAt(0) &&
                jet.ImpactTick == b.Tick && jet.LastAdvance == 0, "stationary on last windup boundary");
            Until(146);
            Require(jet.LastAdvance > 0 && b.DeploymentAt(0).Life == 8, "move on impact");
            Until(158);
            var held = b.DeploymentAt(0).Occupant;
            Tap("slot-0");
            yield return null;
            Tap("withdraw");
            Require(held.Id == 2 && held.HeldAt == -1 && b.Balance == 280, "withdraw releases the raider");
            Until(159);
            Require(held.LastAdvance > 0, "released raider moves");
            Tap("unit-snare");
            Until(235);
            Tap("slot-1");
            yield return null;
            var old = b.DeploymentAt(1);
            Require(jet.Target == old && jet.ImpactTick == b.Tick && jet.LastAdvance == 0, "locked on beacon");
            Tap("start");
            if (preview && speed == 1) yield return host.CapturePreview("moonhook-lock");
            Tap("unit-watch");
            host.Advance(30);
            trace?.Frame();
            Require(b.IsPaused && b.Tick == 235 && b.Balance == 160 && jet.Target == null &&
                b.DeploymentAt(1) != old && b.UnitAt(1) == Roster.Watch, "paused swap cancels old lock");
            Tap("start");
            Until(236);
            Require(jet.LastAdvance > 0 && b.DeploymentAt(1).Life == 10, "new instance takes no old hit");
            Until(244);
            var brute = b.DeploymentAt(0).Occupant;
            Until(245);
            Require(brute.Id == 6 && brute.HeldAt == -1 && brute.LastAdvance > 0 &&
                b.DeploymentAt(0) == null && b.Balance == 170, "destroyed trap releases brute without refund");
            Until(246);
            Tap("slot-2");
            yield return null;
            Tap("unit-beacon");
            Require(b.Balance == 50, "reinforce at rear");
            Until(120 * Battle.TickRate, finish: true);
            CheckClosedSite(b, $"trades-{speed}x");
            if (trace != null) SaveTrace(trace, "moonhook-unity.trace");
        }

        private static void SaveTrace(MoonhookTrace trace, string name)
        {
            Directory.CreateDirectory("local");
            trace.Save(Path.Combine("local", name));
        }

        private void CheckClosedSite(Battle b, string scenario)
        {
            Require(b.Tick > 0 && b.State == (b.Health > 0 ? Phase.Victory : Phase.Defeat) &&
                !root.Q("slot-2").enabledInHierarchy && !root.Q("withdraw").enabledInHierarchy &&
                !root.Q("unit-watch").enabledInHierarchy, "Moonhook must finish and close trading");
            if (b.DeploymentAt(2) == null)
                Require(root.Q<Label>("selected-slot").text == T("该单位已阵亡", "Unit lost."),
                    "terminal casualty does not prompt a new selection");
            Debug.Log($"HXLS_MOONHOOK_RESULT {scenario} {b.State} tick={b.Tick} health={b.Health} " +
                $"defeated={b.Defeated} blocks={b.Blocks} funds={b.Balance}");
        }

        private IEnumerator MoonhookCapacity()
        {
            // Extend a throwaway copy via the same number fields. No clock or balance overrides.
            Tap("edit-roads");
            yield return null;
            root.Q<IntegerField>("health").value = 100;
            Tap("edit-plan");
            yield return null;
            Tap("plan-waves");
            yield return null;
            yield return null;
            TapLane(0);
            root.Q<IntegerField>("squad-count").value = 25;
            root.Q<IntegerField>("squad-gap").value = 300;
            Require(Editor.Dirty && Editor.Current.UnitCount == 32, "long Moonhook trial");
            Tap("test");
            yield return null;
            var b = host.ActiveBattle;
            Tap("slot-1");
            yield return null;
            Tap("start");
            host.Advance(5999);
            Require(b.Tick == 5999 && b.Balance == 2390, "last step before cap");
            host.Advance(1);
            Require(b.Balance == 2400 && root.Q<Label>("balance").text.Contains("2400 / 2400") &&
                root.Q<Label>("income").text == T("已达上限", "At capacity"), "income stops at cap");
            if (preview) yield return host.CapturePreview("moonhook-cap");
            host.Advance(30);
            Require(b.Balance == 2400, "extra period does not overflow");
            Tap("unit-beacon");
            Require(b.Balance == 2280, "no hidden bank");
            host.Advance(360);
            Require(b.Tick == 6390 && b.Balance == 2400, "earned refill");
            Tap("unit-watch");
            Require(b.Balance == 2320 && b.UnitAt(1) == Roster.Watch, "cap applied after netting");
            Tap("workshop");
            yield return null;
            Tap("exit");
            yield return null;
            Click("discard");
            yield return null;
            Require(host.Studio.InCatalog && !files.Files().Any(), "long variant stays unsaved");
        }
    }
}
