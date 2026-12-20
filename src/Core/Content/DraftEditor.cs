using System;
using System.Collections.Generic;
using System.Linq;

namespace Hxls.Content
{
    // One pointer stroke = one undo item, regardless of sampling rate.
    public sealed partial class DraftEditor
    {
        private const int HistoryLimit = 128;
        private readonly List<StageDraft> undo = new List<StageDraft>();
        private readonly Stack<StageDraft> redo = new Stack<StageDraft>();
        private StageDraft checkpoint, strokeStart;
        private bool erasing, canBridge;
        private int moving = -1;

        public StageDraft Current { get; private set; }
        public bool Dirty => Current != checkpoint;
        public bool CanUndo => undo.Count != 0;
        public bool CanRedo => redo.Count != 0;
        public bool Drawing => strokeStart != null;
        public int RejectedCell { get; private set; } = -1;

        public DraftEditor(StageDraft initial) =>
            Current = checkpoint = initial ?? throw new ArgumentNullException(nameof(initial));

        public void MarkSaved()
        {
            EndStroke();
            checkpoint = Current;
        }

        public void Settings(string title, int waveSize, int spawnInterval, int travelTicks, int health)
        {
            EndStroke();
            var d = Current;
            if (title == d.Title && waveSize == d.WaveSize && spawnInterval == d.SpawnInterval &&
                travelTicks == d.TravelTicks && health == d.Health) return;
            var next = d.WithSettings(title, waveSize, spawnInterval, travelTicks, health);
            Record(d);
            Current = next;
        }

        public StageRuleIssue SetRules(int initialBalance, IEnumerable<string> defenderIds)
        {
            if (Current.IsGrid) return StageRuleIssue.Unavailable;
            var issue = StageRules.TryCreate(initialBalance, defenderIds, out var rules, out _, Current.Catalog);
            if (issue != StageRuleIssue.None) return issue;
            if (Current.Rules.InitialBalance == initialBalance &&
                Current.Rules.DefenderIds.SequenceEqual(rules.DefenderIds)) return StageRuleIssue.None;

            EndStroke();
            Record(Current);
            Current = Current.WithRules(rules);
            return StageRuleIssue.None;
        }

        public bool SetTriggers(IEnumerable<TriggerRule> rules, out string invalidField)
        {
            invalidField = "triggers";
            if (Current.IsGrid || !TriggerRule.TrySnapshot(rules, out var next, out invalidField)) return false;
            var old = Current.Triggers;
            if (old.Count == next.Count && old.Zip(next, (a, b) => a.SameAs(b)).All(equal => equal))
                return true;

            EndStroke();
            Record(Current);
            Current = Current.WithTriggers(next);
            return true;
        }

        public TutorialEditIssue SetTutorial(string entryId, string coreId,
            string platformSiteId, string groundSiteId, string briefing, string beacon,
            string guard, string block, string summary, out string invalidField)
        {
            invalidField = null;
            if (Current.IsGrid) return TutorialEditIssue.Unavailable;
            var issue = TutorialPlan.TryCreate(entryId, coreId, platformSiteId, groundSiteId,
                briefing, beacon, guard, block, summary, out var plan, out invalidField);
            if (issue != TutorialEditIssue.None || plan.SameAs(Current.Tutorial)) return issue;
            return ApplyTutorial(plan);
        }

        public TutorialEditIssue ClearTutorial()
        {
            if (Current.IsGrid) return TutorialEditIssue.Unavailable;
            return Current.Tutorial == null ? TutorialEditIssue.None : ApplyTutorial(null);
        }

        private TutorialEditIssue ApplyTutorial(TutorialPlan plan)
        {
            EndStroke();
            Record(Current);
            Current = Current.WithTutorial(plan);
            return TutorialEditIssue.None;
        }

        public void ClearRoute()
        {
            EndStroke();
            if (Current.Route.Count == 0) return;
            Record(Current);
            Current = Current.WithRoute(Array.Empty<int>());
        }

        public void GroupSettings(string title, int wave, int group, int count, int interval, int delay,
            int travelTicks, int health)
        {
            EndStroke();
            var d = Current;
            var order = d.Network.Waves[wave].Groups[group];
            if (title == d.Title && count == order.Count && interval == order.Interval && delay == order.Delay &&
                travelTicks == d.TravelTicks && health == d.Health) return;
            var network = d.Network.WithGroup(wave, group, count, interval, delay);
            var next = d.WithNetwork(network, title, travelTicks, health);
            Record(d);
            Current = next;
        }

        public void BeginMove(int point)
        {
            EndStroke();
            if (point < 0 || point >= (Current.Network?.Points.Count ?? Current.Sketch?.Points.Count ?? 0))
                throw new ArgumentOutOfRangeException(nameof(point));
            moving = point;
            strokeStart = Current;
        }

