using System;
using Hxls.Content;

namespace Hxls.Simulation
{
    public enum TutorialStep
    {
        Briefing, Intel, Start, PlaceBeacon, WaitForFunds, PlaceGuard,
        WaitForBlock, ExplainBlock, Observe, InspectGuard, Summary, Completed, Recovery
    }

    public enum TutorialFailure { None, CannotDeploy, TargetLost, EarlyVictory, Defeat }

    public sealed partial class Battle
    {
        private TutorialStatus tutorial;
        public TutorialStatus Tutorial => tutorial;

        public static Battle CreateTutorial(Stage map)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            var plan = map.Tutorial ?? throw new ArgumentException("Map has no tutorial.", nameof(map));
            return CreateTutorial(map, plan.PlatformSiteId, plan.GroundSiteId, plan);
        }

        public static Battle CreateTutorial(Stage map, string platformSiteId, string groundSiteId) =>
            CreateTutorial(map, platformSiteId, groundSiteId, null);

        private static Battle CreateTutorial(Stage map, string platformSiteId, string groundSiteId, TutorialPlan plan)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (map.Network == null || !map.Rules.Allows(Roster.Beacon.Id) || !map.Rules.Allows(Roster.Guard.Id))
                throw new ArgumentException("Tutorial requires a road network with beacon and guard.", nameof(map));

            int Resolve(string id, SiteKind kind, string parameter)
            {
                var sites = map.Network.Sites;
                for (int i = 0; i < sites.Count; i++)
                    if (sites[i].Kind == kind && string.Equals(sites[i].Id, id, StringComparison.Ordinal))
                        return i;
                throw new ArgumentException($"Expected a {kind} site on this map.", parameter);
            }

            int platform = Resolve(platformSiteId, SiteKind.Platform, nameof(platformSiteId));
            int ground = Resolve(groundSiteId, SiteKind.Ground, nameof(groundSiteId));
            var battle = new Battle(map, requireOpeningIntel: true);
            battle.tutorial = new TutorialStatus(battle, platform, ground, plan);
            return battle;
        }
    }

    public sealed class TutorialGuardInfo
    {
        public string SiteId { get; }
        public string DefenderId { get; }
        public long InstanceId { get; }
        public int Life { get; }
        public int Occupied { get; }
        public int Capacity { get; }
        public int RunningRefund { get; }

        internal TutorialGuardInfo(string siteId, Deployment guard)
        {
            SiteId = siteId;
            DefenderId = guard.Unit.Id;
            InstanceId = guard.InstanceId;
            Life = guard.Life;
            Occupied = guard.BlockUsed;
            Capacity = guard.Unit.BlockCapacity;
            RunningRefund = guard.Receipt.RunningRefund;
        }
    }

    // One live view per run. Only explicit commands and completed simulation boundaries write it.
    public sealed class TutorialStatus
    {
        private readonly Battle battle;
        private readonly int platform, ground;
        private TutorialStep step = TutorialStep.Briefing;
        private TutorialFailure failure;
        private long? beaconInstanceId, guardInstanceId;

        public TutorialPlan Plan { get; }
        public TutorialStep Step => step;
        public TutorialFailure Failure => failure;
        public bool PausesClock => battle.State == Phase.Running &&
            (Step == TutorialStep.PlaceBeacon || Step == TutorialStep.PlaceGuard ||
             Step == TutorialStep.ExplainBlock || Step == TutorialStep.Recovery);
        public bool ResultReleased => Step == TutorialStep.Completed;
        public string PlatformSiteId => battle.Map.Network.Sites[platform].Id;
        public string GroundSiteId => battle.Map.Network.Sites[ground].Id;
        public long? BeaconInstanceId => beaconInstanceId;
        public long? GuardInstanceId => guardInstanceId;
        public TutorialGuardInfo Guard => BoundGuard is Deployment guard
            ? new TutorialGuardInfo(GroundSiteId, guard) : null;

        private Deployment BoundGuard
        {
            get
            {
                var current = battle.DeploymentAt(ground);
                return current != null && current.InstanceId == GuardInstanceId &&
                    current.Unit == Roster.Guard && current.Life > 0 ? current : null;
            }
        }

        internal TutorialStatus(Battle battle, int platform, int ground, TutorialPlan plan)
        {
            Plan = plan;
            this.battle = battle;
            this.platform = platform;
            this.ground = ground;
        }

        internal TutorialStatus NewRun() => new TutorialStatus(battle, platform, ground, Plan);

        internal bool Advance(TutorialStep expected)
        {
            if (Step != expected) return false;
            switch (expected)
            {
                case TutorialStep.Briefing: step = TutorialStep.Intel; break;
                case TutorialStep.ExplainBlock: step = TutorialStep.Observe; break;
                case TutorialStep.Summary: step = TutorialStep.Completed; break;
                default: return false;
            }
            return true;
        }

        internal void ViewedIntel()
        {
            if (Step == TutorialStep.Intel) step = TutorialStep.Start;
        }

        internal void Started() => CheckPurchase(platform, Roster.Beacon);

        private void CheckPurchase(int slot, Defender unit)
        {
            var quote = battle.QuoteBeforeTutorial(slot, unit, withdraw: false, grid: false);
            if (battle.DeploymentAt(slot) != null) Recover(TutorialFailure.CannotDeploy);
            else if (quote.Allowed)
                step = unit == Roster.Beacon ? TutorialStep.PlaceBeacon : TutorialStep.PlaceGuard;
            else if (unit == Roster.Guard && quote.Issue == TradeIssue.InsufficientFunds)
                step = TutorialStep.WaitForFunds;
            else Recover(TutorialFailure.CannotDeploy);
        }

        internal bool AllowsPurchase(int slot, Defender unit) =>
            (Step == TutorialStep.PlaceBeacon && slot == platform && unit == Roster.Beacon) ||
            (Step == TutorialStep.PlaceGuard && slot == ground && unit == Roster.Guard);

        internal void Placed(Deployment placed)
        {
            if (!AllowsPurchase(placed.Slot, placed.Unit)) return;
            if (Step == TutorialStep.PlaceBeacon)
            {
                beaconInstanceId = placed.InstanceId;
                CheckPurchase(ground, Roster.Guard);
            }
            else
            {
                guardInstanceId = placed.InstanceId;
                step = TutorialStep.WaitForBlock;
            }
        }

        internal void AfterStep()
        {
            // Final state takes precedence over income and contact in the same step.
            var guard = BoundGuard;
            if (battle.State == Phase.Defeat) Recover(TutorialFailure.Defeat);
            else if (GuardInstanceId.HasValue && guard == null) Recover(TutorialFailure.TargetLost);
            else if (battle.State == Phase.Victory)
            {
                if (Step == TutorialStep.Observe) step = TutorialStep.InspectGuard;
                else Recover(TutorialFailure.EarlyVictory);
            }
            else if (Step == TutorialStep.WaitForFunds) CheckPurchase(ground, Roster.Guard);
            else if (Step == TutorialStep.WaitForBlock && guard?.Occupant != null)
                step = TutorialStep.ExplainBlock;
        }

        internal Deployment Inspect(int slot, long expectedInstanceId)
        {
            var guard = BoundGuard;
            if (Step != TutorialStep.InspectGuard || slot != ground || guard == null ||
                guard.InstanceId != expectedInstanceId) return null;
            step = TutorialStep.Summary;
            return guard;
        }

        private void Recover(TutorialFailure reason)
        {
            failure = reason;
            step = TutorialStep.Recovery;
        }
    }
}
