using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Hxls.Content;

[assembly: InternalsVisibleTo("Core.Tests")]
[assembly: InternalsVisibleTo("Hxls.EditMode.Tests")]

namespace Hxls.Simulation
{
    public enum PlacementIssue
    {
        None, Busy, WrongMap, Outside, OnPath, TowerLimit, WrongTerrain, Empty, Unlisted, NotInRoster, TutorialLocked
    }
    public enum DeploymentChange { Placed, Replaced, Withdrawn, Destroyed, Reset }

    // Trade is present only after the placement checks pass. No quote is an execution token.
    public readonly struct DeploymentQuote
    {
        public readonly PlacementIssue Placement;
        public readonly TradeQuote? Trade;
        public TradeIssue? Issue => Trade?.Issue;
        public bool Allowed => Placement == PlacementIssue.None && Issue == TradeIssue.None;

        internal DeploymentQuote(PlacementIssue placement) { Placement = placement; Trade = null; }
        internal DeploymentQuote(TradeQuote trade) { Placement = PlacementIssue.None; Trade = trade; }
    }

    public sealed partial class Battle
    {
        private readonly BattleEconomy economy;
        private readonly IReadOnlyList<Defender> ground, platforms;
        private readonly List<int> deploymentOrder = new List<int>();
        private readonly Deployment[] deployments;

        // Historical combat tests can supply fixed stats for a known roster id.
        // They still buy the canonical unit via the public API at the full real price.
        private readonly Dictionary<string, Defender> variants;
        internal Battle(Stage map, params Defender[] definitions) : this(map)
        {
            variants = new Dictionary<string, Defender>();
            foreach (var unit in definitions)
            {
                if (!Roster.For(unit.Terrain).Any(d => d.Id == unit.Id && d.Role == unit.Role))
                    throw new ArgumentException("Expected a matching roster id and role", nameof(definitions));
                variants.Add(unit.Id, unit);
            }
        }

        private IReadOnlyList<Defender> FilterRoster(SiteKind terrain)
        {
            var builtIns = Roster.For(terrain);
            if (Map.Rules.IsDefault) return builtIns;
            // Tutorials and historical fixtures rely on the shared built-in objects.
            return Map.Catalog.Defenders.Where(d => d.Terrain == terrain && Map.Rules.Allows(d.Id))
                .Select(d => builtIns.FirstOrDefault(u => u.Definition == d) ?? new Defender(d))
                .ToList().AsReadOnly();
        }

        public IReadOnlyList<Defender> AllowedDefenders(SiteKind terrain) =>
            terrain == SiteKind.Ground ? ground : platforms;

        public int Balance => economy.Balance;
        public long NextIncomeTick => economy.NextIncomeTick;
        // Grid cell numbers in v1, site indices on a road network.
        public IReadOnlyList<int> DeploymentOrder { get; }
        public IReadOnlyList<int> Towers => DeploymentOrder;
        public Deployment DeploymentAt(int slot) =>
            slot >= 0 && slot < deployments.Length ? deployments[slot] : null;
        public Defender UnitAt(int slot) => DeploymentAt(slot)?.Unit;

        // Previous, current. A reset invalidates all slots with one (null, null) notice.
        public event Action<DeploymentChange, Deployment, Deployment> DeploymentChanged;

        public DeploymentQuote QuoteDeploy(int site, Defender unit) => Quote(site, unit, false, false);
        public DeploymentQuote QuoteWithdraw(int site) => Quote(site, null, true, false);
        public DeploymentQuote QuoteToggleTower(int cell) => Quote(cell, Roster.Beacon, DeploymentAt(cell) != null, true);

        public bool Deploy(int site, Defender unit) => ExecuteRoadTrade(site, unit, false, out _).HasValue;
        public bool Withdraw(int site) => ExecuteRoadTrade(site, null, true, out _).HasValue;
        public bool ToggleTower(int cell) =>
            Execute(cell, DeploymentAt(cell) == null ? Roster.Beacon : null, QuoteToggleTower(cell)).HasValue;

        internal DeploymentChange? ExecuteRoadTrade(int slot, Defender unit, bool withdraw, out DeploymentQuote quote)
        {
            quote = withdraw ? QuoteWithdraw(slot) : QuoteDeploy(slot, unit);
            return Execute(slot, withdraw ? null : unit, quote);
        }

