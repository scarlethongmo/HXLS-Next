using System;
using System.Collections.Generic;
using System.Linq;

namespace Hxls.Content
{
    // A flight is independent of the roads beneath it. Only the two endpoints
    // are graph references. Consecutive quadratic arcs meet halfway between handles.
    public sealed class AirPath
    {
        public const int MaxControls = 8;
        private const int Steps = 32, Precision = Steps * Steps;
        public MapPosition Start { get; }
        public MapPosition End { get; }
        public IReadOnlyList<MapPosition> Controls { get; }
        public int Length { get; }

        // Retain the Bezier numerator as a fixed-point coordinate until the final
        // position lookup. Quantizing every short chord to map units distorts speed.
        private readonly struct Sample
        {
            public readonly int X, Y, Distance;

            public Sample(int x, int y, int distance) { X = x; Y = y; Distance = distance; }
        }

        private readonly Sample[] samples;

        public AirPath(MapPosition start, MapPosition end, IReadOnlyList<MapPosition> controls)
        {
            if (controls == null || controls.Count > MaxControls) throw new ArgumentOutOfRangeException(nameof(controls));
            const int limit = StageDraft.MaxSize * MapPosition.Scale;
            bool Bounded(MapPosition p) => p.X >= 0 && p.Y >= 0 && p.X <= limit && p.Y <= limit;
            if (!Bounded(start) || !Bounded(end) || controls.Any(p => !Bounded(p)))
                throw new ArgumentOutOfRangeException(nameof(controls));
            Start = start;
            End = end;
            Controls = Array.AsReadOnly(controls.ToArray());
            if (Controls.Count == 0)
            {
                Length = start.Distance(end);
                return;
            }

            samples = new Sample[Controls.Count * Steps + 1];
            samples[0] = new Sample(start.X * Precision, start.Y * Precision, 0);
            var a = start;
            for (int i = 0; i < Controls.Count; i++)
            {
                var h = Controls[i];
                var b = i + 1 == Controls.Count ? end : new MapPosition(
                    (h.X + Controls[i + 1].X) / 2, (h.Y + Controls[i + 1].Y) / 2);
                for (int t = 1; t <= Steps; t++)
                {
                    int s = Steps - t;
                    int x = s * s * a.X + 2 * s * t * h.X + t * t * b.X;
                    int y = s * s * a.Y + 2 * s * t * h.Y + t * t * b.Y;
                    int k = i * Steps + t;
                    var prev = samples[k - 1];
                    int segment = MapPosition.RoundedLength(x - prev.X, y - prev.Y);
                    samples[k] = new Sample(x, y, prev.Distance + segment);
                }
                a = b;
            }
            Length = Round(samples[samples.Length - 1].Distance);
        }

        private static int Round(int n) => (n + Precision / 2) / Precision;

        // Advance by distance, not by the curve parameter. The editor, ranged
        // attacks and renderer all query this same table, including on turns.
        public MapPosition PositionAt(int distance)
        {
            if (distance <= 0) return Start;
            if (distance >= Length) return End;
            if (samples == null) return MapPosition.Between(Start, End, distance, Length);
            int lo = 0, hi = samples.Length - 1;
            int at = (int)((long)distance * samples[hi].Distance / Length);
            // Upper bound also skips zero-length chords at coincident handles.
            while (lo + 1 < hi)
            {
                int mid = (lo + hi) / 2;
                if (samples[mid].Distance <= at) lo = mid;
                else hi = mid;
            }
            var a = samples[lo];
            var b = samples[hi];
            int Interpolate(int from, int to) => Round(from +
                (int)((long)(to - from) * (at - a.Distance) / (b.Distance - a.Distance)));
            return new MapPosition(Interpolate(a.X, b.X), Interpolate(a.Y, b.Y));
        }
    }
}
