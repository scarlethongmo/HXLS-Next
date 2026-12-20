using Hxls.Content;

namespace Hxls.Simulation
{
    public enum PlayerActionKind
    {
        ViewIntel, ConfirmStart, SelectSite, CancelSelection, Deploy, Withdraw, AdvanceTutorial, InspectGuard,
        ConfirmTrigger
    }
    public enum PlayerActionIssue
    {
        None, StaleRun, Busy, WrongMap, WrongPhase, StaleWave, UnknownEntrance,
        NoGroups, IntelRequired, InvalidSite, TradeRejected, CommitFailed, TutorialLocked, WrongTarget
    }

    public sealed class PlayerActionResult
    {
        public PlayerActions Source { get; }
        public PlayerActionKind Kind { get; }
        public PlayerActionIssue Issue { get; }
        public bool Accepted => Issue == PlayerActionIssue.None;
        public int WaveIndex { get; }
        public WaveIntel Intel { get; }
        public string SiteId { get; }
        public string DefenderId { get; }
        public long? InstanceId { get; }
        public DeploymentChange? Change { get; }
        public DeploymentQuote? Quote { get; }
        // The requested occurrence survives a successful dequeue and a rejected stale click.
        public TriggerNotice ExpectedTrigger { get; }

        internal PlayerActionResult(PlayerActions source, PlayerActionKind kind, PlayerActionIssue issue,
            WaveIntel intel = null, string siteId = null, Deployment deployment = null,
            DeploymentChange? change = null, DeploymentQuote? quote = null, TriggerNotice expectedTrigger = null)
        {
            Source = source;
            Kind = kind;
            Issue = issue;
            WaveIndex = source.CurrentWave;
            Intel = intel;
            SiteId = siteId;
            DefenderId = deployment?.Unit.Id;
            InstanceId = deployment?.InstanceId;
            Change = change;
            Quote = quote;
            ExpectedTrigger = expectedTrigger;
        }
    }

    // Run identity and the opening view belong here. Selection and filters belong to the caller.
    public sealed class PlayerActions
    {
        private readonly Battle battle;
        public bool RequiresOpeningIntel { get; }
        public bool OpeningIntelViewed { get; private set; }

        internal PlayerActions(Battle battle, bool requireOpeningIntel)
        {
            this.battle = battle;
            RequiresOpeningIntel = requireOpeningIntel;
        }

        private RoadNetwork Network => battle.Map.Network;
        internal int CurrentWave => battle.Actions == this && Network != null ? battle.WaveIndex : -1;

        private PlayerActionIssue CheckInteraction()
        {
            var issue = battle.CheckAction(this);
            if (issue != PlayerActionIssue.None) return issue;
            return battle.State == Phase.Planning || battle.State == Phase.Running
                ? PlayerActionIssue.None : PlayerActionIssue.WrongPhase;
        }

        public WaveIntel QueryIntel(string entranceId = null) =>
            CheckInteraction() == PlayerActionIssue.None
                ? WaveIntel.Query(Network, battle.WaveIndex, entranceId) : null;

        public PlayerActionResult ViewIntel(int waveIndex, string entranceId = null)
        {
            const PlayerActionKind kind = PlayerActionKind.ViewIntel;
            var issue = CheckInteraction();
            if (issue != PlayerActionIssue.None) return new PlayerActionResult(this, kind, issue);
            if (waveIndex != battle.WaveIndex)
                return new PlayerActionResult(this, kind, PlayerActionIssue.StaleWave);

            var intel = WaveIntel.Query(Network, waveIndex, entranceId);
            if (intel == null) issue = PlayerActionIssue.UnknownEntrance;
            else if (intel.Groups.Count == 0) issue = PlayerActionIssue.NoGroups;
            else if (battle.Tutorial?.Step == TutorialStep.Briefing)
                return new PlayerActionResult(this, kind, PlayerActionIssue.TutorialLocked);
            else if (battle.State == Phase.Planning)
            {
                OpeningIntelViewed = true;
                battle.Tutorial?.ViewedIntel();
            }
            return new PlayerActionResult(this, kind, issue, intel);
        }

