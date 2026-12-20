using System.Collections.Generic;
using System.Linq;
using Hxls.Content;
using Hxls.Simulation;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using static Hxls.Simulation.TutorialStep;
using static Hxls.Tests.Step44C2Maps;

namespace Hxls.Tests
{
    public sealed class Step44C2BattleTests
    {
        private sealed class Trace
        {
            public readonly string Name;
            public readonly Battle Run;
            public readonly List<string> Events = new List<string>();
            public int Changes, Shots, Hits;

            public Trace(string name, Battle run)
            {
                Name = name;
                Run = run;
                run.DeploymentChanged += (change, old, next) =>
                {
                    Changes++;
                    Events.Add($"{run.Tick} {change} {old?.InstanceId} -> {next?.InstanceId} {next?.Slot} {next?.Unit.Id}");
                };
                run.Shot += (slot, victim) =>
                {
                    Shots++;
                    Events.Add($"{run.Tick} shot {slot} {victim.InstanceId} {victim.Life}");
                };
                run.Hit += (actor, target, amount) =>
                {
                    Hits++;
                    Events.Add($"{run.Tick} hit {actor.InstanceId} {target.InstanceId} {amount} {target.Life}");
                };
            }

            private static string Unit(Combatant unit) =>
                $"{unit.InstanceId} hp={unit.Life} xy={unit.Position.X},{unit.Position.Y} " +
                $"{unit.Attack} ready={unit.ReadyTick} impact={unit.ImpactTick} target={unit.TargetInstanceId}";

            // Keep simulation order. The clock gates and prompts have no equivalent in free play.
            public IEnumerable<string> State()
            {
                yield return $"{Run.Tick} {Run.State} hp={Run.Health} wave={Run.WaveIndex}@{Run.WaveStartTick} " +
                    $"money={Run.Balance} next={Run.NextIncomeTick} spawned={Run.Spawned} defeated={Run.Defeated}";
                foreach (int slot in Run.DeploymentOrder)
                {
                    var d = Run.DeploymentAt(slot);
                    yield return $"slot={slot} {d.Unit.Id} {Unit(d)} occupant={d.Occupant?.InstanceId}";
                }
                foreach (var r in Run.Runners)
                    yield return $"runner={r.Id} {r.EnemyId} {Unit(r)} {r.Route.Id} progress={r.RoadProgress} " +
                        $"offset={r.Lateral} previous={r.PreviousPosition.X},{r.PreviousPosition.Y} " +
                        $"advance={r.LastAdvance} held={r.HeldAt}";
            }
        }

        private static void Open(Battle run)
        {
            var actions = run.Actions;
            if (run.Tutorial != null)
            {
                Assert.That(actions.AdvanceTutorial(Briefing).Accepted);
                Assert.That(run.Tutorial.Step, Is.EqualTo(Intel));
            }
            Assert.That(actions.ViewIntel(0).Accepted);
            Assert.That(run.State, Is.EqualTo(Phase.Planning));
            Assert.That(actions.ConfirmStart().Accepted);
            if (run.Tutorial != null) Assert.That(run.Tutorial.Step, Is.EqualTo(PlaceBeacon));
        }

        private static JObject Scenario(int initial, TutorialFailure reason)
        {
            var doc = Sample();
            doc["rules"]["initialBalance"] = initial;
            if (reason == TutorialFailure.None) return doc;
            var groups = (JArray)doc["waves"][0]["groups"];
            groups.RemoveAt(1);
            if (reason == TutorialFailure.EarlyVictory)
            {
                groups[0]["count"] = 1;
                doc["sites"][3]["road"] = "yard";
                doc["sites"][3]["along"] = 7500;
            }
            else
            {
                groups[0]["count"] = 8;
                groups[0]["interval"] = 4;
                doc["health"] = 1;
            }
            return doc;
        }

