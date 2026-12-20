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
                Assert.AreEqual(ProjectBuild.SkyreachAsset, AssetDatabase.GetAssetPath(serialized.FindProperty("skyreach").objectReferenceValue));
                Assert.AreEqual(ProjectBuild.QuayDrillAsset, AssetDatabase.GetAssetPath(serialized.FindProperty("quayDrill").objectReferenceValue));
                Assert.AreEqual(ProjectBuild.MoonhookAsset, AssetDatabase.GetAssetPath(serialized.FindProperty("moonhook").objectReferenceValue));
                Assert.AreEqual(ProjectBuild.BreakwaterAsset, AssetDatabase.GetAssetPath(serialized.FindProperty("breakwater").objectReferenceValue));
                Assert.AreEqual(ProjectBuild.BellportAsset, AssetDatabase.GetAssetPath(serialized.FindProperty("bellport").objectReferenceValue));
                Assert.AreEqual(ProjectBuild.PrismAsset, AssetDatabase.GetAssetPath(serialized.FindProperty("prism").objectReferenceValue));
                // Lantern Bay is the standalone import exercise. It no longer needs a scene dependency.
                Assert.IsFalse(AssetDatabase.GetDependencies(ProjectBuild.Scene).Contains(ProjectBuild.LanternAsset));
                Assert.AreEqual(ProjectBuild.TwinwakeAsset, AssetDatabase.GetAssetPath(serialized.FindProperty("twinwake").objectReferenceValue));
                Assert.AreEqual(ProjectBuild.TidegateAsset, AssetDatabase.GetAssetPath(serialized.FindProperty("tidegate").objectReferenceValue));
                Assert.AreEqual(ProjectBuild.InletAsset, AssetDatabase.GetAssetPath(serialized.FindProperty("inlet").objectReferenceValue));
                Assert.AreEqual(ProjectBuild.InletPackAsset, AssetDatabase.GetAssetPath(serialized.FindProperty("inletPack").objectReferenceValue));
                Assert.IsInstanceOf<Camera>(serialized.FindProperty("view").objectReferenceValue);
                Assert.IsInstanceOf<Material>(serialized.FindProperty("surface").objectReferenceValue);
                var hud = host.GetComponent<UIDocument>();
                Assert.IsNotNull(hud.panelSettings.themeStyleSheet);
                var tree = hud.visualTreeAsset.CloneTree();
                foreach (var id in new[] { "start", "reset", "workshop", "pace", "draw", "erase", "clear",
                    "undo", "redo", "save", "save-copy", "new", "open", "test", "exit", "snap", "withdraw",
                    "prev-group", "next-group", "twinwake", "place-entry", "place-core", "link",
                    "move-point", "remove", "sketch-snap", "edit-roads", "edit-sites", "site-ground",
                    "path-flight", "air-straight", "air-assign",
                    "pattern-single", "pattern-pairs", "pattern-alternating", "pattern-scatter", "pattern-reroll",
                    "site-platform", "site-select", "site-keep", "site-empty", "site-auto", "site-delete" }) Assert.IsNotNull(tree.Q<Button>(id));
                Assert.IsNotNull(tree.Q<TextField>("map-title"));
                Assert.IsNotNull(tree.Q<ScrollView>("inspector"));
                Assert.AreEqual(PanelScaleMode.ConstantPixelSize, hud.panelSettings.scaleMode);
                Assert.IsNotNull(tree.Q<ScrollView>("tool-rail"));
                Assert.IsNotNull(tree.Q<ScrollView>("loadout"));
                Assert.IsNull(tree.Q("site-value"));
                Assert.IsNull(tree.Q("ranges"));
                Assert.IsNotNull(tree.Q("map"));
                Assert.IsNotNull(tree.Q("site-list"));
                Assert.IsNotNull(tree.Q("overlay"));
                foreach (var id in new[] { "prompt", "title", "readout" }) Assert.IsNotNull(tree.Q<Label>(id));
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        [TestCase(0, 183, 210)]
        [TestCase(0, 184, 210)]
        [TestCase(420, -184, 210)]
        [TestCase(209, 0, 209)]
        [TestCase(0, 50, 57)]
        [TestCase(10, -20, 0)]
        public void DragResolvesHalfPixelRulerMarksWithoutMovingAnUnchangedHandle(int original, int pixels, int expected)
        {
            Assert.AreEqual(expected, WaveTimeline.DraggedDelay(original, pixels, 840f / 734, 840));
        }

        // Compare G1 instant shots with two-tick windups. The last southern
        // arrival now crosses before the preceding occupant dies.
        [TestCase(true, Phase.Victory, 594, 11, 3, 7, true)]
        [TestCase(false, Phase.Defeat, 663, 8, 0, 0, true)]
        [TestCase(true, Phase.Victory, 665, 10, 2, 10, false)]
        [TestCase(false, Phase.Defeat, 665, 8, 0, 0, false)]
        public void TwinwakeUsesOneSharedGateAcrossBothApproaches(bool gate, Phase phase, int ticks, int stops,
            int health, int held, bool historical)
        {
            var json = AssetDatabase.LoadAssetAtPath<TextAsset>(ProjectBuild.TwinwakeAsset).text;
            var stage = Content.Stage.Parse(json);
            Assert.AreEqual(2, stage.Network.Routes.Count);
            CollectionAssert.AreEqual(stage.Network.Routes[0].Roads.Skip(3), stage.Network.Routes[1].Roads.Skip(3));
            var battle = historical ? new Battle(stage, Defender.Tower(Roster.Beacon.Id, 205, 17)) : new Battle(stage);
            if (gate) Assert.IsTrue(battle.Deploy(0, Roster.Snare));
            Assert.IsTrue(battle.Deploy(1, Roster.Beacon));
            Assert.IsTrue(battle.Deploy(2, Roster.Beacon));
            battle.Start();
            for (int i = 0; i < ticks; i++)
            {
                battle.Step();
                if (i == 58)
                {
                    Assert.AreEqual(historical ? 3 : 4, battle.Runners[0].Life);
                    if (!historical) Assert.AreSame(battle.Runners[0], battle.DeploymentAt(1).Target);
                }
            }
            Assert.AreEqual(phase, battle.State);
            Assert.AreEqual(ticks, battle.Tick);
            Assert.AreEqual(stops, battle.Defeated);
            Assert.AreEqual(health, battle.Health);
            Assert.AreEqual(held, battle.Blocks);
        }

        [TestCase(60, 100, Phase.Victory, 188)]
        [TestCase(60, 99, Phase.Defeat, 260)]
        [TestCase(1, 100, Phase.Defeat, 201)]
        public void TidegateChecksHoldTimeAndInclusiveRange(int hold, int range, Phase result, int tick)
        {
            var json = AssetDatabase.LoadAssetAtPath<TextAsset>(ProjectBuild.TidegateAsset).text;
            var battle = new Battle(Content.Stage.Parse(json),
                Defender.Trap(Roster.Snare.Id, hold), Defender.Tower(Roster.Beacon.Id, range, 17));
            Assert.IsTrue(battle.Deploy(0, Roster.Snare));
            Assert.IsTrue(battle.Deploy(1, Roster.Beacon));
            Assert.AreEqual(220, battle.Balance);
            battle.Start();
            for (int i = 0; i < tick; i++) battle.Step();
            Assert.AreEqual(result, battle.State);
            Assert.AreEqual(tick, battle.Tick);
        }

        [Test]
        public void CrossingRequiresInteriorIntersectionInBothRoads()
        {
            var e = new Content.DraftEditor(Content.StageDraft.BlankRoads("local:lines", "Lines", 8, 7));
            void Point(int x, int y, int from = -1) => Assert.AreEqual(Content.RouteIssue.None,
                e.PlacePoint(Content.PointKind.Waypoint, x, y, false, out _, from));
            Point(50, 50);
            Point(650, 650, 0);
            Point(50, 650);
            Point(650, 50, 2);
            Point(50, 150);
            Point(550, 650, 4);
            Point(450, 450);
            Point(750, 450, 6);
            e.Connect(1, 2);
            var points = e.Current.Sketch.Points;
            var roads = e.Current.Sketch.Roads;
            Assert.IsTrue(RoadGeometry.Crossing(points, roads[0], roads[1], out float along));
            Assert.AreEqual(.5f, along);
            Assert.IsTrue(RoadGeometry.Crossing(points, roads[1], roads[0], out _));
            Assert.IsFalse(RoadGeometry.Crossing(points, roads[0], roads[2], out _), "parallel");
            Assert.IsFalse(RoadGeometry.Crossing(points, roads[0], roads[3], out _), "touching end");
            Assert.IsFalse(RoadGeometry.Crossing(points, roads[0], roads[4], out _), "shared node");
            Assert.IsFalse(RoadGeometry.Crossing(points, roads[3], roads[1], out _), "only infinite lines cross");
        }

        [TestCase(true, 393)]
        [TestCase(false, 395)]
        public void UnityReadsTheSameStageAndRunsTheSameReplay(bool historical, int finish)
        {
            var json = AssetDatabase.LoadAssetAtPath<TextAsset>(ProjectBuild.StageAsset).text;
            var stage = Content.Stage.Parse(json);
            var battle = historical ? new Battle(stage, Defender.Tower(Roster.Beacon.Id, 205, 17)) : new Battle(stage);
            Assert.IsTrue(battle.ToggleTower(21));
            Assert.IsTrue(battle.ToggleTower(24));
            battle.Start();
            for (int tick = 0; tick < finish; tick++)
            {
                battle.Step();
                if (tick == 32)
                    Assert.AreEqual(historical ? AttackPhase.Cooldown : AttackPhase.Windup, battle.DeploymentAt(21).Attack);
            }
            Assert.AreEqual(Phase.Victory, battle.State);
            Assert.AreEqual(finish, battle.Tick);
            Assert.AreEqual(8, battle.Defeated);
            Assert.AreEqual(3, battle.Health);
        }
    }
}