        public PlayerActionResult ConfirmTrigger(TriggerNotice expected) =>
            new PlayerActionResult(this, PlayerActionKind.ConfirmTrigger, battle.ConfirmTrigger(this, expected),
                expectedTrigger: expected);

        public PlayerActionResult AdvanceTutorial(TutorialStep expected)
        {
            var issue = battle.CheckAction(this, requiresNetwork: false);
            if (issue == PlayerActionIssue.None && battle.Tutorial?.Advance(expected) != true)
                issue = PlayerActionIssue.TutorialLocked;
            return new PlayerActionResult(this, PlayerActionKind.AdvanceTutorial, issue);
        }

        public PlayerActionResult InspectGuard(int slot, long expectedInstanceId)
        {
            const PlayerActionKind kind = PlayerActionKind.InspectGuard;
            var issue = battle.CheckAction(this, requiresNetwork: false);
            if (issue != PlayerActionIssue.None) return new PlayerActionResult(this, kind, issue);
            if (battle.Tutorial?.Step != TutorialStep.InspectGuard)
                return new PlayerActionResult(this, kind, PlayerActionIssue.TutorialLocked);
            if (slot < 0 || slot >= Network.Sites.Count)
                return new PlayerActionResult(this, kind, PlayerActionIssue.InvalidSite);

            var guard = battle.Tutorial.Inspect(slot, expectedInstanceId);
            if (guard == null) return new PlayerActionResult(this, kind, PlayerActionIssue.WrongTarget);
            return new PlayerActionResult(this, kind, PlayerActionIssue.None,
                siteId: Network.Sites[slot].Id, deployment: guard);
        }

        public PlayerActionResult ConfirmStart() =>
            new PlayerActionResult(this, PlayerActionKind.ConfirmStart, battle.TryStart(this));

        public PlayerActionResult SelectSite(int slot) => Site(PlayerActionKind.SelectSite, slot);
        public PlayerActionResult CancelSelection(int slot) => Site(PlayerActionKind.CancelSelection, slot);

        private PlayerActionResult Site(PlayerActionKind kind, int slot)
        {
            var issue = CheckInteraction();
            if (issue != PlayerActionIssue.None) return new PlayerActionResult(this, kind, issue);
            if (slot < 0 || slot >= Network.Sites.Count)
                return new PlayerActionResult(this, kind, PlayerActionIssue.InvalidSite);
            return new PlayerActionResult(this, kind, PlayerActionIssue.None, siteId: Network.Sites[slot].Id,
                deployment: kind == PlayerActionKind.SelectSite ? battle.DeploymentAt(slot) : null);
        }

        public PlayerActionResult Deploy(int slot, Defender unit) =>
            Trade(PlayerActionKind.Deploy, slot, unit);

        public PlayerActionResult Withdraw(int slot) =>
            Trade(PlayerActionKind.Withdraw, slot, null);

        private PlayerActionResult Trade(PlayerActionKind kind, int slot, Defender unit)
        {
            // Terminal and placement rejections must retain the original quote's precedence.
            var issue = battle.CheckAction(this);
            if (issue != PlayerActionIssue.None) return new PlayerActionResult(this, kind, issue);
            bool withdraw = kind == PlayerActionKind.Withdraw;
            var previous = battle.DeploymentAt(slot);
            var change = battle.ExecuteRoadTrade(slot, unit, withdraw, out var quote);
            if (!change.HasValue)
                return new PlayerActionResult(this, kind,
                    quote.Allowed ? PlayerActionIssue.CommitFailed : PlayerActionIssue.TradeRejected, quote: quote);

            return new PlayerActionResult(this, kind, PlayerActionIssue.None, siteId: Network.Sites[slot].Id,
                deployment: withdraw ? previous : battle.DeploymentAt(slot), change: change, quote: quote);
        }
    }
}
