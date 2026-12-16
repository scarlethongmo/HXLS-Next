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
    internal sealed class StudioSmoke
    {
        private readonly TidewayPlayer host;
        private readonly VisualElement root;
        private readonly DraftLibrary files;
        private readonly bool preview;
        private DraftEditor Editor => host.Studio.Editor;

        public StudioSmoke(TidewayPlayer host, VisualElement root, DraftLibrary files, bool preview)
        {
            this.host = host;
            this.root = root;
            this.files = files;
            this.preview = preview;
        }

        public IEnumerator Run()
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(Check());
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
            Debug.Log("HXLS_STUDIO Passed");
            Application.Quit(0);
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

        private void Tap(string name)
        {
            var button = root.Q<Button>(name);
            var point = button.worldBound.center;
            var hit = root.panel.Pick(point);
            Require(hit == button || hit?.GetFirstAncestorOfType<Button>() == button,
                $"button hit test {name} at {point} hit {hit?.name} ({hit?.GetType().Name})");
            using (var down = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = point }))
                button.SendEvent(down);
            using (var up = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = point }))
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
            Require(host.ActiveBattle.Towers.SequenceEqual(new[] { 18, 29 }), "trial deployment");
            Click("start");
            for (int i = 0; i < 30; i++)
            {
                host.Advance(6);
                if (preview) yield return null;
            }
            if (preview) yield return host.CapturePreview("lantern-bay");
            host.Advance(450);
            Require(host.ActiveBattle.State == Phase.Victory && host.ActiveBattle.Tick == 551 &&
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

        private IEnumerator Check()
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
            Require(host.Studio.Visible && Editor.Current.Id != original.Map.Id, "independent template");
            Require(root.Q("map").contentRect.width > 100, "map layout");
            if (preview) yield return host.CapturePreview("studio");

            if (File.Exists("examples/lantern-bay.json")) yield return ImportExample();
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
            Click("save");
            Require(files.Read(path).Source.TrimEnd() == draft.ToJson(), "replace existing");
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
            Require(host.ActiveBattle.Tick == 36, "pause");
            Click("reset");
            Require(host.ActiveBattle.Map.Id == before.Id && host.ActiveBattle.Tick == 0, "reset trial");
            Click("start");
            host.Advance(90);
            if (preview) { yield return null; yield return host.CapturePreview("studio-trial"); }
            host.Advance(1000);
            Require(host.ActiveBattle.State == Phase.Defeat, "finish trial");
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
            Click("workshop");
            yield return null;
            Click("exit");
            yield return null;
            Click("discard");
            host.Advance(30);
            Require(host.ActiveBattle == original && original.Tick == 18, "restore paused original");
            Click("start");
            host.Advance(1);
            Require(original.Tick == 19, "resume original");

            // Only this run's unique, non-player draft is removed.
            File.Delete(Path.Combine(files.Folder, path));
            Directory.Delete(files.Folder);
            Directory.Delete(Path.GetDirectoryName(files.Folder));
        }
    }
}
