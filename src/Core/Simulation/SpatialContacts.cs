using System;
using System.Collections.Generic;
using Hxls.Content;

namespace Hxls.Simulation
{
    public sealed partial class Battle
    {
        // Contact time is a fraction of this movement step, never a render time.
        // Compare scaled advances by cross multiplication so different speeds can compete.
        private const int Fraction = 1 << 16;
        private readonly bool spatialRules;
        private readonly List<Contact> contacts = new List<Contact>();

        private readonly struct Contact : IComparable<Contact>
        {
            public readonly Runner Runner;
            public readonly Deployment Post;
            public readonly MapPosition Position;
            public readonly int Advance;
            private readonly long elapsed;

            public Contact(Runner runner, Deployment post, MapPosition position, long advance)
            {
                Runner = runner;
                Post = post;
                Position = position;
                elapsed = advance;
                Advance = (int)(advance / Fraction);
            }

            public int CompareTo(Contact other)
            {
                int order = (elapsed * other.Runner.Stats.MoveSpeed)
                    .CompareTo(other.elapsed * Runner.Stats.MoveSpeed);
                if (order != 0) return order;
                order = Runner.Id.CompareTo(other.Runner.Id);
                return order != 0 ? order : Post.InstanceId.CompareTo(other.Post.InstanceId);
            }
        }

        private static bool Suppressed(Runner runner, Deployment post, int progress)
        {
            if (runner.Releases == null) return false;
            var band = runner.Releases[post.Slot];
            // Point-to-point revisits already have separate authored occurrences.
            return progress < band.ExitAt && (!band.FromPoint || post.Unit.BlockRange > 0);
        }

        // Enter at D, keep a live binding through 6D/5. Compare squares without rounding.
        private static bool OutsideBand(MapPosition a, MapPosition b, int radius) =>
            OutsideBand(a.DistanceSquared(b), radius);

        private static bool OutsideBand(int distanceSquared, int radius) =>
            25L * distanceSquared > 36L * radius * radius;

        private void RefreshContacts()
        {
            if (!spatialRules) return;
            foreach (var runner in runners)
            {
                if (runner.Releases != null)
                {
                    for (int slot = 0; slot < deployments.Length; slot++)
                    {
                        ref var band = ref runner.Releases[slot];
                        if (band.Radius == 0) continue;
                        if (runner.ScaledProgress >= band.ExitAt ||
                            OutsideBand(runner.Position, band.Center, band.Radius))
                            band = default;
                    }
                }
                if (runner.HeldAt < 0) continue;
                var post = deployments[runner.HeldAt];
                if (post.Unit.BlockRange > 0 && OutsideBand(runner.Position, post.Position,
                    post.Unit.BlockRange + runner.Stats.CollisionRadius)) Release(post, runner);
            }
        }

        private void FindExits(Runner runner, int end)
        {
            if (runner.Releases == null) return;
            int travel = Map.TravelTicks, pending = 0;
            for (int slot = 0; slot < runner.Releases.Length; slot++)
            {
                ref var band = ref runner.Releases[slot];
                if (band.ExitAt == 0) continue;
                int range = deployments[slot]?.Unit.BlockRange ?? 0;
                // A point has no disk. Only the first actual spatial replacement
                // defines one. Check the maximum real excursion during the vacancy.
                if (band.Radius == 0)
                {
                    if (range == 0) continue;
                    if (OutsideBand(band.FarthestSquared, range + runner.Stats.CollisionRadius))
                    {
                        band = default;
                        continue;
                    }
                }
                // A larger replacement must also let this pass leave its own disk.
                band.Radius = Math.Max(band.Radius, range + runner.Stats.CollisionRadius);
                band.ExitAt = int.MaxValue;
                pending |= 1 << slot;
            }
            for (int d = runner.ScaledProgress / travel + 1; pending != 0 && d <= end / travel; d++)
            {
                var point = runner.Route.PositionAt(d, runner.Lateral);
                for (int slot = 0; slot < runner.Releases.Length; slot++)
                {
                    if ((pending & (1 << slot)) == 0) continue;
                    ref var band = ref runner.Releases[slot];
                    if (!OutsideBand(point, band.Center, band.Radius)) continue;
                    band.ExitAt = d * travel;
                    pending &= ~(1 << slot);
                }
            }
        }