        [TestCase(120, 300, 328, 352, 1, 9, 10, TutorialFailure.None)]
        [TestCase(210, 30, 163, 352, 3, 6, 100, TutorialFailure.None)]
        [TestCase(220, 0, 163, 352, 3, 6, 110, TutorialFailure.None)]
        [TestCase(210, 30, -1, 184, 3, -1, 50, TutorialFailure.EarlyVictory)]
        [TestCase(210, 30, 163, 237, 0, -1, 60, TutorialFailure.Defeat)]
        public void SameInputsMatchAtEveryBoundary(int initial, int guardAt, int blockAt, int end,
            int core, int life, int balance, TutorialFailure reason)
        {
            var doc = Scenario(initial, reason);
            var map = new Stage(Read(doc));
            doc.Remove("tutorial");
            doc["formatVersion"] = 8;
            var plain = new Stage(Read(doc, 8));
            var authored = Battle.CreateTutorial(map);
            var free = new Battle(map);
            var reference = new Trace("v9 configured", authored);
            var traces = new[] { reference,
                new Trace("v9 explicit", Battle.CreateTutorial(map, "platform1", "ground1")),
                new Trace("v8 explicit", Battle.CreateTutorial(plain, "platform1", "ground1")),
                new Trace("v9 free", free), new Trace("v8 free", new Battle(plain, true)) };
            var lessons = traces.Take(3).Select(t => t.Run).ToArray();
            Assert.That(authored.Tutorial.Plan, Is.SameAs(map.Tutorial));
            Assert.That(lessons.Skip(1).All(b => b.Tutorial.Plan == null));
            Assert.That(traces.Skip(3).All(t => t.Run.Tutorial == null));

            void Compare(string boundary)
            {
                var state = reference.State().ToArray();
                var lesson = authored.Tutorial;
                foreach (var other in traces.Skip(1))
                {
                    string where = $"{boundary} tick={authored.Tick} {other.Name}";
                    Assert.That(other.State(), Is.EqualTo(state), where);
                    Assert.That(other.Events, Is.EqualTo(reference.Events), where);
                    var t = other.Run.Tutorial;
                    if (t != null)
                        Assert.That((t.Step, t.Failure, t.PausesClock, t.GuardInstanceId, t.BeaconInstanceId),
                            Is.EqualTo((lesson.Step, lesson.Failure, lesson.PausesClock,
                                lesson.GuardInstanceId, lesson.BeaconInstanceId)), where);
                }
                foreach (var trace in traces) trace.Events.Clear();
            }

            void Buy(int slot, Defender unit)
            {
                foreach (var trace in traces) Assert.That(trace.Run.Actions.Deploy(slot, unit).Accepted, Is.True, trace.Name);
                Compare(unit.Id);
            }

            foreach (var trace in traces) Open(trace.Run);
            Compare("start");
            Buy(2, Roster.Beacon);
            int placed = -1, contact = -1, steps = 0;
            while (authored.State == Phase.Running)
            {
                Assert.That(steps, Is.LessThan(1000), "No terminal outcome");
                if (placed < 0)
                {
                    bool affordable = free.QuoteDeploy(3, Roster.Guard).Allowed;
                    Assert.That(authored.Tutorial.Step, Is.EqualTo(affordable ? PlaceGuard : WaitForFunds));
                    if (affordable)
                    {
                        placed = authored.Tick;
                        Buy(3, Roster.Guard);
                        Assert.That(authored.Tutorial.Step, Is.EqualTo(WaitForBlock));
                    }
                }
                if (contact < 0 && free.DeploymentAt(3)?.Occupant != null)
                {
                    contact = authored.Tick;
                    foreach (var run in lessons)
                    {
                        Assert.That(run.Tutorial.Step, Is.EqualTo(ExplainBlock));
                        Assert.That(run.Tutorial.PausesClock);
                        Assert.That(run.DeploymentAt(3).Occupant.HeldAt, Is.EqualTo(3));
                        Assert.That((run.Tutorial.Guard.Occupied, run.Tutorial.Guard.Capacity), Is.EqualTo((1, 1)));
                        Assert.That(run.Actions.AdvanceTutorial(ExplainBlock).Accepted);
                        Assert.That(run.Tutorial.Step, Is.EqualTo(Observe));
                    }
                    Compare("contact confirmed");
                }
                Assert.That(authored.IsPaused, Is.False);
                foreach (var trace in traces) trace.Run.Step();
                steps++;
                Compare("step");
                Assert.That(authored.Tick, Is.EqualTo(steps));
            }

            Assert.That((placed, contact, steps), Is.EqualTo((guardAt, blockAt, end)));
            Assert.That((authored.Health, authored.Balance), Is.EqualTo((core, balance)));
            Assert.That(authored.State, Is.EqualTo(reason == TutorialFailure.Defeat ? Phase.Defeat : Phase.Victory));
            foreach (var run in lessons)
            {
                var t = run.Tutorial;
                Assert.That(t.ResultReleased, Is.False);
                Assert.That(t.Failure, Is.EqualTo(reason));
                if (reason == TutorialFailure.None)
                {
                    Assert.That(t.Step, Is.EqualTo(InspectGuard));
                    Assert.That(run.Actions.InspectGuard(3, run.DeploymentAt(3).InstanceId).Accepted);
                    Assert.That(t.Step, Is.EqualTo(Summary));
                    Assert.That(run.DeploymentAt(3).Occupant, Is.Null);
                    Assert.That((t.Guard.Occupied, t.Guard.Capacity, t.Guard.Life), Is.EqualTo((0, 1, life)));
                    Assert.That(run.Actions.AdvanceTutorial(Summary).Accepted);
                    Assert.That(t.ResultReleased);
                }
                else
                {
                    Assert.That(t.Step, Is.EqualTo(Recovery));
                    Assert.That(run.Actions.InspectGuard(3, t.GuardInstanceId.Value).Accepted, Is.False);
                }
                Assert.That(run.Actions.AdvanceTutorial(Summary).Accepted, Is.False);
                Assert.That(t.ResultReleased, Is.EqualTo(reason == TutorialFailure.None));
            }
            Compare("result");
            Assert.That(reference.Changes, Is.GreaterThanOrEqualTo(2));
            Assert.That(reference.Shots, Is.Positive);
            Assert.That(reference.Hits, Is.Positive);
            TestContext.Out.WriteLine($"initial={initial} reason={reason} guard={placed} block={contact} steps={steps} " +
                $"changes={reference.Changes} shots={reference.Shots} hits={reference.Hits} five runs matched");
            foreach (var run in lessons)
            {
                var plan = run.Tutorial.Plan;
                run.Reset();
                Assert.That(run.Tutorial.Plan, Is.SameAs(plan));
                Assert.That(run.Tutorial.Step, Is.EqualTo(Briefing));
                Assert.That(run.Tutorial.Failure, Is.EqualTo(TutorialFailure.None));
                Assert.That(run.Balance, Is.EqualTo(initial));
                Assert.That(run.DeploymentOrder, Is.Empty);
            }
        }

