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
            IEnumerator Open(int card)
            {
                Click("map-card-" + card);
                yield return null;
                Tap("home-edit");
                yield return null;
                yield return null;
                Tap("edit-sites");
                yield return null;
                Require(root.Q("logo").worldBound.xMax < root.Q("heading").worldBound.xMin &&
                    root.Q("heading").worldBound.xMax < root.Q("edit-pages").worldBound.xMin &&
                    root.Q("edit-pages").worldBound.xMax < root.Q("twinwake").worldBound.xMin &&
                    root.Q("test").worldBound.xMax < root.worldBound.xMax, "editor header fits");
                Require(root.Q("site-panel").resolvedStyle.display == DisplayStyle.Flex &&
                    root.Q("settings").resolvedStyle.display == DisplayStyle.None, "switch to site tools");
            }

            yield return Open(0);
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

            yield return Open(1);
            var twin = Editor.Current;
            Require(root.Q("site-auto").resolvedStyle.display == DisplayStyle.None, "authored routes have no auto mode");
            Tap("site-block");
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

            yield return Open(4);
            var original = Editor.Current;
            var gate = new MapPosition(450, 250);
            var pier = new MapPosition(450, 150);
            Require(original.Sites.Count == 2 && original.Sites[1].Range == 100, "Tidegate sample");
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
            Tap("hold-plus");
            Require(Editor.Current.Sites[0].HoldTicks == 61, "increase hold by one tick");
            Click("undo");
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
            Tap("site-block");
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
            yield return Open(0);
            Require(!Editor.Current.Sketch.AutomaticSites && !Editor.Current.IsPlayable, "no regenerated stations");
            Tap("snap");
            Tap("site-block");
            Point(454, 261);
            Tap("site-platform");
            Point(461, 155);
            yield return null;
            Require(Editor.Current.Sites.Count == 2 && Editor.Current.Sketch.Points.Last().Position.Equals(pier),
                "recreate both sites with snap");
            var range = root.Q<FloatField>("range");
            range.value = 0.99f;
            Require(Editor.Current.Sites[1].Range == 99 && root.Q("test").enabledSelf, "hundredths in the inspector");
            Tap("save");
            Click("exit");
            yield return null;
            yield return Open(0);
            Require(Editor.Current.Sites[1].Range == 99 && !Editor.Dirty, "manual range survived reopen");

            IEnumerator Play(Phase phase, int tick)
            {
                Tap("test");
                yield return null;
                host.Advance(0, 0);
                var battle = host.ActiveBattle;
                for (int i = 0; i < 2; i++)
                    Require(host.PointAtBoard(host.ScreenPoint(i), true) == i, "pick manual site " + i);
                Click("start");
                if (preview && phase == Phase.Victory)
                {
                    host.Advance(74);
                    yield return host.CapturePreview("tidegate");
                }
                host.Advance(600);
                Require(battle.State == phase && battle.Tick == tick && battle.Blocks == 2, "manual site replay " + tick);
                Click("workshop");
                yield return null;
                Require(root.Q("site-panel").resolvedStyle.display == DisplayStyle.Flex, "playtest restores site page");
            }
            yield return Play(Phase.Defeat, 260);
            Point(pier.X, pier.Y);
            yield return null;
            Tap("range-plus");
            Require(Editor.Current.Sites[1].Range == 109, "range steps by a tenth");
            root.Q<FloatField>("range").value = 1f;
            yield return null;
            Require(Editor.Current.Sites[1].Range == 100 && Editor.Dirty, "set exact inclusive radius");
            if (preview) yield return host.CapturePreview("studio-sites");
            yield return Play(Phase.Victory, 188);
            Require(Editor.Dirty && Editor.CanUndo && files.Read(file).Draft.Sites[1].Range == 99, "trial preserves draft");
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
