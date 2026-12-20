using System.Collections;
using System.IO;
using System.Linq;
using Hxls.Content;
using UnityEngine;
using UnityEngine.UIElements;
using static Hxls.Player.PlayerText;

namespace Hxls.Player
{
    internal sealed partial class StudioSmoke
    {
        private IEnumerator CheckDiagnostics()
        {
            var battle = host.ActiveBattle;
            int tick = battle.Tick;
            yield return OpenPlan("examples:prism-bay");
            var original = Editor.Current;
            var progress = root.Q<Slider>("route-progress");
            void Sample(RoadRoute route, int percent)
            {
                progress.value = percent;
                Require(host.Studio.PreviewPosition.Equals(route.PositionAt(route.Length * percent / 100)),
                    $"preview {route.Id} at {percent}%");
            }

            Require(original.Plan.Routes.Count == 3, "three independent paths");
            Sample(original.Plan.Routes[0], 55);
            Require(host.Studio.PreviewPosition.Value.Y > 350, "north road crosses towards ebb");
            Click("edit-roads");
            yield return null;
            Point(450, 350);
            Point(450, 350, true);
            Click("edit-plan");
            Require(Editor.Current.Plan.Routes.Count == 5, "junction paths");
            Sample(Editor.Current.Plan.Routes[0], 60);
            Click("undo");
            Require(Editor.Current == original && progress.value == 0 && Editor.CanRedo, "junction undo clears progress");
            Click("path-row-2");
            Sample(original.Plan.Routes[2], 55);
            Require(host.Studio.PreviewPosition.Value.Y < 350 && Editor.CanRedo, "south road crosses towards flow");

            Click("edit-roads");
            yield return null;
            Tap("remove");
            Point(750, 450);
            Point(750, 250);
            var broken = Editor.Current;
            Require(broken.Sketch.Roads.All(r => r.Id != "r3" && r.Id != "r7") &&
                !root.Q("test").enabledSelf && root.Q("save").enabledSelf, "two missing links");
            Tap("check-map");
            yield return null;
            Require(root.Q("issue-1") != null && root.Q("issue-2") == null, "two blockers");
            if (preview) yield return host.CapturePreview("studio-check");
            Tap("issue-0");
            yield return null;
            Require(host.Studio.LocatedPoint == "ebb" && root.Q("link").ClassListContains("selected"), "locate ebb");
            Tap("check-map");
            yield return null;
            Tap("issue-1");
            yield return null;
            Require(host.Studio.LocatedPoint == "flow" && Editor.Current == broken && Editor.Dirty, "locate flow");
            if (preview) yield return host.CapturePreview("studio-locate");
            Point(650, 150);
            Point(850, 350);
            void OneIssue()
            {
                Click("check-map");
                Require(root.Q("issue-1") == null && root.Q("issue-0").Q<Label>().text.Contains("ebb"), "one repair");
                Click("cancel");
            }
            OneIssue();
            Click("undo");
            Require(Editor.Current == broken && Editor.CanRedo, "inspection does not consume undo");
            Click("check-map");
            Require(root.Q("issue-1") != null, "both errors restored");
            Click("cancel");
            Click("redo");
            OneIssue();
            Click("undo");
            Click("undo");
            Click("undo");
            Require(Editor.Current == original && !Editor.Dirty, "original topology restored");
            Click("edit-sites");
            yield return null;
            Click("site-empty");
            Click("check-map");
            Click("issue-0");
            yield return null;
            Require(root.Q("edit-sites").ClassListContains("selected") && !Editor.Current.IsPlayable, "site guidance");
            Click("edit-plan");
            Sample(Editor.Current.Plan.Routes[0], 50);
            Click("undo");
            Click("path-add");
            Require(!root.Q("check-map").enabledSelf && host.Studio.PreviewPosition == null, "trace isolated");
            Click("trace-cancel");
            Require(Editor.Current == original && !Editor.Dirty, "cancel trace");
            Click("exit");

            yield return OpenPlan("examples:bellport");
            var bell = Editor.Current;
            Click("path-row-2");
            Click("path-delete");
            Require(Editor.Current == bell && !Editor.Dirty && root.Q("hint").ClassListContains("error"), "bridge protected");
            Click("check-map");
            Require(root.Q("issue-0") == null, "refusal is not a blocker");
            Click("cancel");
            yield return null;
            Tap("route-uses");
            yield return null;
            Require(root.Q("use-0-2") != null && root.Q("use-1-0") != null, "all bridge references");
            if (preview) yield return host.CapturePreview("studio-references");
            Tap("use-0-2");
            yield return null;
            yield return null;
            Require(root.Q("wave-tab-0").ClassListContains("selected") && root.Q<Label>("group-number").text.EndsWith("3"),
                "first bridge reference");
            if (preview) yield return host.CapturePreview("studio-reference-wave");
            Tap("show-route");
            yield return null;
            yield return null;
            Require(root.Q("path-row-2").ClassListContains("selected"), "back to bridge");
            Tap("route-uses");
            yield return null;
            Tap("use-1-0");
            yield return null;
            yield return null;
            Require(root.Q("wave-tab-1").ClassListContains("selected") && root.Q<Label>("group-number").text.EndsWith("1"),
                "second bridge reference");
            Click("path-next");
            Click("show-route");
            yield return null;
            Click("path-row-2");
            Click("route-uses");
            Require(root.Q("use-0-2") != null && root.Q("use-1-0") == null, "bridge after reassignment");
            Click("cancel");
            Click("undo");
            Require(Editor.Current == bell && !Editor.Dirty, "bridge references were read-only");
            Click("exit");

            yield return OpenPlan("examples:moonhook");
            var moon = Editor.Current;
            yield return DragProgress(progress);
            for (int i = 0; i < 2; i++)
            {
                Click("path-row-" + i);
                Click("route-uses");
                Require(root.Q("use-0-" + (i * 2)) != null && root.Q("use-0-" + (i * 2 + 1)) != null &&
                    root.Query<Button>(className: "jump").ToList().Count == 2, "Dike and Arc groups");
                Click("cancel");
                var route = moon.Plan.Routes[i];
                Sample(route, 0);
                Sample(route, 100);
                Sample(route, 50);
                yield return null;
                if (preview) yield return host.CapturePreview(i == 0 ? "studio-preview-ground" : "studio-preview-air");
            }
            Require(Editor.Current == moon && !Editor.CanUndo && !Editor.Dirty, "preview has no history");
            Click("route-uses");
            yield return null;
            Click("use-0-3");
            yield return null;
            yield return null;
            Click("path-prev");
            Require(root.Q("enemy-raider").ClassListContains("selected"), "switch to ground");
            Click("undo");
            Require(Editor.Current == moon && root.Q("enemy-striker").ClassListContains("selected") &&
                root.Q<Label>("group-number").text.EndsWith("4"), "restore striker and selection");
            Click("path-prev");
            Click("show-route");
            yield return null;
            Click("path-row-1");
            Click("route-uses");
            yield return null;
            Click("use-0-2");
            yield return null;
            yield return null;
            Click("path-prev");
            Click("show-route");
            yield return null;
            Click("path-row-1");
            Click("route-uses");
            Require(root.Query<Button>(className: "jump").ToList().Count == 0 && Editor.Current.IsPlayable, "unused route");
            Click("cancel");
            Sample(Editor.Current.Plan.Routes[1], 50);
            Click("undo");
            Click("undo");
            Require(Editor.Current == moon && !Editor.Dirty && battle == host.ActiveBattle && tick == battle.Tick,
                "inspection preserves battle and draft");
            Click("exit");
            yield return BrokenImport();
            Debug.Log("HXLS_DIAGNOSTICS Passed");
        }