        // Recompute from the start snapshot. A rejected drop or a return to the start creates no history.
        public RouteIssue MoveTo(int x, int y, bool snap)
        {
            if (movingGround >= 0) return SlideGround(x, y, snap);
            if (moving < 0) throw new InvalidOperationException("Begin a waypoint or deployment move first");
            var d = strokeStart;
            if (!TryPosition(x, y, snap, out var to))
            {
                Current = d;
                return RouteIssue.Outside;
            }
            var start = (d.Network?.Points ?? d.Sketch.Points)[moving].Position;
            if (start.X == to.X && start.Y == to.Y) { Current = d; return RouteIssue.None; }
            var last = (Current.Network?.Points ?? Current.Sketch.Points)[moving].Position;
            if (last.X == to.X && last.Y == to.Y) return RouteIssue.None;
            if (d.Sketch != null) return MoveSketchPoint(d, to);
            var network = d.Network.Move(moving, to, out var issue);
            Current = network == null ? d : d.WithNetwork(network, d.Title, d.TravelTicks, d.Health);
            return issue;
        }

        public bool TryPosition(int x, int y, bool snap, out MapPosition to)
        {
            const int scale = MapPosition.Scale;
            to = default;
            if (x < 0 || y < 0 || x >= Current.Width * scale || y >= Current.Height * scale)
                return false;
            int Coordinate(int value, int size) => snap ? value / scale * scale + scale / 2
                : Math.Max(scale / 2, Math.Min(value, size * scale - scale / 2));
            to = new MapPosition(Coordinate(x, Current.Width), Coordinate(y, Current.Height));
            return true;
        }

        public RouteIssue InsertBend(int road, int x, int y, bool snap)
        {
            EndStroke();
            if (Current.Network == null || !TryPosition(x, y, snap, out var at)) return RouteIssue.Outside;
            var issue = Current.Network.InsertBend(road, at, out var next);
            if (issue == RouteIssue.None) ReplaceNetwork(next);
            return issue;
        }

        public RouteIssue RemoveBend(int point)
        {
            EndStroke();
            if (Current.Network == null) return RouteIssue.Outside;
            var issue = Current.Network.RemoveBend(point, out var next);
            if (issue == RouteIssue.None) ReplaceNetwork(next);
            return issue;
        }

        private void ReplaceNetwork(RoadNetwork next)
        {
            Record(Current);
            Current = Current.WithNetwork(next, Current.Title, Current.TravelTicks, Current.Health);
        }

        public RouteIssue BeginStroke(int cell, bool erase = false)
        {
            EndStroke();
            if (!Current.IsGrid) throw new InvalidOperationException("Use BeginMove for waypoints");
            strokeStart = Current;
            erasing = erase;
            canBridge = false;
            return DragTo(cell);
        }

        public RouteIssue DragTo(int cell)
        {
            if (!Drawing || moving >= 0 || movingGround >= 0) throw new InvalidOperationException("Begin a grid stroke first");
            RejectedCell = -1;
            var path = new List<int>(Current.Route);
            if (cell < 0 || cell >= Current.Width * Current.Height) return RouteIssue.Outside;
            if (erasing)
            {
                int index = path.IndexOf(cell);
                if (index >= 0) Current = Current.WithRoute(path.Take(index));
                return RouteIssue.None;
            }

            // Fill straight gaps between accepted drag samples only. Never invent a corner
            // or join a distant click. Reject a blocked segment without drawing part of it.
            int last = path.Count == 0 ? -1 : path[path.Count - 1];
            if (cell != last)
            {
                int first = cell, step = 1;
                if (canBridge && (cell / Current.Width == last / Current.Width ||
                                  cell % Current.Width == last % Current.Width))
                {
                    step = Math.Sign(cell - last) * (cell / Current.Width == last / Current.Width ? 1 : Current.Width);
                    first = last + step;
                }
                var seen = new HashSet<int>(path);
                for (int next = first; ; next += step)
                {
                    var issue = Current.CheckNext(path, seen, next);
                    if (issue != RouteIssue.None)
                    {
                        RejectedCell = next;
                        return issue;
                    }
                    path.Add(next);
                    seen.Add(next);
                    if (next == cell) break;
                }
                Current = Current.WithRoute(path);
            }
            canBridge = true;
            return RouteIssue.None;
        }

        // Pointer cancellation rolls back the preview without consuming undo or redo.
        public void CancelStroke()
        {
            if (!Drawing) return;
            Current = strokeStart;
            RejectedCell = -1;
            EndStroke();
        }

        public void EndStroke()
        {
            if (!Drawing) return;
            if (Current != strokeStart) Record(strokeStart);
            strokeStart = null;
            moving = movingGround = -1;
        }

        private void Record(StageDraft previous)
        {
            if (undo.Count == HistoryLimit) undo.RemoveAt(0);
            undo.Add(previous);
            redo.Clear();
        }

        public void Undo()
        {
            EndStroke();
            if (!CanUndo) return;
            redo.Push(Current);
            Current = undo[undo.Count - 1];
            undo.RemoveAt(undo.Count - 1);
        }

        public void Redo()
        {
            EndStroke();
            if (!CanRedo) return;
            undo.Add(Current);
            Current = redo.Pop();
        }
    }
}
