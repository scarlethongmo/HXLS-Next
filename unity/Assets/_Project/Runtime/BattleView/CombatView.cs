using System.Collections.Generic;
using Hxls.Content;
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
            // Keep the translucent area behind impacts, health bars and charge indicators.
            foreach (int slot in battle.DeploymentOrder)
            {
                var post = battle.DeploymentAt(slot);
                if (post.Attack == AttackPhase.Windup && post.AimPoint is MapPosition point)
                    PaintImpactArea(pen, AimCenter(point), post.Unit.AreaRadius);
            }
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
            // Stacked opponents keep their real world positions. Separate their
            // bars in screen space and mark an opponent hidden by a guard.
            float bar = -offset;
            if (actor is Runner held && held.HeldAt >= 0)
            {
                bar = offset;
                var guard = battle.DeploymentAt(held.HeldAt);
                if (guard.Unit.BlockCapacity > 1 || guard.Unit.BlockRange > 0)
                {
                    if ((CenterOf(guard) - center).sqrMagnitude < width * width)
                    {
                        StudioArt.Dot(pen, Ink, center, 6);
                        StudioArt.Dot(pen, color, center, 4);
                    }
                    for (int i = 0; i < guard.Occupants.Count && guard.Occupants[i] != held; i++)
                    {
                        Vector2 delta = CenterOf(guard.Occupants[i]) - center;
                        if (Mathf.Abs(delta.x) < width && Mathf.Abs(delta.y) < 9) bar += 9;
                    }
                }
            }
            var start = center + new Vector2(-width / 2, bar);
            StudioArt.Line(pen, Ink, 7, start, start + Vector2.right * width);
            StudioArt.Line(pen, color, 3, start, start + Vector2.right * (width * actor.HealthRatio));
            if (actor.Attack != AttackPhase.Windup) return;
            Vector2 aim;
            if (actor.AimPoint is MapPosition point) aim = Project(AimCenter(point));
            else if (actor.Target != null) aim = CenterOf(actor.Target);
            else return;
            var flash = ally ? StudioArt.Gold : StudioArt.Warning;
            float charge = 1 - (actor.ImpactTick - battle.Tick) / (float)actor.Stats.WindupTicks;
            StudioArt.Line(pen, flash, 1, center, aim);
            StudioArt.Dot(pen, flash, center, 3 + 5 * charge);
            StudioArt.Dot(pen, Color.white, center, 2 + 2 * charge);
        }

        private Vector3 AimCenter(MapPosition point) => World(point) + .11f * Vector3.up;

        private void PaintImpactArea(Painter2D pen, Vector3 at, int radius)
        {
            // Project the fixed battle-plane disk, even if its original target is gone.
            Vector2 center = Project(at);
            float scale = radius / (float)MapPosition.Scale;
            Vector2 x = Project(at + scale * Vector3.right) - center;
            Vector2 z = Project(at + scale * Vector3.forward) - center;
            pen.BeginPath();
            pen.MoveTo(center + x);
            for (int i = 1; i < 48; i++)
            {
                float angle = 2 * Mathf.PI * i / 48;
                pen.LineTo(center + x * Mathf.Cos(angle) + z * Mathf.Sin(angle));
            }
            pen.ClosePath();
            pen.fillColor = new Color32(255, 207, 116, 35);
            pen.Fill();
            pen.lineWidth = 1.5f;
            pen.strokeColor = StudioArt.Gold;
            pen.Stroke();
            StudioArt.Dot(pen, StudioArt.Gold, center, 2);
        }
    }
}