        // Use only the committed portion of each step. A late deployment can
        // then decide whether the route left its band without replaying history.
        private void RecordPointExcursions(Runner runner)
        {
            if (runner.Releases == null || runner.LastAdvance == 0) return;
            int travel = Map.TravelTicks, end = runner.ScaledProgress, pending = 0;
            for (int slot = 0; slot < runner.Releases.Length; slot++)
            {
                ref var band = ref runner.Releases[slot];
                if (!band.FromPoint || band.Radius != 0) continue;
                pending |= 1 << slot;
                band.FarthestSquared = Math.Max(band.FarthestSquared, runner.Position.DistanceSquared(band.Center));
            }
            // A formation sample may walk the entire route. Share it across sites.
            for (int d = (end - runner.LastAdvance) / travel + 1; pending != 0 && d <= end / travel; d++)
            {
                var point = runner.Route.PositionAt(d, runner.Lateral);
                for (int slot = 0; slot < runner.Releases.Length; slot++)
                {
                    if ((pending & (1 << slot)) == 0) continue;
                    ref var band = ref runner.Releases[slot];
                    int square = point.DistanceSquared(band.Center);
                    band.FarthestSquared = Math.Max(band.FarthestSquared, square);
                }
            }
        }

        private void MoveRunners()
        {
            if (!spatialRules)
            {
                // Preserve spawn-order arbitration and the exact old point-stop clock.
                foreach (var runner in runners) Move(runner, true);
                return;
            }

            foreach (var runner in runners)
            {
                runner.PreviousPosition = runner.Position;
                runner.LastAdvance = 0;
                if (runner.HeldAt >= 0 || runner.Airborne || runner.Enemy.BlockCost == 0) continue;
                int end = Math.Min(runner.ScaledProgress + runner.Stats.MoveSpeed, FinishProgress(runner));
                FindExits(runner, end);
                AddPointContacts(runner, end);
                AddSpatialContacts(runner, end);
            }
            contacts.Sort();
            foreach (var hit in contacts)
            {
                // An earlier entry may have used capacity or claimed this runner for another site.
                if (!hit.Post.CanBlock(hit.Runner)) continue;
                hit.Runner.ScaledProgress += hit.Advance;
                hit.Runner.Position = hit.Position;
                hit.Runner.LastAdvance = hit.Advance;
                Bind(hit.Post, hit.Runner);
            }
            foreach (var runner in runners)
            {
                if (runner.HeldAt < 0) Move(runner, false);
                RecordPointExcursions(runner);
                // Pass every authored occurrence actually crossed, including a full or empty site.
                if (runner.Stops != null)
                    while (runner.NextStop < runner.Stops.Count &&
                        runner.Stops[runner.NextStop].Distance * Map.TravelTicks <= runner.ScaledProgress)
                        runner.NextStop++;
            }
            contacts.Clear();
        }

        private void AddPointContacts(Runner runner, int end)
        {
            for (int i = runner.NextStop; i < runner.Stops.Count; i++)
            {
                var stop = runner.Stops[i];
                int progress = stop.Distance * Map.TravelTicks;
                if (progress > end) break;
                var post = deployments[stop.Site];
                if (post == null || post.Unit.BlockRange != 0 || !post.CanBlock(runner) ||
                    Suppressed(runner, post, progress)) continue;
                contacts.Add(new Contact(runner, post, runner.Route.PositionAt(stop.Distance, runner.Lateral),
                    (long)(progress - runner.ScaledProgress) * Fraction));
            }
        }