        private DeploymentQuote Quote(int slot, Defender unit, bool withdraw, bool grid)
        {
            if (busy) return new DeploymentQuote(PlacementIssue.Busy);
            var quote = QuoteBeforeTutorial(slot, unit, withdraw, grid);
            if (quote.Allowed && Tutorial != null &&
                (withdraw || deployments[slot] != null || !Tutorial.AllowsPurchase(slot, unit)))
                return new DeploymentQuote(PlacementIssue.TutorialLocked);
            return quote;
        }

        // Also used at committed boundaries, while external commands are still blocked.
        internal DeploymentQuote QuoteBeforeTutorial(int slot, Defender unit, bool withdraw, bool grid)
        {
            if (grid != (Map.Network == null)) return new DeploymentQuote(PlacementIssue.WrongMap);
            if (slot < 0 || slot >= deployments.Length) return new DeploymentQuote(PlacementIssue.Outside);
            var current = deployments[slot];
            if (grid)
            {
                if (Map.Route.Contains(slot)) return new DeploymentQuote(PlacementIssue.OnPath);
                if (!withdraw && deploymentOrder.Count >= TowerLimit)
                    return new DeploymentQuote(PlacementIssue.TowerLimit);
            }
            else if (!withdraw && unit != null && unit.Terrain != Map.Network.Sites[slot].Kind)
                return new DeploymentQuote(PlacementIssue.WrongTerrain);

            if (withdraw)
                return current == null ? new DeploymentQuote(PlacementIssue.Empty) :
                    new DeploymentQuote(economy.QuoteWithdraw(current.Receipt));

            // Only offer the exact objects in this battle's lists. A real definition
            // excluded by the map is distinct from a forgery or a different snapshot.
            if (unit != null && Map.Catalog.TryGetDefender(unit.Id, out var definition) &&
                !AllowedDefenders(unit.Terrain).Contains(unit))
            {
                bool excluded = unit.Definition == definition && !Map.Rules.Allows(unit.Id);
                return new DeploymentQuote(excluded ? PlacementIssue.NotInRoster : PlacementIssue.Unlisted);
            }
            return new DeploymentQuote(economy.QuoteDeploy(unit?.Id, current?.Receipt));
        }

        // Calls between steps commit synchronously in call order, including during pause.
        // Observer callbacks may inspect the battle but cannot interrupt a step or another trade.
        private DeploymentChange? Execute(int slot, Defender unit, DeploymentQuote quote)
        {
            if (!quote.Allowed) return null;
            busy = true;
            try
            {
                var old = deployments[slot];
                if (economy.Commit(quote.Trade.Value, receipt => Install(slot, unit, receipt)) != TradeIssue.None)
                    return null;
                var change = old == null ? DeploymentChange.Placed :
                    unit == null ? DeploymentChange.Withdrawn : DeploymentChange.Replaced;
                if (change == DeploymentChange.Placed) Tutorial?.Placed(deployments[slot]);
                if (change == DeploymentChange.Withdrawn) RecordFact(BattleFactKind.Withdrawn, Tick, old);
                else RecordFact(BattleFactKind.Deployed, Tick, deployments[slot]);
                PublishFacts(change, old, deployments[slot]);
                return change;
            }
            finally { EndOperation(); }
        }

        private bool Install(int slot, Defender unit, DefenderReceipt receipt)
        {
            var old = deployments[slot];
            if (unit != null && variants != null && variants.TryGetValue(unit.Id, out var variant))
                unit = variant;
            if (receipt?.DefenderId != unit?.Id || old?.Unit == unit) return false;

            if (old != null)
            {
                Release(old);
                if (old.Target != null) old.EndAttack();
                foreach (var runner in runners)
                    if (runner.Target == old) runner.EndAttack();
            }
            if (unit == null) deploymentOrder.Remove(slot);
            else if (old == null) deploymentOrder.Add(slot); // Replacements keep their turn.
            deployments[slot] = unit == null ? null : new Deployment(++lastInstance, slot,
                Map.Network?.SitePosition(slot) ?? CellCenter(slot), unit, receipt);
            return true;
        }

        private void RemoveDestroyed(Deployment dead)
        {
            if (!economy.Forfeit(dead.Receipt))
                throw new InvalidOperationException("Missing defender receipt");
            Install(dead.Slot, null, null);
            RecordFact(BattleFactKind.Destroyed, Tick + 1, dead);
            DeploymentChanged?.Invoke(DeploymentChange.Destroyed, dead, null);
        }
    }
}
