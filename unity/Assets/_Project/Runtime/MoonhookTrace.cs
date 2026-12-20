using System;
using System.IO;
using System.Text;
using Hxls.Simulation;
using static System.FormattableString;

namespace Hxls.Verification
{
    // One observer, two independent drivers. No engine state, elapsed time or test inputs here.
    internal sealed class MoonhookTrace
    {
        private readonly Battle battle;
        private readonly StringBuilder text = new StringBuilder();

        private readonly TextWriter stream;
        private readonly Action<string> input;
        private PlayerActions actions;
        private int run, notices;

        public MoonhookTrace(Battle battle, TextWriter stream = null, Action<string> input = null)
        {
            this.battle = battle;
            this.stream = stream;
            this.input = input;
            // Keep the original Moonhook format for maps without packs.
            var packages = battle.Map.RequiredPackages;
            foreach (var pack in packages)
                Line($"pack {pack.Id} v{pack.Version} sha256={pack.Sha256}");
            if (packages.Count != 0)
                battle.FactCommitted += f => Line($"{f.Tick} fact {f.Sequence} {f.Kind} wave={f.WaveIndex} source={f.SourceId} target={f.TargetId} site={f.SiteId} unit={f.UnitId} amount={f.Amount}");
            battle.DeploymentChanged += (reason, old, next) =>
                Line($"{battle.Tick} {reason} {old?.InstanceId}>{next?.InstanceId} funds={battle.Balance}");
            battle.Hit += (source, target, amount) =>
                Line($"{battle.Tick} hit {source.InstanceId}>{target.InstanceId} damage={amount} life={target.Life}");
            battle.Shot += (slot, runner) => Line($"{battle.Tick} shot {slot}>{runner.InstanceId}");
        }

        private void Line(System.FormattableString line) => text.Append(Invariant(line)).Append('\n');

        // Inputs have a separate sink. A non-pausing notice can be confirmed at
        // different ticks with no difference at all in the combat trace.
        private void ObserveRun()
        {
            if (actions == battle.Actions) return;
            actions = battle.Actions;
            run++;
            notices = 0;
        }

        private void Notice(string kind, TriggerNotice notice)
        {
            input(Invariant($"HXLS_TRIGGER run={run} {kind} rule={notice?.Rule.Id} fact={notice?.Fact.Sequence} fired={notice?.Fact.Tick} tick={battle.Tick} pending={battle.PendingTriggerCount} player={battle.PlayerPaused} lesson={battle.Tutorial?.PausesClock == true} stage={battle.TriggerPaused}"));
        }

        public void Input(PlayerActionResult result)
        {
            if (input == null || result.Kind != PlayerActionKind.ConfirmTrigger) return;
            ObserveRun();
            Notice($"confirm issue={result.Issue} current={result.Source == actions}", result.ExpectedTrigger);
        }

        private void Actor(Combatant actor)
        {
            text.Append(Invariant($" #{actor.InstanceId} hp={actor.Life} at={actor.Position.X},{actor.Position.Y}"));
            text.Append(Invariant($" {actor.Attack}>{actor.TargetInstanceId} impact={actor.ImpactTick} ready={actor.ReadyTick}"));
        }

        public void Frame()
        {
            var b = battle;
            if (input != null)
            {
                ObserveRun();
                while (notices < b.TriggerHistory.Count) Notice("matched", b.TriggerHistory[notices++]);
            }
            text.Append(Invariant($"{b.Tick} {b.State} paused={b.IsPaused} funds={b.Balance} next={b.NextIncomeTick}"));
            text.Append(Invariant($" core={b.Health} spawned={b.Spawned} kills={b.Defeated} blocks={b.Blocks}"));
            foreach (int slot in b.DeploymentOrder)
            {
                var d = b.DeploymentAt(slot);
                text.Append(Invariant($" | {slot}:{d.Unit.Id} holds={d.Occupant?.InstanceId}"));
                if (d.Unit.BlockCapacity > 1 || d.Unit.BlockRange > 0)
                {
                    text.Append(Invariant($" used={d.BlockUsed}/{d.Unit.BlockCapacity} occupants="));
                    for (int i = 0; i < d.Occupants.Count; i++)
                    {
                        var held = d.Occupants[i];
                        if (i > 0) text.Append(',');
                        text.Append(Invariant($"{held.InstanceId}:{held.Enemy.BlockCost}"));
                    }
                }
                if (d.AimPoint is Hxls.Content.MapPosition aim)
                    text.Append(Invariant($" aim={aim.X},{aim.Y} radius={d.Unit.AreaRadius}"));
                Actor(d);
            }
            foreach (var r in b.Runners)
            {
                text.Append(Invariant($" | {r.Id}:{r.EnemyId} held={r.HeldAt} lane={r.Lateral}"));
                text.Append(Invariant($" progress={r.RoadProgress} advance={r.LastAdvance} from={r.PreviousPosition.X},{r.PreviousPosition.Y}"));
                Actor(r);
            }
            text.Append('\n');
            if (stream == null) return;
            stream.Write(text.ToString());
            text.Clear();
        }

        public void Save(string path) => File.WriteAllText(path, text.ToString(), new UTF8Encoding(false));
    }
}
