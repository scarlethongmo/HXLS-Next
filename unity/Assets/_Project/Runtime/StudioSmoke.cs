using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Hxls.Content;
using Hxls.Simulation;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hxls.Player
{
    // Standalone integration check. Only started by -hxlsStudioSmoke, in a fresh temporary library.
    internal sealed partial class StudioSmoke
    {
        private readonly TidewayPlayer host;
        private readonly VisualElement root;
        private readonly DraftLibrary files;
        private readonly bool preview;
        private StudioDocument Editor => host.Studio.Document;

        // Samples use stable IDs. Saved and imported drafts use their actual file names.
        private string CatalogCard(string key)
        {
            var card = root.Q<ScrollView>("home-list").contentContainer.Children().OfType<Button>()
                .SingleOrDefault(item => item.userData as string == key);
            Require(card != null, "missing catalog entry " + key);
            return card.name;
        }

        public StudioSmoke(TidewayPlayer host, VisualElement root, DraftLibrary files, bool preview)
        {
            this.host = host;
            this.root = root;
            this.files = files;
            this.preview = preview;
        }

        public IEnumerator Run()
        {
            bool actionsOnly = Array.IndexOf(Environment.GetCommandLineArgs(), "-hxlsActionsOnly") >= 0;
            var stack = new Stack<IEnumerator>();
            stack.Push(Check(actionsOnly));
            while (stack.Count > 0)
            {
                var steps = stack.Peek();
                try
                {
                    if (!steps.MoveNext()) { stack.Pop(); continue; }
                    if (steps.Current is IEnumerator nested) { stack.Push(nested); continue; }
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                    Application.Quit(1);
                    yield break;
                }
                yield return steps.Current;
            }
            // Only the full suite reaches the final player-loop quit check.
            if (actionsOnly) Application.Quit(0);
            else Debug.Log("HXLS_STUDIO Passed");
        }

        private static void Require(bool value, string reason)
        {
            if (!value) throw new InvalidOperationException("Studio smoke: " + reason);
        }

        private void Click(string name)
        {
            var b = root.Q<Button>(name);
            Require(b != null && b.enabledInHierarchy && b.resolvedStyle.display != DisplayStyle.None, name);
            b.Focus();
            using var submit = NavigationSubmitEvent.GetPooled();
            b.SendEvent(submit);
        }

        private void Tap(string name, int clickCount = 1)
        {
            // A capture can resume at end of frame. Reset then replaces the HUD
            // buttons before the next layout pass. Picking resolves the current
            // layout without dispatching input or advancing the simulation.
            root.panel.Pick(Vector2.zero);
            var button = root.Q<Button>(name);
            Require(button != null && button.worldBound.width > 0 && button.worldBound.height > 0,
                "button has no layout: " + name);
            var point = button.worldBound.center;
            var hit = root.panel.Pick(point);
            Require(hit == button || hit?.GetFirstAncestorOfType<Button>() == button,
                $"button hit test {name} at {point} hit {hit?.name} ({hit?.GetType().Name})");
            Event Mouse(EventType type) => new Event { type = type, button = 0, mousePosition = point, clickCount = clickCount };
            using (var down = PointerDownEvent.GetPooled(Mouse(EventType.MouseDown)))
                button.SendEvent(down);
            using (var up = PointerUpEvent.GetPooled(Mouse(EventType.MouseUp)))
                button.SendEvent(up);
        }

        private void Stroke(int button, params int[] cells)
        {
            var map = root.Q("map");
            Event Pointer(EventType type, int index) =>
                new Event { type = type, button = button, mousePosition = host.Studio.PanelPoint(cells[index]) };
            using (var down = PointerDownEvent.GetPooled(Pointer(EventType.MouseDown, 0))) map.SendEvent(down);
            for (int i = 1; i < cells.Length; i++)
            {
                using var move = PointerMoveEvent.GetPooled(Pointer(EventType.MouseDrag, i));
                map.SendEvent(move);
            }
            using var up = PointerUpEvent.GetPooled(Pointer(EventType.MouseUp, cells.Length - 1));
            map.SendEvent(up);
        }

        private void MovePoint(MapPosition from, MapPosition to)
        {
            var map = root.Q("map");
            Event Pointer(EventType type, MapPosition point) =>
                new Event { type = type, button = 0, mousePosition = host.Studio.PanelPoint(point) };
            using (var down = PointerDownEvent.GetPooled(Pointer(EventType.MouseDown, from))) map.SendEvent(down);
            using (var move = PointerMoveEvent.GetPooled(Pointer(EventType.MouseDrag, to))) map.SendEvent(move);
            using (var up = PointerUpEvent.GetPooled(Pointer(EventType.MouseUp, to))) map.SendEvent(up);
        }

        private void EditBend(MapPosition at, bool remove = false)
        {
            var map = root.Q("map");
            var point = host.Studio.PanelPoint(at);
            Event Pointer(EventType type) => new Event { type = type, button = remove ? 1 : 0,
                clickCount = remove ? 1 : 2, mousePosition = point };
            using (var down = PointerDownEvent.GetPooled(Pointer(EventType.MouseDown))) map.SendEvent(down);
            using (var up = PointerUpEvent.GetPooled(Pointer(EventType.MouseUp))) map.SendEvent(up);
        }

        private IEnumerator Twinwake()
        {
            Tap("twinwake");
            yield return null;
            yield return null;
            var template = Editor.Current;
            var net = template.Network;
            Require(net != null && net.Routes.Count == 2 && net.Waves.Count == 2 &&
                template.Id.StartsWith("local:", StringComparison.Ordinal), "independent Twinwake template");
            int joint = net.Sites[0].Point;
            var origin = net.Points[joint].Position;
            var newBend = new MapPosition(805, 450);
            EditBend(newBend);
            Require(Editor.Current.Network.Routes.All(r => r.Roads.Count == 7), "split one shared road");
            EditBend(newBend, true);
            Require(Editor.Current.ToJson() == template.ToJson(), "collapse shared bend");
            Click("undo");
            Click("undo");
            EditBend(origin, true);
            Require(Editor.Current == template && Editor.CanRedo, "keep junction and history");
            Tap("snap");
            MovePoint(origin, new MapPosition(684, 464));
            Require(Editor.Current.Network.Points[joint].Position.Equals(new MapPosition(650, 450)), "snap to grid center");
            Click("undo");
            Require(Editor.Current == template && !Editor.Dirty, "one drag, one undo");
            Tap("snap");
            MovePoint(origin, new MapPosition(719, 467));
            foreach (var route in Editor.Current.Network.Routes)
                Require(route.PositionAt(route.Offsets[3]).Equals(new MapPosition(719, 467)), "both routes moved");
            Click("undo");
            Click("redo");
            Require(Editor.Current.Network.Points[joint].Position.X == 719, "shared site redo");
            Click("undo");
            Tap("next-group");
            yield return null;
            Tap("next-group");
            yield return null;
            if (preview) yield return host.CapturePreview("studio-twinwake");
            Click("delay-plus");
            Require(Editor.Current.Network.Waves[1].Groups[1].Delay == 21 && Editor.Current.Network.Waves[1].Groups[0].Delay == 0,
                "edit one formation");
            Click("undo");
            Require(Editor.Current == template, "restore template before replay");
            Click("test");
            yield return null;
            List<string> reference = null;
            foreach (int speed in new[] { 1, 2, 4 })
            {
                if (speed > 1) { Click("reset"); Click("pace"); yield return null; }
                var b = host.ActiveBattle;
                host.Advance(0);
                var shots = new List<string>();
                b.Shot += (slot, target) => shots.Add($"{b.Tick}/{slot}/{target.Id}/{target.Life}/{b.Blocks}/{b.Spawned}");
                Require(host.PointAtBoard(host.ScreenPoint(1), false) == 1 && b.DeploymentOrder.Count == 0, "hover, no purchase");
                if (preview && speed == 1)
                {
                    host.Advance(0);
                    yield return host.CapturePreview("twinwake-deploy");
                }
                foreach (int slot in new[] { 0, 1, 2 })
                {
                    Require(host.PointAtBoard(host.ScreenPoint(slot), true) == slot, "pick authored station");
                    yield return null;
                    Tap(slot == 0 ? "unit-snare" : "unit-beacon");
                }
                Require(b.DeploymentOrder.SequenceEqual(new[] { 0, 1, 2 }), "gate and both platforms");
                Click("start");
                host.Advance(1);
                Require(b.Tick == speed, "playtest speed");
                if (preview && speed == 1)
                {
                    host.Advance(295);
                    for (int frame = 0; frame < 24; frame++) { host.Advance(4); yield return null; }
                    Require(b.Tick == 392 && b.Runners.Any(x => x.HeldAt == 0), "visible interception");
                    yield return host.CapturePreview("twinwake");
                }
                host.Advance(800);
                Require(b.State == Phase.Victory && b.Tick == 665 && b.Defeated == 10 && b.Health == 2 &&
                    b.Blocks == 10 && b.WaveStartTick == 250 && shots.Count == 42, "Twinwake replay");
                if (reference == null) reference = shots;
                else Require(reference.SequenceEqual(shots), "identical shot frames at all speeds");
            }
            Click("reset");
            host.Advance(0);
            foreach (int slot in new[] { 1, 2 })
            {
                host.PointAtBoard(host.ScreenPoint(slot), true);
                yield return null;
                Tap("unit-beacon");
            }
            Click("start");
            host.Advance(200);
            Require(host.ActiveBattle.State == Phase.Defeat && host.ActiveBattle.Tick == 665 &&
                host.ActiveBattle.Defeated == 8, "undefended junction");
            Click("workshop");
            yield return null;
            Require(Editor.Current == template && Editor.CanRedo, "restore network editing history");
            MovePoint(origin, new MapPosition(719, 467));
            Click("save");
            var snapshot = Editor.Current;
            string saved = files.Files().Single().Name;
            Click("open");
            yield return null;
            Click("template");
            yield return null;
            Require(Editor.Current.Network == null, "switch to grid");
            Click("open");
            yield return null;
            yield return null;
            Tap("item-1");
            Require(Editor.Current.ToJson() == snapshot.ToJson(), "reopen edited Twinwake");
            Click("test");
            Require(host.ActiveBattle.Map.Network.Points[joint].Position.X == 719, "play edited snapshot");
            Click("workshop");
            Click("open");
            yield return null;
            Click("template");
            yield return null;
            File.Delete(Path.Combine(files.Folder, saved));
            Debug.Log("HXLS_TWINWAKE Passed speeds=1,2,4 shots=42 blocks=10 tick=665 noGate=665");
        }

        private void Point(int x, int y, bool right = false)
        {
            var map = root.Q("map");
            var cursor = host.Studio.PanelPoint(new MapPosition(x, y));
            Require(root.panel.Pick(cursor) == map, $"map hit {x}, {y}");
            Event Pointer(EventType type) => new Event { type = type, button = right ? 1 : 0,
                clickCount = 1, mousePosition = cursor };
            using (var move = PointerMoveEvent.GetPooled(Pointer(EventType.MouseMove))) map.SendEvent(move);
            using (var down = PointerDownEvent.GetPooled(Pointer(EventType.MouseDown))) map.SendEvent(down);
            using (var up = PointerUpEvent.GetPooled(Pointer(EventType.MouseUp))) map.SendEvent(up);
        }

        private IEnumerator PrismBay()
        {
            Tap("new");
            yield return null;
            Tap("road-mode");
            root.Q<IntegerField>("width").value = 11;
            root.Q<IntegerField>("height").value = 7;
            yield return null;
            if (preview) yield return host.CapturePreview("studio-roads");
            Tap("create");
            yield return null;
            yield return null;
            Require(Editor.Current.Sketch?.Points.Count == 0 && !root.Q("test").enabledSelf,
                "blank road sketch");
            root.Q<TextField>("map-title").value = PlayerText.T("折光湾", "Prism Bay");
            // Default tools let a beginner finish a map without switching tools for each bend.
            Point(150, 250);
            Point(450, 250);
            Tap("place-core");
            Point(850, 250);
            Require(Editor.Current.Sketch.Preview?.Routes.Single().Nodes.Count == 3, "finish with core tool");
            Tap("place-entry");
            Point(650, 550);
            Point(650, 250);
            Require(Editor.Current.Sketch.Preview?.Routes.Count == 2 && Editor.Current.Sketch.Points.Count == 5,
                "merge into the middle of a road");
            for (int i = 0; i < 5; i++) Click("undo");
            Require(Editor.Current.Sketch.Points.Count == 0, "undo all starter edits");
            Tap("check-map");
            yield return null;
            Tap("issue-1");
            yield return null;
            Require(root.Q("place-core").ClassListContains("selected") &&
                root.Q<Label>("sketch-check").text == PlayerText.T("缺少核心。选择核心后点击空地或终点。", "Missing core. Use Core on open space or a dead end.") &&
                Editor.CanRedo, "select missing core without losing history");
            if (preview) yield return host.CapturePreview("studio-missing-core");
            Point(1050, 350);
            Require(Editor.Current.Sketch.Issue == SketchIssue.MissingEntrance &&
                root.Q<Label>("sketch-check").text != PlayerText.T("缺少核心。选择核心后点击空地或终点。", "Missing core. Use Core on open space or a dead end."),
                "placing the core clears the old selection");
            Tap("place-entry");
            Point(50, 150);
            Point(250, 150);
            Point(650, 550);
            Point(850, 350);
            Point(850, 350, true);
            Require(Editor.Current.Sketch.Issue == SketchIssue.DeadEnd &&
                Editor.Current.Sketch.ProblemPoint == 4 && !root.Q("test").enabledSelf, "unfinished branch");
            Tap("save");
            string saved = files.Files().Single().Name;
            var first = files.Read(saved);
            Require(first.Draft.ToJson() == Editor.Current.ToJson() && !Editor.Dirty, "save half-built network");
            yield return null;
            if (preview) yield return host.CapturePreview("studio-unfinished");

            Tap("twinwake");
            yield return null;
            Tap("open");
            yield return null;
            yield return null;
            Tap("item-1");
            yield return null;
            Require(Editor.Current.ToJson() == first.Draft.ToJson(), "reopen graph without a preview");
            Tap("sketch-snap");
            Tap("link");
            Point(850, 350);
            Point(1050, 350);
            Require(Editor.Current.IsPlayable, "first complete route");
            Tap("place-entry");
            Point(50, 550);
            Point(250, 550);
            Point(650, 150);
            Point(850, 350);
            Point(250, 150);
            Point(850, 50);
            Point(850, 350);
            var drawn = Editor.Current;
            var graph = drawn.Sketch;
            Require(graph.Points.Count == 9 && graph.Roads.Count == 9 &&
                graph.Preview?.Routes.Count == 3 && root.Q("test").enabledSelf, "fork and overpass");
            Require(graph.Preview.Routes.All(r => r.Roads.Last() == 3), "shared final road");
            yield return null;
            if (preview) yield return host.CapturePreview("studio-sketch");
            Point(431, 328);
            Require(Editor.Current.Sketch.Preview?.Routes.Count == 5 &&
                Editor.Current.Sketch.Roads.Count == 11, "click crossing connects both roads");
            Point(450, 350, true);
            yield return null;
            if (preview) yield return host.CapturePreview("studio-junction");
            Tap("undo");
            Require(Editor.Current == drawn, "one undo separates the roads");
            Tap("redo");
            Require(Editor.Current.Sketch.Preview?.Routes.Count == 5, "redo junction");
            Tap("undo");
            Tap("move-point");
            MovePoint(new MapPosition(650, 150), new MapPosition(550, 150));
            Tap("link");
            Point(421, 321);
            Require(Editor.Current.Sketch.Preview?.Routes.Count == 5 &&
                Editor.Current.Sketch.Points[9].Position.Equals(new MapPosition(450, 350)),
                "snap an off-centre intersection without losing either road");
            Tap("undo");
            Tap("undo");
            Require(Editor.Current == drawn, "restore crossing");
            Tap("remove");
            Point(950, 350);
            Require(Editor.Current.Sketch.Roads.Count == 8 && !Editor.Current.IsPlayable, "delete road only");
            Tap("undo");
            Point(850, 350);
            Require(Editor.Current.Sketch.Roads.Count == 5 && !Editor.Current.IsPlayable, "delete junction");
            Tap("undo");
            Tap("move-point");
            Tap("sketch-snap");
            var before = new MapPosition(850, 50);
            MovePoint(before, new MapPosition(719, 82));
            Require(Editor.Current.Sketch.Points[8].Position.Equals(new MapPosition(719, 82)), "free move");
            Tap("undo");
            Tap("sketch-snap");
            MovePoint(before, new MapPosition(721, 82));
            Require(Editor.Current.Sketch.Points[8].Position.Equals(new MapPosition(750, 50)), "snap move");
            Tap("undo");
            Tap("sketch-snap");
            Click("health-plus");
            Require(Editor.Current.Health == 4 && Editor.Current.Sketch == graph, "sketch settings");
            Click("undo");
            Require(Editor.Current == drawn && Editor.CanRedo, "back to authored graph");
            Tap("save");
            Require(files.Read(saved).Draft.ToJson() == drawn.ToJson(), "overwrite saved sketch");
            Tap("test");
            yield return null;
            host.Advance(0);
            var b = host.ActiveBattle;
            Require(b.Map.Network.Sites.Count == 3 && b.Map.Network.Routes.Count == 3, "derived playtest");
            for (int i = 0; i < 3; i++)
            {
                Require(host.PointAtBoard(host.ScreenPoint(i), true) == i, "automatic site picking");
                yield return null;
                Tap(i == 0 ? "unit-snare" : "unit-beacon");
            }
            Click("start");
            for (int i = 0; i < 26; i++) { host.Advance(5); if (preview) yield return null; }
            if (preview) yield return host.CapturePreview("prism-bay");
            host.Advance(800);
            Require(b.State == Phase.Victory && b.Tick == 336 && b.Blocks == 5 && b.Defeated == 5 && b.Health == 2,
                "Prism Bay replay");
            Click("workshop");
            yield return null;
            Require(Editor.Current == drawn && Editor.CanRedo && !Editor.Dirty, "restore road history");
            Click("open");
            yield return null;
            Click("template");
            yield return null;
            Require(Editor.Current.IsGrid, "back to grid mode");
            File.Delete(Path.Combine(files.Folder, saved));
            if (File.Exists("examples/prism-bay.json"))
            {
                var import = File.ReadAllText("examples/prism-bay.json");
                string path = Path.Combine(files.Folder, "prism-bay.json");
                File.WriteAllText(path, import);
                Click("open");
                yield return null;
                yield return null;
                Tap("item-1");
                yield return null;
                var copy = Editor.Current;
                Require(copy.Sketch?.Preview?.Routes.Count == 3 && copy.Id.StartsWith("local:", StringComparison.Ordinal),
                    "import a road sketch as a copy");
                Require(graph.Points.Select(p => p.Position).SequenceEqual(copy.Sketch.Points.Select(p => p.Position)) &&
                    graph.Roads.Select(r => (r.From, r.To)).SequenceEqual(copy.Sketch.Roads.Select(r => (r.From, r.To))),
                    "every point and link matches the example");
                Click("save");
                Require(File.ReadAllText(path) == import, "keep sketch import intact");
                string local = files.Files().Single(f => f.Name != "prism-bay.json").FullName;
                Click("open");
                yield return null;
                Click("template");
                yield return null;
                File.Delete(local);
                File.Delete(path);
                Debug.Log("HXLS_PRISM_IMPORT Passed");
            }
            Debug.Log("HXLS_SKETCH Passed paths=3 joined=5 units=6 blocks=5 tick=336");
        }

        private IEnumerator ImportExample()
        {
            files.EnsureFolder();
            string path = Path.Combine(files.Folder, "friend.json");
            string original = File.ReadAllText("examples/lantern-bay.json");
            File.WriteAllText(path, original);
            Click("open");
            // Let the ScrollView settle after measuring the title and thumbnail.
            yield return null;
            yield return null;
            if (preview) yield return host.CapturePreview("studio-import");
            Tap("item-1");
            yield return null;
            Require(Editor.Current.Id.StartsWith("local:", StringComparison.Ordinal)
                && Editor.Current.Title == "Lantern Bay", "import is a local copy");
            Click("test");
            yield return null;
            host.Advance(0);
            foreach (int cell in new[] { 18, 29 })
                Require(host.PointAtBoard(host.ScreenPoint(cell), true) == cell, "3D board picking");
            Require(host.ActiveBattle.DeploymentOrder.SequenceEqual(new[] { 18, 29 }), "trial deployment");
            Click("start");
            for (int i = 0; i < 30; i++)
            {
                host.Advance(6);
                if (preview) yield return null;
            }
            if (preview) yield return host.CapturePreview("lantern-bay");
            host.Advance(450);
            Require(host.ActiveBattle.State == Phase.Victory && host.ActiveBattle.Tick == 553 &&
                host.ActiveBattle.Health == 2 && host.ActiveBattle.Defeated == 10, "imported map replay");
            Click("workshop");
            yield return null;
            Click("health-plus");
            Click("save");
            string saved = files.Files().Single(f => f.Name != "friend.json").Name;
            Require(File.ReadAllText(path) == original && files.Read(saved).Draft.Health == 3,
                "original import preserved");
            Click("open");
            yield return null;
            Click("template");
            yield return null;
            File.Delete(path);
            File.Delete(Path.Combine(files.Folder, saved));
            Debug.Log("HXLS_IMPORT Passed");
        }

        // Hit-test the actual press, then deliver subsequent frames to the element
        // that captured the pointer. Don't force all events onto the source button.
        private IEnumerator DragRow(string from, string to, float fraction = .5f, bool right = false, bool fast = false)
        {
            yield return null;
            var bounds = root.Q(from).worldBound;
            var start = new Vector2(right ? bounds.xMax - 10 : bounds.center.x, bounds.center.y);
            var area = root.Q<ScrollView>("directory").contentViewport.worldBound;
            var rect = to == null ? area : root.Q(to).worldBound;
            var end = new Vector2(rect.center.x, rect.yMin + rect.height * fraction);
            var source = root.panel.Pick(start);
            Require(source != null, "drag source " + from);
            Event Mouse(EventType type, Vector2 at) => new Event { type = type, mousePosition = at, button = 0 };
            using (var down = PointerDownEvent.GetPooled(Mouse(EventType.MouseDown, start))) source.SendEvent(down);
            var captured = root.panel.GetCapturingElement(PointerId.mousePointerId);
            Require(captured != null, "pointer capture " + from);
            if (!fast)
            {
                for (int i = 1; i <= 4; i++)
                {
                    yield return null;
                    Require(root.panel.GetCapturingElement(PointerId.mousePointerId) == captured, "lost drag " + from);
                    var point = Vector2.Lerp(start, end, i / 4f);
                    using var move = PointerMoveEvent.GetPooled(Mouse(EventType.MouseDrag, point));
                    captured.SendEvent(move);
                }
                yield return null;
                Require(root.Q("drag-label").resolvedStyle.display != DisplayStyle.None, "visible drag hint");
            }
            using (var up = PointerUpEvent.GetPooled(Mouse(EventType.MouseUp, end))) captured.SendEvent(up);
            Require(root.panel.GetCapturingElement(PointerId.mousePointerId) == null, "release " + from);
        }

        // Exercise real ScrollView layout. A correct preview alone can mask a lost scroll position.
        private IEnumerator CheckCatalogReturn()
        {
            Require(!files.Files().Any(), "clean scroll test library");
            const int count = 32;
            var list = root.Q<ScrollView>("home-list");
            var created = new List<string>();
            IEnumerator Loaded()
            {
                float until = Time.realtimeSinceStartup + 5;
                while (list.contentContainer.Children().OfType<Button>().Count() < count)
                {
                    Require(Time.realtimeSinceStartup < until, "catalog batches did not finish");
                    yield return null;
                }
                yield return null;
            }
            try
            {
                for (int i = 0; i < count; i++)
                {
                    var draft = new StageDraft(DraftLibrary.NewId(), "Map " + i, 4, 4, new[] { 0, 1, 2, 3 });
                    created.Add(files.Save(draft, null).Name);
                }
                Click("home-refresh");
                Click("dir-all");
                yield return Loaded();
                var target = list.contentContainer[count - 3];
                var key = (string)target.userData;
                list.ScrollTo(target);
                yield return null;
                Tap(CatalogCard(key));
                yield return null;
                void CheckVisible(string action)
                {
                    var chosen = root.Q<Button>(CatalogCard(key));
                    Require(chosen.ClassListContains("chosen") &&
                        list.contentViewport.worldBound.Contains(chosen.worldBound.center),
                        $"selected row after {action}, offset={list.scrollOffset.y}, row={chosen.worldBound.center.y}");
                }
                CheckVisible("scroll");
                Tap("home-refresh");
                yield return Loaded();
                CheckVisible("refresh");
                Tap("home-play");
                yield return null;
                Require(host.ActiveBattle.Map.Id == files.Read(key).Draft.Id, "play selected row");
                Tap("workshop");
                yield return Loaded();
                CheckVisible("playtest");
                Debug.Log("HXLS_CATALOG_RETURN Passed");
            }
            finally
            {
                foreach (string name in created) File.Delete(Path.Combine(files.Folder, name));
            }
            Click("home-refresh");
            Click("dir-samples");
            yield return null;
        }

        private IEnumerator Catalog()
        {
            Require(host.Studio.InCatalog && root.Q("home-map").contentRect.width > 100, "map library landing");
            yield return CheckWorkbench("sidebar", "shelf", "home-map", "home-new", 226, 260);
            Tap("home-play");
            Require(host.ActiveBattle.Map.Id == "examples:prism-bay", "built-in Prism Bay");
            Click("workshop");
            yield return null;
            Require(host.Studio.InCatalog, "direct trial returns to catalog");
            yield return CheckDiagnostics();
            yield return CheckSites();
            yield return CheckPlans();
            void Create(string name)
            {
                Click("folder-add");
                root.Q<TextField>("folder-name").value = name;
                Click("apply-folder");
            }
            MapFolders Reload() => new MapFolders(files);
            Create("第一章 · 潮汐");
            string first = Reload().Children("").Single().Id;
            Create("滨海");
            string bay = Reload().Children(first).Single().Id;
            Click("dir-all");
            Create("第二章 · 暮色");
            string second = Reload().Children("").Last().Id;
            yield return null;
            yield return null;
            yield return DragRow("dir-" + second, "node-" + first, .1f);
            Require(Reload().Children("").First().Id == second, "edge drop before");
            yield return null;
            yield return DragRow("dir-" + second, "node-" + first, .9f);
            Require(Reload().Children("").Last().Id == second, "edge drop after");
            yield return null;
            yield return DragRow("dir-" + bay, "node-" + second);
            Require(Reload().Find(bay).Parent == second, "move to another chapter");
            yield return null;
            yield return DragRow("dir-" + second, "node-" + bay);
            Require(Reload().Find(second).Parent == "", "reject cycle");
            yield return DragRow("dir-" + bay, "top-level");
            Require(Reload().Find(bay).Parent == "", "move to root");
            yield return null;
            yield return DragRow("dir-" + bay, "node-" + first);
            Require(Reload().Find(bay).Parent == first, "return to first chapter");
            yield return DragRow("node-" + bay, "node-all", right: true);
            Require(Reload().Find(bay).Parent == "", "count badge to My maps");
            yield return DragRow("node-" + first, null, .90f, right: true);
            Require(Reload().Children("").Last().Id == first, "empty area appends at root");
            yield return DragRow("node-" + bay, "node-" + first, fast: true);
            Require(Reload().Find(bay).Parent == first, "fast release without move event");
            Click("dir-samples");
            yield return null;
            yield return null;
            if (preview) yield return host.CapturePreview("studio-home");
            yield return DragRow(CatalogCard("examples:prism-bay"), "node-" + bay);
            yield return null;
            string copy = files.Files().Single().Name;
            Require(Reload().Location(copy) == bay, "example copied into folder");
            if (preview) yield return host.CapturePreview("studio-folders");
            yield return DragRow(CatalogCard(copy), "node-" + first);
            Require(Reload().Location(copy) == first, "move copy");
            yield return null;
            Tap("home-play");
            Require(host.ActiveBattle.Map.Id == files.Read(copy).Draft.Id, "trial from folder");
            Click("workshop");
            yield return null;
            Require(root.Q("node-" + first).ClassListContains("chosen"), "restore folder");
            Click("home-file");
            Click("into-");
            Click("apply-folder");
            Require(Reload().Location(copy) == "", "unfile via dialog");
            File.Delete(Path.Combine(files.Folder, copy));
            Click("home-refresh");
            Click("dir-" + bay);
            Click("folder-edit");
            root.Q<TextField>("folder-name").value = "港区";
            Click("apply-folder");
            Require(Reload().Find(bay).Name == "港区", "rename folder");
            yield return null;
            Tap("empty-new");
            yield return null;
            Tap("create");
            yield return null;
            Click("save");
            string unfinished = files.Files().Single().Name;
            Require(Reload().Location(unfinished) == bay, "new map uses current folder");
            Click("exit");
            yield return null;
            Require(!root.Q("home-play").enabledSelf, "incomplete draft cannot play");
            Click("dir-" + first);
            Click("home-edit");
            Click("exit");
            Require(root.Q("node-" + first).ClassListContains("chosen"), "restore parent folder after edit");
            Click("dir-" + bay);
            Click("home-file");
            Click("into-");
            Click("apply-folder");
            File.Delete(Path.Combine(files.Folder, unfinished));
            Click("home-refresh");
            Click("dir-" + bay);
            Click("folder-edit");
            Click("remove-folder");
            Click("delete-folder");
            Require(Reload().Find(bay) == null, "delete empty folder");
            Click("dir-samples");
            Click("home-file");
            root.Q<TextField>("folder-name").value = "拷贝";
            Click("into-" + first);
            Click("apply-folder");
            var named = files.Read(files.Files().Single().Name);
            Require(named.Draft.Title == "拷贝" && Reload().Location(named.Name) == first, "named example copy");
            File.Delete(Path.Combine(files.Folder, named.Name));
            Click("home-refresh");
            Click("dir-samples");
            yield return null;
            Tap(CatalogCard("base:twinwake"));
            yield return null;
            Require(root.Q("map-key").Query<Label>().ToList().Count == 5, "Twinwake legend");
            if (preview) yield return host.CapturePreview("studio-home-twinwake");
            Tap(CatalogCard("base:tideway"));
            Tap("home-edit");
            yield return null;
            yield return null;
            Debug.Log("HXLS_CATALOG Passed");
        }

        private IEnumerator Check(bool actionsOnly)
        {
            yield return null;
            yield return null;
            var original = host.ActiveBattle;
            Click("start");
            host.Advance(18);
            Click("start");
            Tap("workshop");
            yield return null;
            yield return null;
            yield return CheckPlayerActions();
            yield return CheckAuthored();
            if (actionsOnly) yield break;
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-hxlsPackReplay") >= 0)
                yield return CheckPackReplay();
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-hxlsContactReplay") >= 0)
                yield return CheckContactReplay();
            yield return CheckCatalogReturn();
            yield return Catalog();
            Require(host.Studio.Visible && Editor.Current.Id != original.Map.Id, "independent template");
            Require(root.Q("map").contentRect.width > 100, "map layout");
            yield return CheckWorkbench("tool-rail", "inspector", "map", "draw", 84, 318);
            if (preview) yield return host.CapturePreview("studio");

            if (File.Exists("examples/lantern-bay.json")) yield return ImportExample();
            yield return Twinwake();
            yield return PrismBay();
            Tap("new");
            yield return null;
            if (preview) yield return host.CapturePreview("studio-new");
            Tap("create");
            yield return null;
            Require(!Editor.Current.IsPlayable && !root.Q("test").enabledSelf, "empty draft");
            root.Q<TextField>("map-title").value = PlayerText.T("潮汐回廊", "Tidal Bend");
            Stroke(0, 9);
            Require(Editor.Current.Route.SequenceEqual(new[] { 9 }), "place inlet");
            Click("save");
            var path = files.Files().Single().Name;
            Require(!files.Read(path).Draft.IsPlayable && !Editor.Dirty, "incomplete save");
            Stroke(0, 19);
            Require(Editor.Current.Route.Count == 1 && Editor.RejectedCell == 19, "diagonal rejected");
            if (preview) { yield return null; yield return host.CapturePreview("studio-error"); }
            Stroke(0, 9, 11, 29, 32, 14, 16, 34, 35);
            Require(Editor.Current.Route.SequenceEqual(original.Map.Route), "drag interpolation");
            Click("undo");
            Require(!Editor.Dirty && Editor.Current.Route.Count == 1, "one gesture undo");
            Click("redo");
            Stroke(1, 29);
            Require(Editor.Current.Route.Count == 4, "right click trim");
            Click("undo");
            Click("count-plus");
            Click("gap-minus");
            root.Q<IntegerField>("speed").value = 12;
            Click("health-plus");
            var draft = Editor.Current;
            Require(draft.WaveSize == 9 && draft.SpawnInterval == 39 && draft.TravelTicks == 12 && draft.Health == 4,
                "wave controls");
            Click("new");
            yield return null;
            Click("create");
            yield return null;
            Click("cancel");
            Require(Editor.Current == draft && Editor.Dirty, "cancel replacement");
            bool quitAfterSave = false;
            Require(!host.Studio.CanQuit(() => throw new InvalidOperationException("Already editing"),
                () => quitAfterSave = true) && !quitAfterSave, "dirty editor waits for confirmation");
            yield return null;
            Click("keep");
            Require(quitAfterSave && !Editor.Dirty && files.Read(path).Source.TrimEnd() == draft.ToJson(),
                "save before confirming quit");
            Click("open");
            yield return null;
            yield return null;
            if (preview) yield return host.CapturePreview("studio-library");
            Click("item-1");
            Require(Editor.Current.ToJson() == draft.ToJson(), "load saved copy");
            Click("health-minus");
            var session = Editor;
            var before = Editor.Current;
            Click("test");
            yield return null;
            host.Advance(0);
            Require(host.ActiveBattle.Map.Id == before.Id && !host.Studio.Visible, "trial map");
            Click("start");
            Click("pace");
            host.Advance(16);
            Require(host.ActiveBattle.Tick == 32, "double speed");
            Click("pace");
            host.Advance(1);
            Require(host.ActiveBattle.Tick == 36, "quadruple speed");
            Click("pace");
            Click("start");
            host.Advance(60);
            var grid = host.ActiveBattle;
            Require(grid.IsPaused && grid.Tick == 36, "pause");
            foreach (int cell in new[] { 21, 24, 0, 9 })
                Require(host.PointAtBoard(host.ScreenPoint(cell), true) == cell, "grid pick " + cell);
            Require(grid.DeploymentOrder.SequenceEqual(new[] { 21, 24 }) && grid.Balance == 170,
                "paused grid respects path and two-tower limit");
            Click("start");
            host.PointAtBoard(host.ScreenPoint(21), true);
            Require(grid.Balance == 230 && grid.UnitAt(21) == null, "running grid refund");
            host.PointAtBoard(host.ScreenPoint(21), true);
            Require(grid.Balance == 110 && grid.UnitAt(21) == Roster.Beacon, "running grid purchase");
            Debug.Log("HXLS_GRID Passed limit=2 paused=36 refund=60");
            Click("reset");
            Require(host.ActiveBattle.Map.Id == before.Id && host.ActiveBattle.Tick == 0, "reset trial");
            Click("start");
            host.Advance(90);
            if (preview) { yield return null; yield return host.CapturePreview("studio-trial"); }
            host.Advance(1000);
            Require(host.ActiveBattle.State == Phase.Defeat &&
                host.PointAtBoard(host.ScreenPoint(21), true) == -1, "finish trial and lock grid");
            Click("workshop");
            yield return null;
            Require(host.Studio.Visible && Editor == session && Editor.Current == before && Editor.Dirty, "restore session");
            Click("undo");
            Require(!Editor.Dirty && Editor.Current.Health == 4, "undo preserved");
            Click("new");
            yield return null;
            root.Q<IntegerField>("width").value = 32;
            root.Q<IntegerField>("height").value = 32;
            Click("create");
            yield return null;
            var turns = new List<int>();
            for (int y = 0; y < 32; y++)
            {
                turns.Add(32 * y + (y % 2 == 0 ? 0 : 31));
                turns.Add(32 * y + (y == 31 ? 2 : y % 2 == 0 ? 31 : 0));
            }
            Stroke(0, turns.ToArray());
            Require(Editor.Current.Route.Count == 1022, "32 x 32 dense path");
            yield return null;
            if (preview) yield return host.CapturePreview("studio-large");
            Click("test");
            yield return null;
            host.Advance(0);
            Require(host.ActiveBattle.Map.Route.Count == 1022, "largest playable map");
            var large = Editor.Current;
            Require(!host.WantsToQuit(), "dirty trial blocks immediate quit");
            yield return null;
            Click("cancel");
            yield return null;
            Require(host.Studio.Visible && Editor.Current == large && Editor.Dirty, "cancel quit preserves trial draft");
            Click("exit");
            yield return null;
            Click("discard");
            Click("home-exit");
            host.Advance(30);
            Require(host.ActiveBattle == original && original.Tick == 18, "restore paused original");
            Click("start");
            host.Advance(1);
            Require(original.Tick == 19, "resume original");

            // Only this run's unique, non-player draft is removed.
            File.Delete(Path.Combine(files.Folder, path));
            File.Delete(Path.Combine(files.Folder, MapFolders.IndexName));
            Directory.Delete(files.Folder);
            Directory.Delete(Path.GetDirectoryName(files.Folder));

            Require(!host.WantsToQuit() && !host.WantsToQuit(), "defer clean and repeated close requests");
        }
    }
}
