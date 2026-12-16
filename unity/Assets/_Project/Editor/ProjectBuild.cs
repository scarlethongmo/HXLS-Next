using System.IO;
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

        private static T Require<T>(string path) where T : UnityEngine.Object =>
            AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new BuildFailedException("Missing asset: " + path);

        [MenuItem("HXLS/Validate project")]
        public static void Validate()
        {
            var map = Stage.Parse(Require<TextAsset>(StageAsset).text);
            var root = Require<VisualTreeAsset>("Assets/_Project/UI/Hud.uxml").CloneTree();
            foreach (var id in new[] { "battle", "title", "readout", "prompt", "start", "reset", "pace",
                "workshop", "studio", "workspace", "map", "map-title", "settings", "overlay", "test", "save", "open" })
                if (root.Q(id) == null) throw new BuildFailedException("HUD element missing: " + id);
            if (!File.ReadAllText(Scene).Contains(AssetDatabase.AssetPathToGUID(StageAsset)))
                throw new BuildFailedException("Scene does not reference " + StageAsset);
            Debug.Log("HXLS_VALID " + map.Id);
        }

        [MenuItem("HXLS/Build Windows x64")]
        public static void Windows()
        {
            Validate();
            string path = Path.GetFullPath("../builds/Windows/HxlsNext.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var report = BuildPipeline.BuildPlayer(new[] { Scene }, path,
                BuildTarget.StandaloneWindows64, BuildOptions.None);
            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException(report.summary.result.ToString());
            Debug.Log("HXLS_BUILT " + path);
        }
    }
}
