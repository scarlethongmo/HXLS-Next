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
        // Only the standalone smoke player's disposable library is used here.
        private IEnumerator CheckAuthored()
        {
            Require(host.Studio.InCatalog && !files.Files().Any(), "clean authoring library");
            yield return ConfigureDrill();

            const string sample = "examples/forkwatch.json";
            string source = File.ReadAllText(sample);
            string import = Path.Combine(files.Folder, "authored.json");
            File.Copy(sample, import);
            Click("home-refresh");
            Click("dir-all");
            Click(CatalogCard(Path.GetFileName(import)));
            yield return null;
            yield return null;
            Require(root.Q("home-play").enabledSelf &&
                root.Q<Label>("home-stats").text.Contains(T("可选教学", "Tutorial optional")), "imported tutorial card");
            if (preview) yield return host.CapturePreview("authored-home");
            yield return PlayForkwatch();
            yield return EditForkwatch();
            Require(File.ReadAllText(import) == source && File.ReadAllText(sample) == source,
                "import and example preserved");
            yield return AdjacentTargets(import, source);
            File.Delete(import);
            Click("home-refresh");
            Click("dir-samples");
            Click(CatalogCard("examples:prism-bay"));
            yield return null;
            Require(host.Studio.InCatalog && !files.Files().Any(), "authoring returns to examples");
            Debug.Log("HXLS_AUTHORED Passed income=30 block=163 victory=352");
        }

        private IEnumerator ConfigureDrill()
        {
            Click(CatalogCard("examples:quay-drill"));
            Click("home-edit");
            yield return null;
            Require(Editor.Current.Tutorial == null, "unconfigured Quay copy");
            Click("stage-tutorial");
            root.Q<Toggle>("tutorial-enable").value = true;
            Click("tutorial-entry");
            Click("tutorial-core");
            Click("tutorial-platform");
            root.Q<TextField>("tutorial-note-briefing").value = "Watch the ferry.";
            root.Q<TextField>("tutorial-note-beacon").value = "Light the beacon.";
            root.Q<TextField>("tutorial-note-guard").value = "Hold the gate.";
            root.Q<TextField>("tutorial-note-block").value = "One runner held.";
            root.Q<TextField>("tutorial-note-summary").value = "Read <b>life</b>.";
            yield return null;
            yield return null;
            if (preview) yield return host.CapturePreview("authored-setup");
            Click("tutorial-apply");
            Require(!Editor.Current.IsPlayable && !root.Q("test").enabledSelf, "ground still missing");
            Click("save");
            string copy = files.Files().Single().Name;
            Click("exit");
            Click("home-refresh");
            Click("dir-all");
            Click(CatalogCard(copy));
            yield return null;
            Require(!root.Q("home-play").enabledSelf && root.Q<Label>("home-stats").text.Contains("tutorial.ground"),
                "catalog blocks incomplete plan");
            Click("home-edit");
            yield return null;
            var partial = Editor.Current;
            Require(partial.Tutorial?.GroundSiteId == null && partial.Tutorial?.Summary == "Read <b>life</b>.",
                "reopen incomplete v9");
            Click("check-map");
            Click("issue-0");
            yield return null;
            yield return null;
            Require(root.Q("tutorial-ground").ClassListContains("repair-target"), "locate missing ground");
            if (preview) yield return host.CapturePreview("authored-repair");
            Click("tutorial-ground");
            Click("tutorial-apply");
            var complete = Editor.Current;
            Click("undo");
            Require(Editor.Current == partial && !partial.IsPlayable, "one undo restores incomplete plan");
            Click("redo");
            Require(Editor.Current == complete && complete.IsPlayable, "redo restores complete plan");
            Click("stage-rules");
            root.Q<TextField>("initial-balance").value = "119";
            Click("rules-apply");
            Require(!Editor.Current.IsPlayable && DraftDiagnostics.Inspect(Editor.Current).First().Code ==
                DraftProblemCode.TutorialBalance, "tutorial funding threshold");
            Click("check-map");
            Click("issue-0");
            yield return null;
            Require(root.Q("initial-balance").ClassListContains("repair-target"), "locate opening funds");
            if (preview) yield return host.CapturePreview("authored-rules");
            root.Q<TextField>("initial-balance").value = "210";
            Click("rules-apply");
            var repaired = Editor.Current;
            var plan = repaired.Tutorial;
            Require(repaired.IsPlayable && plan.EntryId == "ferry" && plan.CoreId == "depot" &&
                plan.PlatformSiteId == "post" && plan.GroundSiteId == "gate" &&
                plan.Briefing == "Watch the ferry." && plan.Beacon == "Light the beacon." &&
                plan.Guard == "Hold the gate." && plan.Block == "One runner held." &&
                plan.Summary == "Read <b>life</b>.", "four targets and five notes survive repair");
            Click("test");
            yield return null;
            Tap("lesson-begin");
            Require(host.ActiveBattle.Tutorial?.Plan == plan, "trial uses unsaved repaired plan");
            Tap("workshop");
            yield return null;
            Require(host.Studio.Visible && Editor.Current == repaired && Editor.Dirty, "return to edited plan");
            Click("save");
            Require(files.Read(copy).Draft.ToJson() == repaired.ToJson(), "saved repaired plan");
            Click("stage-tutorial");
            root.Q<Toggle>("tutorial-enable").value = false;
            Click("tutorial-apply");
            Click("save");
            Require(StageDraft.TryParse(files.Read(copy).Source, out var off, out int version) &&
                version == 8 && off.Tutorial == null, "turning off writes ordinary v8");
            Click("test");
            yield return null;
            Require(host.ActiveBattle.Map.Tutorial == null && root.Q("lesson-begin").style.display == DisplayStyle.None,
                "disabled copy has no built-in fallback");
            Click("workshop");
            yield return null;
            Click("exit");
            File.Delete(Path.Combine(files.Folder, copy));
            Debug.Log("HXLS_AUTHOR_EDIT Quay missing=ground funds=119->210 targets=4 notes=5 off=v8");
        }

        private IEnumerator PlayForkwatch()
        {
            Tap("home-play");
            yield return null;
            host.Advance(0);
            Tap("slot-3");
            yield return null;
            Tap("unit-guard");
            Require(host.ActiveBattle.DeploymentAt(3) != null && !root.Q("lesson-begin").enabledSelf,
                "free guard first, no late tutorial");
            Tap("reset");
            yield return null;
            Tap("start");
            host.Advance(1);
            Require(host.ActiveBattle.State == Phase.Running && host.ActiveBattle.DeploymentOrder.Count == 0,
                "ordinary empty opening");
            Tap("reset");
            yield return null;
            Tap("lesson-begin");
            yield return null;
            host.Advance(0);
            yield return null;
            var game = host.ActiveBattle;
            var guide = game.Tutorial;
            var plan = guide.Plan;
            Require(game.Map.Id == "examples:forkwatch" && plan.EntryId == "jetty" && plan.CoreId == "vault" &&
                plan.PlatformSiteId == "platform1" && plan.GroundSiteId == "ground1", "imported targets");

            void Check(TutorialStep expected, int tick, int balance, string note = null)
            {
                Require(guide.Step == expected && game.Tick == tick && game.Balance == balance,
                    $"authored {expected}: got {guide.Step} at {game.Tick} with {game.Balance}");
                var task = root.Q<Label>("lesson-task");
                Require(!task.enableRichText && !task.parseEscapeSequences &&
                    (note == null || note.Length > 0 && task.text.EndsWith("\n" + note)), "author text " + expected);
                Debug.Log($"HXLS_AUTHORED {game.Map.Id} {plan.EntryId} {plan.CoreId} {plan.PlatformSiteId} " +
                    $"{plan.GroundSiteId} {guide.Step} {game.State} {game.Tick} {game.PlayerPaused} " +
                    $"{guide.PausesClock} {game.Balance} {guide.BeaconInstanceId ?? 0} " +
                    $"{guide.GuardInstanceId ?? 0} {guide.ResultReleased}");
            }

            Check(TutorialStep.Briefing, 0, 210, plan.Briefing);
            if (preview) yield return host.CapturePreview("authored-briefing");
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
            Check(TutorialStep.PlaceBeacon, 0, 210, plan.Beacon);
            Require(!game.PlayerPaused && guide.PausesClock, "independent start");
            yield return null;
            Tap("slot-0");
            Tap("cancel-selection");
            Tap("slot-2");
            yield return null;
            if (preview) yield return host.CapturePreview("authored-beacon");
            Tap("unit-beacon");
            Check(TutorialStep.WaitForFunds, 0, 90);
            host.Advance(1000);
            Check(TutorialStep.PlaceGuard, 30, 100, plan.Guard);
            yield return null;
            Tap("start");
            Tap("slot-3");
            host.Advance(0);
            yield return null;
            Check(TutorialStep.PlaceGuard, 30, 100, plan.Guard);
            Require(game.PlayerPaused && guide.PausesClock, "authored double hold");
            if (preview) yield return host.CapturePreview("authored-guard");
            Tap("unit-guard");
            host.Advance(1000);
            Check(TutorialStep.WaitForBlock, 30, 0);
            Require(game.PlayerPaused && !guide.PausesClock, "player pause is still set");
            Tap("start");
            Check(TutorialStep.WaitForBlock, 30, 0);
            host.Advance(1000);
            Check(TutorialStep.ExplainBlock, 163, 40, plan.Block);
            Require(guide.Guard.Occupied == 1 && guide.Guard.Capacity == 1, "first occupied seat");
            yield return null;
            if (preview) yield return host.CapturePreview("authored-block");
            Tap("lesson-confirm");
            Check(TutorialStep.Observe, 163, 40);
            host.Advance(1000);
            Check(TutorialStep.InspectGuard, 352, 100);
            Require(!guide.ResultReleased && game.State == Phase.Victory, "hold authored victory");
            yield return null;
            Tap("slot-1");
            Require(guide.Step == TutorialStep.InspectGuard, "other ground cannot release victory");
            Tap("slot-3");
            Check(TutorialStep.Summary, 352, 100, plan.Summary);
            yield return null;
            var help = root.Q<Label>("choice-help").text;
            Require(guide.Guard.Life == 6 && game.Health == 3 && help.Contains("0/1") &&
                help.Contains(T("核心耐久  3", "Core health  3")) && help.Contains(T("耐久  6", "Life  6")) &&
                root.Q<Label>("selected-slot").text.Contains("#" + guide.GuardInstanceId), "read-only receipt");
            if (preview) yield return host.CapturePreview("authored-summary");
            Tap("lesson-confirm");
            Check(TutorialStep.Completed, 352, 100);
            Require(guide.ResultReleased, "authored result release");
            yield return null;
            Tap("reset");
            yield return null;
            Require(host.ActiveBattle != game && host.ActiveBattle.Tutorial?.Plan == plan &&
                !host.ActiveBattle.Tutorial.GuardInstanceId.HasValue, "retry keeps plan and clears instances");
            Tap("workshop");
            yield return null;
            Require(host.Studio.InCatalog, "return to imported card");
        }

        private IEnumerator EditForkwatch()
        {
            Click("home-edit");
            yield return null;
            var copy = Editor.Current;
            Require(copy.Id.StartsWith("local:") && copy.Tutorial.EntryId == "jetty", "local authored copy");
            Click("test");
            yield return null;
            Tap("lesson-begin");
            Require(host.ActiveBattle.Tutorial?.Plan == copy.Tutorial, "editor passes the current plan");
            Tap("workshop");
            yield return null;
            Require(!host.Studio.InCatalog && Editor.Current == copy, "return to import editor");
            Click("edit-sites");
            yield return null;
            Click("site-auto");
            Require(!Editor.Current.IsPlayable && Editor.Current.Sites.Count == 0 &&
                Editor.Current.Sketch.Preview.Sites.Count == 3, "recommendations stay visible");
            Click("site-keep");
            Require(Editor.Current.Sites.Count == 3 && Editor.Current.Tutorial.PlatformSiteId == null &&
                Editor.Current.Tutorial.GroundSiteId == null, "adopting sites needs explicit selection");
            Click("stage-tutorial");
            Click("tutorial-platform");
            Click("tutorial-ground");
            Click("tutorial-apply");
            Require(Editor.Current.IsPlayable && Editor.Current.Tutorial.PlatformSiteId == "tower1" &&
                Editor.Current.Tutorial.GroundSiteId == "gate", "select recommended sites after adoption");
            Click("exit");
            Click("discard");
            yield return null;
        }

        private IEnumerator AdjacentTargets(string path, string source)
        {
            // Compress the landmarks into one corner of the maximum canvas.
            var enlarged = new DraftEditor(StageDraft.Parse(source.Replace("\"width\": 11", "\"width\": 32")
                .Replace("\"height\": 7", "\"height\": 32")));
            enlarged.BeginMove(4);
            Require(enlarged.MoveTo(150, 550, false) == RouteIssue.None, "move adjacent core");
            enlarged.EndStroke();
            string note = @"<b>\n{0}</b>".PadRight(TutorialPlan.MaxNoteLength, '宽');
            Require(enlarged.SetTutorial("jetty", "vault", "platform1", "ground1", note,
                "", "", "", "", out _) == TutorialEditIssue.None, "literal edge note");
            File.WriteAllText(path, enlarged.Current.ToJson());
            Click("home-refresh");
            Click("dir-all");
            Click(CatalogCard(Path.GetFileName(path)));
            yield return null;
            Click("home-play");
            yield return null;
            Tap("lesson-begin");
            host.Advance(0);
            yield return null;
            var entry = root.Q("lesson-entry").worldBound;
            var core = root.Q("lesson-core").worldBound;
            var task = root.Q<Label>("lesson-task");
            Require(host.ActiveBattle.Map.Width == 32 && host.ActiveBattle.Map.Height == 32 &&
                entry.width > 0 && core.width > 0 && !entry.Overlaps(core) &&
                task.text.EndsWith(note) && !task.enableRichText && !task.parseEscapeSequences &&
                task.worldBound.xMax <= root.Q("lesson-confirm").worldBound.xMin, "adjacent authored labels");
            if (preview) yield return host.CapturePreview("authored-edge");
            Tap("workshop");
            yield return null;
        }
    }
}
