using System.IO;
using System.Linq;
using Stage = Hxls.Content.Stage;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hxls.Editor
{
    public static class ProjectBuild
    {
        public const string Scene = "Assets/_Project/Scenes/Tideway.unity";
        public const string StageAsset = "Packages/com.hxls.base/stages/tideway.json";
        public const string TwinwakeAsset = "Packages/com.hxls.base/stages/twinwake.json";

        public const string SkyreachAsset = "Packages/com.hxls.examples/skyreach.json";
        public const string QuayDrillAsset = "Packages/com.hxls.examples/quay-drill.json";
        public const string TriggerBridgeAsset = "Packages/com.hxls.examples/trigger-bridge.json";
        public const string MoonhookAsset = "Packages/com.hxls.examples/moonhook.json";
        public const string BreakwaterAsset = "Packages/com.hxls.examples/breakwater.json";
        public const string BellportAsset = "Packages/com.hxls.examples/bellport.json";
        public const string PrismAsset = "Packages/com.hxls.examples/prism-bay.json";
        public const string LanternAsset = "Packages/com.hxls.examples/lantern-bay.json";
        public const string TidegateAsset = "Packages/com.hxls.examples/tidegate.json";
        public const string InletAsset = "Packages/com.hxls.examples/bundled/inlet-map.json";
        public const string InletPackAsset = "Packages/com.hxls.examples/bundled/inlet-pack.json";

        private static T Require<T>(string path) where T : UnityEngine.Object =>
            AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new BuildFailedException("Missing asset: " + path);

        [MenuItem("HXLS/Validate project")]
        public static void Validate()
        {
            var map = Stage.Parse(Require<TextAsset>(StageAsset).text);
            var network = Stage.Parse(Require<TextAsset>(TwinwakeAsset).text);
            Stage.Parse(Require<TextAsset>(PrismAsset).text);
            Stage.Parse(Require<TextAsset>(BellportAsset).text);
            Stage.Parse(Require<TextAsset>(BreakwaterAsset).text);
            Stage.Parse(Require<TextAsset>(SkyreachAsset).text);
            Stage.Parse(Require<TextAsset>(MoonhookAsset).text);
            Stage.Parse(Require<TextAsset>(QuayDrillAsset).text);
            Stage.Parse(Require<TextAsset>(TriggerBridgeAsset).text);
            Stage.Parse(Require<TextAsset>(LanternAsset).text); // Standalone import exercise.
            Stage.Parse(Require<TextAsset>(TidegateAsset).text);
            ValidateInlet();
            var root = Require<VisualTreeAsset>("Assets/_Project/UI/Hud.uxml").CloneTree();
            foreach (var id in new[] { "battle", "title", "readout", "prompt", "start", "reset", "pace",
                "workshop", "studio", "catalog", "home-play", "directory", "workspace", "map", "map-title", "settings", "overlay", "test", "save", "open",
                "stage-rules", "stage-triggers", "home-units", "twinwake", "snap", "tool-rail", "loadout", "withdraw", "cancel-selection",
                "battle-controls", "intel-open", "intel-panel", "intel-heading", "intel-summary", "intel-scroll",
                "intel-filters", "intel-groups", "intel-close", "prev-group", "next-group", "group-label",
                "edit-plan", "path-add", "trace-apply", "path-flight", "air-straight", "air-assign", "wave-tabs", "spawn-lanes", "squad-path",
                "pattern-single", "pattern-pairs", "pattern-alternating", "pattern-scatter", "pattern-reroll",
                "edit-roads", "edit-sites", "site-ground", "site-platform", "site-list", "site-empty", "site-keep" })
                if (root.Q(id) == null) throw new BuildFailedException("HUD element missing: " + id);
            foreach (var asset in new[] { StageAsset, TwinwakeAsset, PrismAsset, BellportAsset, BreakwaterAsset,
                SkyreachAsset, TidegateAsset, MoonhookAsset, QuayDrillAsset, TriggerBridgeAsset, InletAsset, InletPackAsset })
                if (!File.ReadAllText(Scene).Contains(AssetDatabase.AssetPathToGUID(asset)))
                    throw new BuildFailedException("Scene does not reference " + asset);
            Debug.Log("HXLS_VALID " + map.Id + " " + network.Id);
        }

        private static void ValidateInlet()
        {
            const string sample = "../content/step48/";
            var map = Require<TextAsset>(InletAsset);
            var pack = Require<TextAsset>(InletPackAsset);
            if (!map.bytes.SequenceEqual(File.ReadAllBytes(sample + "maps/inlet.json")) ||
                !pack.bytes.SequenceEqual(File.ReadAllBytes(sample + "packs/inlet/pack.json")))
                throw new BuildFailedException("Bundled Inlet assets differ from content/step48.");
            var source = new Hxls.Content.PackText("inlet", pack.text,
                File.ReadAllText(sample + "packs/inlet/pack.sha256").Trim());
            var catalog = Hxls.Content.UnitCatalog.Load(System.Array.Empty<Hxls.Content.PackText>(), source, out _);
            Stage.Parse(map.text, catalog);
        }

        [MenuItem("HXLS/Build Windows x64")]
        public static void Windows()
        {
            Validate();
            string path = Path.GetFullPath("../builds/Windows/HxlsNext.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            // Roslyn embeds a CodeView path even when PDBs are not shipped.
            // Map the local project root only while compiling the Windows player.
            var target = NamedBuildTarget.Standalone;
            var previous = PlayerSettings.GetAdditionalCompilerArguments(target);
            try
            {
                string map = $"/pathmap:\"{Directory.GetCurrentDirectory()}\"=.";
                PlayerSettings.SetAdditionalCompilerArguments(target, previous.Append(map).ToArray());
                var report = BuildPipeline.BuildPlayer(new[] { Scene }, path,
                    BuildTarget.StandaloneWindows64, BuildOptions.None);
                if (report.summary.result != BuildResult.Succeeded)
                    throw new BuildFailedException(report.summary.result.ToString());
            }
            finally
            {
                PlayerSettings.SetAdditionalCompilerArguments(target, previous);
            }
            Debug.Log("HXLS_BUILT " + path);
        }
    }
}