        private IEnumerator DragProgress(Slider progress)
        {
            var thumb = progress.Q(className: "unity-base-slider__dragger");
            var from = thumb.worldBound.center;
            var to = progress.worldBound.center;
            var target = root.panel.Pick(from);
            Event Mouse(EventType type, Vector2 at) => new Event { type = type, button = 0, mousePosition = at };
            using (var down = PointerDownEvent.GetPooled(Mouse(EventType.MouseDown, from))) target.SendEvent(down);
            yield return null;
            var drag = root.panel.GetCapturingElement(PointerId.mousePointerId);
            Require(drag != null, "preview slider captures pointer");
            using (var move = PointerMoveEvent.GetPooled(Mouse(EventType.MouseDrag, to))) drag.SendEvent(move);
            using (var up = PointerUpEvent.GetPooled(Mouse(EventType.MouseUp, to))) drag.SendEvent(up);
            Require(Mathf.Abs(progress.value - 50) < 3 && !Editor.Dirty && !Editor.CanUndo, "drag route preview");
            yield return null;
        }

        private IEnumerator BrokenImport()
        {
            string original = File.ReadAllText("examples/bellport.json");
            int index = original.LastIndexOf("bridge", System.StringComparison.Ordinal);
            string invalid = original.Remove(index, 6).Insert(index, "missing-route");
            string copy = Path.Combine(files.Folder, "diagnostics.json");
            void ErrorIn(string view)
            {
                var label = root.Q(view).Q<Label>(className: "file-error");
                Require(label != null && !label.enableRichText && label.text.Contains("diagnostics.json") &&
                    label.text.Contains("missing-route") && label.text.Contains(T("第 2 波", "Wave 2")) &&
                    label.text.Contains(T("第 1 队", "Group 1")) && !label.text.Contains(files.Folder), view + " diagnosis");
            }

            // Only the isolated smoke library changes. Start with a readable card, then invalidate it on disk.
            File.WriteAllText(copy, original);
            Click("home-refresh");
            Click("dir-all");
            yield return null;
            File.WriteAllText(copy, invalid);
            Click("home-edit");
            yield return null;
            ErrorIn("overlay");
            Click("cancel");
            ErrorIn("home-list");
            yield return null;
            if (preview) yield return host.CapturePreview("studio-import-home");
            Click("dir-samples");
            yield return null;
            yield return OpenPlan("examples:bellport");
            root.Q<TextField>("map-title").value = "Local edit";
            var edited = Editor.Current;
            Click("open");
            yield return null;
            ErrorIn("overlay");
            if (preview) yield return host.CapturePreview("studio-import-problem");
            Click("cancel");
            File.WriteAllText(copy, original);
            Click("open");
            yield return null;
            File.WriteAllText(copy, invalid);
            Click("item-1");
            yield return null;
            Click("discard");
            yield return null;
            ErrorIn("overlay");
            Require(edited == Editor.Current && Editor.Dirty && File.ReadAllText(copy) == invalid &&
                File.ReadAllText("examples/bellport.json") == original, "preserve draft and both sources");
            Click("cancel");
            Click("undo");
            Require(!Editor.Dirty, "read failure preserves undo");
            Click("exit");
            yield return null;
            // Reuse the isolated library to check both localized duplicate-key hints.
            string quay = File.ReadAllText("examples/quay-drill.json");
            var example = StageDraft.Parse(quay);
            foreach (var field in new[] { "initialBalance", "defenders" })
            {
                string key = "\"" + field + "\"";
                string value = field == "initialBalance" ? "210" : "[\"base:guard\"]";
                File.WriteAllText(copy, quay.Replace(key, key + ":" + value + "," + key));
                Click("home-refresh");
                Click("dir-all");
                yield return null;
                var error = root.Q("home-list").Q<Label>(className: "file-error");
                Require(error != null && error.text.Contains("rules." + field) &&
                    error.text.Contains(T("只能出现一次", "exactly once")) &&
                    error.text.Contains(field == "initialBalance" ? "2400" : "1–4"), "rules import " + field);
                if (preview) yield return host.CapturePreview("studio-import-" + field);
            }
            File.Delete(copy);
            Click("home-refresh");
            Click("dir-samples");
            yield return null;
            Click(CatalogCard("examples:quay-drill"));
            yield return null;
            Click("home-play");
            var battle = host.ActiveBattle;
            Require(battle.Map.Id == "examples:quay-drill" && battle.Balance == 210 &&
                battle.DeploymentOrder.Count == 0, "Quay Drill planning");
            yield return null;
            if (preview) yield return host.CapturePreview("quay-drill");
            Click("workshop");
            yield return null;
            Click("home-edit");
            yield return null;
            Require(example.CopyAs(Editor.Current.Id).ToJson() == Editor.Current.ToJson(), "Quay Drill catalog copy");
            Click("stage-rules");
            yield return null;
            if (preview) yield return host.CapturePreview("studio-quay-rules");
            Click("cancel");
            Click("exit");
            yield return null;
        }
    }
}
