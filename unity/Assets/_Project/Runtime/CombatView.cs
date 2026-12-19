using System.Collections.Generic;
using Hxls.Simulation;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hxls.Player
{
    internal sealed partial class BoardView
    {
        private readonly VisualElement overlay;
        private readonly List<Impact> impacts = new List<Impact>();
        private static readonly Color Ink = new Color32(9, 23, 36, 255);

        // Hit is the sole source of impact effects. Snapshot before movement and
        // removal, without accessing scene objects during the simulation callback.
        private readonly struct Impact
        {
            public readonly int Tick, Amount;
            public readonly Combatant From, To;
            public readonly Vector3 Start, End;
            public readonly bool Fatal;

            public Impact(int tick, Combatant from, Combatant to, int amount, Vector3 start, Vector3 end)
            {
                Tick = tick;
                From = from;
                To = to;
                Amount = amount;
                Start = start;
                End = end;
                Fatal = to.Life == 0;
            }
        }

        private Vector3 Anchor(Combatant actor)
        {
            if (actor is Runner runner) return Position(runner, 1);
            var post = (Deployment)actor;
            return Placement(post.Slot) + Vector3.up * (post.Unit.IsRanged ? .98f : .63f);
        }

        private void RecordHit(Combatant from, Combatant to, int amount) =>
            impacts.Add(new Impact(battle.Tick, from, to, amount, Anchor(from), Anchor(to)));

        private bool Replaced(Combatant actor) => actor is Deployment old &&
            battle.DeploymentAt(old.Slot) is Deployment current && current.InstanceId != old.InstanceId;

        private void RefreshCombat()
        {
            for (int i = impacts.Count - 1; i >= 0; i--)
            {
                var hit = impacts[i];
                if (battle.Tick - hit.Tick > (hit.Fatal ? 10 : 5) || Replaced(hit.From) || Replaced(hit.To))
                    impacts.RemoveAt(i);
            }
            overlay.MarkDirtyRepaint();
        }

        private Vector2 Project(Vector3 at)
        {
            Vector3 point = camera.WorldToScreenPoint(at);
            return new Vector2(point.x, camera.pixelHeight - point.y);
        }

        private Vector2 CenterOf(Combatant actor) => Project(
            units.TryGetValue(actor.InstanceId, out var model) ? model.position : Anchor(actor));

        private void PaintCombat(MeshGenerationContext context)
        {
            var pen = context.painter2D;
            foreach (var hit in impacts)
            {
                int age = battle.Tick - hit.Tick;
                var end = Project(hit.End);
                var color = hit.From is Runner ? StudioArt.Coral : StudioArt.Gold;
                if (age <= 4)
                {
                    StudioArt.Line(pen, color, 5 - age, Project(hit.Start), end);
                    StudioArt.Dot(pen, Color.white, end, 3 + hit.Amount);
                }
                if (!hit.Fatal) continue;
                for (int i = 0; i < 6; i++)
                {
                    float angle = i * Mathf.PI / 3;
                    var dir = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle));
                    var at = end + dir * (4 + age * 1.7f);
                    StudioArt.Line(pen, color, 2, at, at + dir * (11 - age));
                }
            }
            foreach (var unit in battle.Runners) PaintStatus(pen, unit);
            foreach (int slot in battle.DeploymentOrder) PaintStatus(pen, battle.DeploymentAt(slot));
        }

        private void PaintStatus(Painter2D pen, Combatant actor)
        {
            bool ally = actor is Deployment;
            var center = CenterOf(actor);
            var color = ally ? StudioArt.Mint : StudioArt.Coral;
            float width = Mathf.Clamp(PixelsPerTile * .54f, 16, 36);
            float offset = Mathf.Max(12, PixelsPerTile * (ally ? .31f : .38f));
            // Opposite edges keep both bars readable during a ground duel.
            var start = center + new Vector2(-width / 2, actor is Runner r && r.HeldAt >= 0 ? offset : -offset);
            StudioArt.Line(pen, Ink, 7, start, start + Vector2.right * width);
            StudioArt.Line(pen, color, 3, start, start + Vector2.right * (width * actor.HealthRatio));
            if (actor.Attack != AttackPhase.Windup || actor.Target == null) return;

            var aim = CenterOf(actor.Target);
            var flash = ally ? StudioArt.Gold : StudioArt.Warning;
            float charge = 1 - (actor.ImpactTick - battle.Tick) / (float)actor.Stats.WindupTicks;
            StudioArt.Line(pen, flash, 1, center, aim);
            StudioArt.Dot(pen, flash, center, 3 + 5 * charge);
            StudioArt.Dot(pen, Color.white, center, 2 + 2 * charge);
        }
    }
}