        private void AddSpatialContacts(Runner unit, int end)
        {
            int before = unit.ScaledProgress, travel = Map.TravelTicks;
            int first = before / travel, last = end / travel, eligible = 0;
            foreach (int slot in deploymentOrder)
            {
                var post = deployments[slot];
                if (post.Unit.BlockRange == 0 || !post.CanBlock(unit) || Suppressed(unit, post, end)) continue;
                int radius = post.Unit.BlockRange + unit.Stats.CollisionRadius;
                int square = unit.Position.DistanceSquared(post.Position);
                if (square <= radius * radius && !Suppressed(unit, post, before))
                {
                    contacts.Add(new Contact(unit, post, unit.Position, 0));
                    continue;
                }
                // Conservative bound for segment rounding and both lateral offsets.
                int bound = radius + last - first + RoadNetwork.MaxSteps * 2 + SpawnGroup.Lane * 4 + 4;
                if (square <= bound * bound) eligible |= 1 << slot;
            }

            // Follow every crossed map unit, including turns and the changing formation offset.
            // A fast enemy can enter and leave a disk even if both endpoints are outside it.
            var from = unit.Position;
            int start = before;
            for (int distance = first + 1; eligible != 0 && distance <= last; distance++)
            {
                int finish = distance * travel;
                var to = unit.Route.PositionAt(distance, unit.Lateral);
                for (int slot = 0; slot < deployments.Length; slot++)
                {
                    if ((eligible & (1 << slot)) == 0) continue;
                    var post = deployments[slot];
                    if (Suppressed(unit, post, start)) continue;
                    int radius = post.Unit.BlockRange + unit.Stats.CollisionRadius;
                    int fraction = EntryFraction(from, to, post.Position, radius);
                    if (fraction < 0) continue;
                    eligible &= ~(1 << slot);
                    long advance = (long)(start - before) * Fraction + (long)(finish - start) * fraction;
                    if (advance >= (long)(FinishProgress(unit) - before) * Fraction) continue;
                    int Axis(int a, int b) => a + ((b - a) * fraction + Math.Sign(b - a) * (Fraction / 2)) / Fraction;
                    int x = Axis(from.X, to.X), y = Axis(from.Y, to.Y);
                    // A diagonal entry can round outside even the release band
                    // of a one-unit disk. Keep the integer contact inside it.
                    int dx = x - post.Position.X, dy = y - post.Position.Y;
                    if (dx * dx + dy * dy > radius * radius)
                    {
                        if (Math.Abs(dx) >= Math.Abs(dy)) x -= Math.Sign(dx);
                        else y -= Math.Sign(dy);
                    }
                    var contact = new MapPosition(x, y);
                    contacts.Add(new Contact(unit, post, contact, advance));
                }
                from = to;
                start = finish;
            }
        }

        // First intersection of the closed segment and disk. Nearest-point rejection
        // is exact, including tangency. Bisect only an actual entry on the approaching half.
        internal static int EntryFraction(MapPosition from, MapPosition to, MapPosition center, int radius)
        {
            long x = from.X - center.X, y = from.Y - center.Y;
            long dx = to.X - from.X, dy = to.Y - from.Y;
            long r2 = (long)radius * radius;
            if (x * x + y * y <= r2) return 0;
            long approach = -(x * dx + y * dy);
            if (approach <= 0) return -1;
            long length = dx * dx + dy * dy;
            long cross = x * dy - y * dx;
            if (approach >= length ? to.DistanceSquared(center) > r2 : cross * cross > r2 * length)
                return -1;
            int low = 0, high = (int)((Math.Min(approach, length) * Fraction + length - 1) / length);
            while (low + 1 < high)
            {
                int mid = (low + high) / 2;
                long tx = x * Fraction + dx * mid, ty = y * Fraction + dy * mid;
                if (tx * tx + ty * ty <= r2 * Fraction * Fraction) high = mid;
                else low = mid;
            }
            return high;
        }
    }
}
