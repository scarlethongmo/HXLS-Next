using System.Linq;
using Hxls.Editor;
using Hxls.Player;
using Hxls.Simulation;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hxls.Tests
{
    public sealed class SceneTests
    {
        [Test]
        public void SceneBindsThePlayerCameraContentAndHud()
        {
            var scene = EditorSceneManager.OpenPreviewScene(ProjectBuild.Scene);
            try
            {
                var host = scene.GetRootGameObjects().Select(g => g.GetComponent<TidewayPlayer>()).Single(c => c != null);
                var serialized = new SerializedObject(host);
                Assert.AreEqual(ProjectBuild.StageAsset, AssetDatabase.GetAssetPath(serialized.FindProperty("stage").objectReferenceValue));
                Assert.IsInstanceOf<Camera>(serialized.FindProperty("view").objectReferenceValue);
                Assert.IsInstanceOf<Material>(serialized.FindProperty("surface").objectReferenceValue);
                var hud = host.GetComponent<UIDocument>();
                Assert.IsNotNull(hud.panelSettings.themeStyleSheet);
                var tree = hud.visualTreeAsset.CloneTree();
                foreach (var id in new[] { "start", "reset", "workshop", "pace", "draw", "erase", "clear",
                    "undo", "redo", "save", "save-copy", "new", "open", "test", "exit" }) Assert.IsNotNull(tree.Q<Button>(id));
                Assert.IsNotNull(tree.Q<TextField>("map-title"));
                Assert.IsNotNull(tree.Q<ScrollView>("inspector"));
                Assert.IsNotNull(tree.Q("map"));
                Assert.IsNotNull(tree.Q("overlay"));
                foreach (var id in new[] { "prompt", "title", "readout" }) Assert.IsNotNull(tree.Q<Label>(id));
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        [Test]
        public void UnityReadsTheSameStageAndRunsTheSameReplay()
        {
            var json = AssetDatabase.LoadAssetAtPath<TextAsset>(ProjectBuild.StageAsset).text;
            var battle = new Battle(Content.Stage.Parse(json));
            Assert.IsTrue(battle.ToggleTower(21));
            Assert.IsTrue(battle.ToggleTower(24));
            battle.Start();
            for (int tick = 0; tick < 393; tick++) battle.Step();
            Assert.AreEqual(Phase.Victory, battle.State);
            Assert.AreEqual(393, battle.Tick);
            Assert.AreEqual(8, battle.Defeated);
            Assert.AreEqual(3, battle.Health);
        }
    }
}
