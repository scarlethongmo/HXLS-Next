using System.Linq;
using Hxls.Content;
using Hxls.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hxls.Tests
{
    public sealed class EnemyPickerTests
    {
        private static StageDraft Crosswind() => StageDraft.Parse(
            AssetDatabase.LoadAssetAtPath<TextAsset>("Packages/com.hxls.examples/crosswind.json").text);

        [Test]
        public void PickerRebindsToEveryGroupInTheMixedSample()
        {
            var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/_Project/UI/Hud.uxml").CloneTree();
            var panel = tree.Q("enemy-picker");
            var picker = new EnemyPicker(panel, _ => Assert.Fail("Refreshing must not edit the group"));
            var plan = new Stage(Crosswind()).Network.Plan;
            var wave = plan.Waves.Single();
            CollectionAssert.AreEquivalent(EnemyCatalog.All, wave.Groups.Select(g => g.Enemy));
            var buttons = panel.Query<Button>().ToList();
            Assert.AreEqual(4, buttons.Count);
            foreach (var group in wave.Groups)
            {
                var route = plan.Routes[group.Route];
                picker.Bind(group, route);
                var selected = buttons.Single(b => b.ClassListContains("selected"));
                Assert.AreEqual(EnemyPicker.Name(group.Enemy), selected.Q<Label>().text);
                Assert.IsTrue(selected.enabledSelf);
                Assert.AreEqual(2, buttons.Count(b => b.enabledSelf));
                Assert.IsTrue(buttons.Where(b => b.enabledSelf).All(b =>
                    b.parent.name == (route.IsAir ? "enemy-air" : "enemy-ground")));
                StringAssert.Contains(EnemyPicker.Name(group.Enemy), panel.Q<Label>("enemy-current").text);
                StringAssert.Contains(group.Enemy.Stats.MaxHealth.ToString(), panel.Q<Label>("enemy-vitals").text);
            }
        }

        [Test]
        public void UninterruptedArrivalUsesEachGroupsSpeedAndRoundsUpOnce()
        {
            var draft = Crosswind();
            var wave = draft.Plan.Waves.Single();
            Assert.AreEqual(128, StageStudio.UnimpededTicks(draft, wave.Groups[0]));
            Assert.AreEqual(214, StageStudio.UnimpededTicks(draft, wave.Groups[2]));
            var air = draft.Plan.Routes[1];
            Assert.AreEqual(air.TravelTime(draft.TravelTicks), StageStudio.UnimpededTicks(draft, wave.Groups[1]));
        }
    }
}
