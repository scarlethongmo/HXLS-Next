using System.Collections.Generic;
using System.IO;
using System.Linq;
using Hxls.Content;
using Hxls.Simulation;
using Hxls.Verification;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed class Step46TriggerRuntimeTests
    {
        private static string Source(string name = "quay-drill") => File.ReadAllText(
            Path.Combine(TestContext.CurrentContext.TestDirectory, name + ".json"));

        private static Stage Map(string source, params TriggerRule[] rules)
        {
            var editor = new DraftEditor(StageDraft.Parse(source));
            Assert.That(editor.SetTriggers(rules, out var field), Is.True, field);
            return Stage.Parse(editor.Current.ToJson());
        }

        private static TriggerRule Rule(string id, TriggerEvent kind, string site = null, bool pause = true) =>
            new TriggerRule(id, kind, site, "Notice " + id, pause, site != null);

        [Test]
        public void InputEvidenceDistinguishesThreeIdenticalNonPausingReplays()
        {
            var map = Map(Source(), Rule("hint", TriggerEvent.Started, pause: false));
            (string frames, List<string> inputs) Run(int when)
            {
                var b = new Battle(map);
                var frames = new StringWriter();
                var inputs = new List<string>();
                var trace = new MoonhookTrace(b, frames, inputs.Add);
                b.Start();
                trace.Frame();
                for (int step = 0; step < 1000 && b.State == Phase.Running; step++)
                {
                    if (b.Tick == when) trace.Input(b.Actions.ConfirmTrigger(b.PendingTrigger));
                    b.Step();
                    trace.Frame();
                }
                Assert.That(b.State, Is.Not.EqualTo(Phase.Running));
                Assert.That(b.PendingTriggerCount, Is.Zero);
                Assert.That(b.TriggerHistory.Count, Is.EqualTo(1));
                return (frames.ToString(), inputs);
            }

            var now = Run(0);
            var later = Run(30);
            var none = Run(-1);
            Assert.That(now.frames, Is.EqualTo(later.frames));
            Assert.That(now.frames, Is.EqualTo(none.frames));
            Assert.That(none.inputs, Is.EqualTo(now.inputs.Take(1)));
            Assert.That(later.inputs[0], Is.EqualTo(now.inputs[0]));
            Assert.That(now.inputs[1], Does.Contain("confirm issue=None").And.Contain("tick=0 pending=0"));
            Assert.That(later.inputs[1], Does.Contain("tick=30 pending=0"));
        }

        [Test]
        public void TriggerInputsKeepTheRequestedOccurrenceAndPauseSourcesAcrossReset()
        {
            var b = new Battle(Map(Source(), Rule("stop", TriggerEvent.Started)));
            var inputs = new List<string>();
            var trace = new MoonhookTrace(b, new StringWriter(), inputs.Add);
            var old = b.Actions;
            b.Start();
            trace.Frame();
            var notice = b.PendingTrigger;
            b.Reset();
            b.Start();
            trace.Frame();
            b.SetPaused(true);
            var stale = old.ConfirmTrigger(notice);
            Assert.That(stale.ExpectedTrigger, Is.SameAs(notice));
            trace.Input(stale);
            trace.Input(b.Actions.ConfirmTrigger(notice));
            trace.Input(b.Actions.ConfirmTrigger(b.PendingTrigger));
            Assert.That(inputs[2], Does.Contain("run=2 confirm issue=StaleRun current=False rule=stop"));
            Assert.That(inputs[3], Does.Contain("issue=WrongTarget current=True").And.Contain("player=True lesson=False stage=True"));
            Assert.That(inputs[4], Does.Contain("issue=None").And.Contain("player=True lesson=False stage=False"));
        }

        [Test]
        public void TradeWhilePausedCommitsOnceAndConfirmOnlyReleasesItsOwnPause()
        {
            var b = new Battle(Map(Source(), Rule("site", TriggerEvent.Deployed, "post"),
                Rule("any", TriggerEvent.Deployed), Rule("other", TriggerEvent.Deployed, "gate")));
            b.Start();
            b.SetPaused(true);
            var actions = b.Actions;
            Assert.That(actions.Deploy(0, Roster.Beacon).Accepted, Is.False);
            Assert.That(b.TriggerHistory, Is.Empty);
            PlayerActionIssue? nested = null;
            b.FactCommitted += fact =>
            {
                if (fact.Kind == BattleFactKind.Deployed)
                    nested = actions.ConfirmTrigger(b.PendingTrigger).Issue;
            };
            var deployed = actions.Deploy(1, Roster.Beacon);
            Assert.That(deployed.Accepted);
            Assert.That(nested, Is.EqualTo(PlayerActionIssue.Busy));
            var first = b.PendingTrigger;
            Assert.That(first.Fact.SourceId, Is.EqualTo(deployed.InstanceId));
            Assert.That(first.Fact.Tick, Is.EqualTo(0));
            Assert.That(b.TriggerHistory.Select(n => n.Rule.Id), Is.EqualTo(new[] { "site", "any" }));
            Assert.That(actions.ConfirmTrigger(b.TriggerHistory[1]).Accepted, Is.False);
            Assert.That(actions.ConfirmTrigger(first).Accepted);
            Assert.That(actions.ConfirmTrigger(first).Accepted, Is.False);
            Assert.That(b.TriggerPaused && b.PlayerPaused);
            Assert.That(actions.ConfirmTrigger(b.PendingTrigger).Accepted);
            Assert.That(!b.TriggerPaused && b.PlayerPaused);
            b.Step();
            Assert.That(b.Tick, Is.Zero);
            b.SetPaused(false);
            b.Step();
            Assert.That(b.Tick, Is.EqualTo(1));
        }

        [Test]
        public void ResetInvalidatesBothRunAndOccurrenceEvenWhenRuleAndTickMatch()
        {
            var b = new Battle(Map(Source(), Rule("opening", TriggerEvent.Started)));
            var prior = b.Actions;
            b.Start();
            var old = b.PendingTrigger;
            Assert.That(old, Is.Not.Null);
            b.Reset();
            Assert.That(b.TriggerHistory, Is.Empty);
            Assert.That(b.IsPaused, Is.False);
            b.Start();
            var current = b.PendingTrigger;
            Assert.That(current, Is.Not.SameAs(old));
            Assert.That(prior.ConfirmTrigger(current).Issue, Is.EqualTo(PlayerActionIssue.StaleRun));
            Assert.That(b.Actions.ConfirmTrigger(old).Issue, Is.EqualTo(PlayerActionIssue.WrongTarget));
            Assert.That(b.Actions.ConfirmTrigger(null).Accepted, Is.False);
            Assert.That(b.Actions.ConfirmTrigger(current).Accepted);
            Assert.That(b.IsPaused, Is.False);
        }

        [Test]
        public void NoClockDebtOrCombatDifferenceWhenAcknowledgedAtEachBoundary()
        {
            var file = JObject.Parse(Source());
            file["rules"]["initialBalance"] = 400;
            var source = file.ToString();
            var plain = new Battle(Stage.Parse(source));
            var guided = new Battle(Map(source, Rule("hit", TriggerEvent.Hit, "post"),
                Rule("idle", TriggerEvent.Income, pause: false),
                Rule("enemy", TriggerEvent.Spawned), Rule("stop", TriggerEvent.Blocked, "gate")));
            var observed = new List<string>();
            foreach (var b in new[] { plain, guided })
            {
                Assert.That(b.Deploy(0, Roster.Guard));
                b.Start();
                Assert.That(b.Deploy(1, Roster.Beacon));
            }
            for (int i = 0; i < 1500 && plain.State == Phase.Running; i++)
            {
                plain.Step();
                guided.Step();
                while (guided.PendingTrigger is TriggerNotice n)
                {
                    Assert.That(n.Fact.Tick, Is.EqualTo(guided.Tick));
                    Assert.That(guided.IsPaused, Is.EqualTo(n.Rule.Pause));
                    if (n.Rule.Pause)
                    {
                        guided.Step();
                        Assert.That(guided.Tick, Is.EqualTo(n.Fact.Tick));
                    }
                    if (n.Rule.SiteId != null) Assert.That(n.Fact.SiteId, Is.EqualTo(n.Rule.SiteId));
                    if (n.Rule.Event == TriggerEvent.Blocked)
                    {
                        Assert.That(guided.DeploymentAt(0).InstanceId, Is.EqualTo(n.Fact.SourceId));
                        Assert.That(guided.DeploymentAt(0).Occupant?.InstanceId, Is.EqualTo(n.Fact.TargetId));
                    }
                    observed.Add(n.Rule.Id);
                    Assert.That(guided.Actions.ConfirmTrigger(n).Accepted);
                }

                Assert.That((guided.Tick, guided.State, guided.Balance, guided.Health, guided.Spawned,
                    guided.Defeated, guided.Blocks), Is.EqualTo((plain.Tick, plain.State, plain.Balance,
                    plain.Health, plain.Spawned, plain.Defeated, plain.Blocks)), $"Boundary {i}");
            }
            Assert.That(plain.State, Is.Not.EqualTo(Phase.Running));
            Assert.That(observed, Is.EquivalentTo(new[] { "idle", "enemy", "hit", "stop" }));
            Assert.That(guided.TriggerHistory.Select(n => n.Rule.Id), Is.EqualTo(observed));
        }

        [Test]
        public void FailingObserversCannotDropOtherRulesInTheBatchOrKeepAnOldPauseAlive()
        {
            var file = JObject.Parse(Source());
            file["waves"][0]["groups"][0]["delay"] = BattleEconomy.IncomeInterval - 1;
            var b = new Battle(Map(file.ToString(), Rule("wait", TriggerEvent.Income)));
            b.FactCommitted += fact =>
            {
                if (fact.Kind == BattleFactKind.Spawned) throw new System.InvalidOperationException("observer");
            };
            b.Start();
            for (int i = 1; i < BattleEconomy.IncomeInterval; i++) b.Step();
            Assert.Throws<System.InvalidOperationException>(b.Step);
            Assert.That(b.TriggerPaused);
            Assert.That(b.PendingTrigger.Fact.Kind, Is.EqualTo(BattleFactKind.Income));
            Assert.That(b.PendingTrigger.Fact.Tick, Is.EqualTo(b.Tick));
            b.DeploymentChanged += (_, _, _) => throw new System.InvalidOperationException("legacy");
            Assert.Throws<System.InvalidOperationException>(b.Reset);
            Assert.That(b.TriggerHistory, Is.Empty);
            Assert.That(b.IsPaused, Is.False);
            b.Start();
            Assert.That(b.State, Is.EqualTo(Phase.Running));
        }

        [Test]
        public void DefeatSuppressesIncomeFromTheSameStepAndClearsUnacknowledgedHints()
        {
            // Align one leak to the first payment, independent of the current
            // enemy speed or the rounding used by a particular route.
            var file = JObject.Parse(Source());
            file["health"] = 1;
            file["travelTicks"] = 1;
            var group = file["waves"][0]["groups"][0];
            group["delay"] = 0;
            var probe = new Battle(Stage.Parse(file.ToString()));
            probe.Start();
            while (probe.Tick < BattleEconomy.IncomeInterval && probe.State == Phase.Running) probe.Step();
            Assert.That(probe.State, Is.EqualTo(Phase.Defeat));
            group["delay"] = BattleEconomy.IncomeInterval - probe.Tick;

            var b = new Battle(Map(file.ToString(), Rule("hint", TriggerEvent.Started, pause: false),
                Rule("wait", TriggerEvent.Income)));
            b.Start();
            var old = b.PendingTrigger;
            Assert.That(old, Is.Not.Null);
            var initial = b.Balance;
            for (int i = 0; i < BattleEconomy.IncomeInterval; i++) b.Step();
            Assert.That(b.State, Is.EqualTo(Phase.Defeat));
            Assert.That(b.Balance, Is.GreaterThan(initial));
            Assert.That(b.PendingTrigger, Is.Null);
            Assert.That(b.TriggerHistory.Count, Is.EqualTo(1));
            Assert.That(b.Actions.ConfirmTrigger(old).Accepted || b.IsPaused, Is.False);
        }

        [Test]
        public void OptingIntoFixedTutorialIsIndependentOfFreePlayRules()
        {
            var map = Map(Source("forkwatch"), Rule("start", TriggerEvent.Started));
            var normal = new Battle(map);
            normal.Start();
            Assert.That(normal.TriggerPaused);
            var lesson = Battle.CreateTutorial(map);
            Assert.That(lesson.Actions.AdvanceTutorial(TutorialStep.Briefing).Accepted);
            Assert.That(lesson.Actions.ViewIntel(0).Accepted);
            Assert.That(lesson.Actions.ConfirmStart().Accepted);
            Assert.That(lesson.Tutorial.Step, Is.EqualTo(TutorialStep.PlaceBeacon));
            Assert.That(lesson.IsPaused);
            Assert.That(lesson.TriggerPaused, Is.False);
            Assert.That(lesson.TriggerHistory, Is.Empty);
        }
    }
}