        [Test]
        public void ResetInvalidatesActionsAndInstanceEvenAtTheSameInspectionStep()
        {
            var map = Stage.Parse(Sample().ToString());
            var run = Battle.CreateTutorial(map);
            int callbacks = 0;
            run.DeploymentChanged += (change, old, next) =>
            {
                if (change != DeploymentChange.Placed) return;
                callbacks++;
                Assert.That(run.Actions.Withdraw(next.Slot).Issue, Is.EqualTo(PlayerActionIssue.Busy));
                Assert.That(run.Actions.AdvanceTutorial(ExplainBlock).Issue, Is.EqualTo(PlayerActionIssue.Busy));
                run.Reset();
                run.Step();
                Assert.That(run.DeploymentAt(next.Slot), Is.SameAs(next));
            };

            void UntilStop(TutorialStep expected)
            {
                for (int i = 0; i < 1000 && !run.IsPaused && run.State == Phase.Running; i++) run.Step();
                Assert.That(run.Tutorial.Step, Is.EqualTo(expected));
            }

            long PlayToInspection()
            {
                Open(run);
                Assert.That(run.Actions.Deploy(2, Roster.Beacon).Accepted);
                UntilStop(PlaceGuard);
                Assert.That(run.Actions.Deploy(3, Roster.Guard).Accepted);
                UntilStop(ExplainBlock);
                int tick = run.Tick;
                run.SetPaused(true);
                run.SetPaused(false);
                Assert.That(run.Tutorial.PausesClock);
                run.Step();
                Assert.That(run.Tick, Is.EqualTo(tick));
                run.SetPaused(true);
                Assert.That(run.Actions.AdvanceTutorial(ExplainBlock).Accepted);
                Assert.That(run.Tutorial.PausesClock, Is.False);
                Assert.That(run.PlayerPaused);
                run.Step();
                Assert.That(run.Tick, Is.EqualTo(tick));
                run.SetPaused(false);
                UntilStop(InspectGuard);
                return run.DeploymentAt(3).InstanceId;
            }

            var stale = run.Actions;
            long oldId = PlayToInspection();
            run.Reset();
            Assert.That(run.Actions.OpeningIntelViewed, Is.False);
            Assert.That(run.Tutorial.Plan, Is.SameAs(map.Tutorial));
            Assert.That(run.Tutorial.GuardInstanceId, Is.Null);
            Assert.That(run.Tutorial.BeaconInstanceId, Is.Null);
            long current = PlayToInspection();
            Assert.That(callbacks, Is.EqualTo(4));
            Assert.That(current, Is.Not.EqualTo(oldId));
            Assert.That(stale.InspectGuard(3, current).Issue, Is.EqualTo(PlayerActionIssue.StaleRun));
            Assert.That(run.Actions.InspectGuard(3, oldId).Issue, Is.EqualTo(PlayerActionIssue.WrongTarget));
            Assert.That(run.Actions.InspectGuard(1, current).Issue, Is.EqualTo(PlayerActionIssue.WrongTarget));
            Assert.That(run.Actions.InspectGuard(3, current).Accepted);
            Assert.That(run.Actions.AdvanceTutorial(Summary).Accepted);
        }
    }
}
