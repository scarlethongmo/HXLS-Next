using System;
using System.Collections.Generic;
using System.Linq;

namespace Hxls.Content
{
    // One pointer stroke = one undo item, regardless of sampling rate.
    public sealed class DraftEditor
    {
        private const int HistoryLimit = 128;
        private readonly List<StageDraft> undo = new List<StageDraft>();
        private readonly Stack<StageDraft> redo = new Stack<StageDraft>();
        private StageDraft checkpoint, strokeStart;
        private bool erasing, canBridge;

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

        public void ClearRoute()
        {
            EndStroke();
            if (Current.Route.Count == 0) return;
            Record(Current);
            Current = Current.WithRoute(Array.Empty<int>());
        }

        public RouteIssue BeginStroke(int cell, bool erase = false)
        {
            EndStroke();
            strokeStart = Current;
            erasing = erase;
            canBridge = false;
            return DragTo(cell);
        }

        public RouteIssue DragTo(int cell)
        {
            if (!Drawing) throw new InvalidOperationException("Begin a stroke first");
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

        public void EndStroke()
        {
            if (!Drawing) return;
            if (Current != strokeStart) Record(strokeStart);
            strokeStart = null;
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
