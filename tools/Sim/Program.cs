using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Hxls.Content;
using Hxls.Player;
using Hxls.Simulation;
using Hxls.Packs;
using Hxls.Verification;
using Newtonsoft.Json;

static string Token(string value) => new string((value ?? "").Where(c => !char.IsControl(c)).Take(96).ToArray());

if (args.Length == 0)
{
    Console.Error.WriteLine("Usage: Sim <stage.json> [--packs <folder>] [--validate | --preflight | [--trace [--include-inputs]] [--max-steps N] [cell ... | site-id[=unit-id] ...]]");
    return 2;
}
try
{
    int first = 1;
    var catalog = UnitCatalog.BuiltIn;
    if (args.ElementAtOrDefault(first) == "--packs")
    {
        if (args.Length < 3 || string.IsNullOrWhiteSpace(args[2]) || args[2].StartsWith("--", StringComparison.Ordinal))
            throw new InvalidDataException("Expected a packs directory after --packs.");
        var installed = new InstalledPacks(args[2]);
        catalog = installed.Catalog;
        foreach (var issue in installed.Issues)
            Console.Error.WriteLine($"Pack skipped [{issue.Code}] {Token(issue.Label)} {Token(issue.FieldPath)} {issue.Message}");
        first += 2;
    }
    if (args.Length == first + 1 && args[first] == "--preflight") return Preflight(args[0], catalog);
    bool validate = args.Length == first + 1 && args[first] == "--validate";
    bool traceOnly = false, includeInputs = false;
    int? maxSteps = null;
    while (!validate && first < args.Length && args[first].StartsWith("--", StringComparison.Ordinal))
    {
        string option = args[first++];
        if (option == "--trace" && !traceOnly) traceOnly = true;
        else if (option == "--include-inputs" && traceOnly && !includeInputs) includeInputs = true;
        else if (option == "--max-steps" && !maxSteps.HasValue)
        {
            if (first == args.Length || !int.TryParse(args[first++], NumberStyles.None, CultureInfo.InvariantCulture,
                out int limit) || limit < 1)
                throw new InvalidDataException("Expected a positive integer after --max-steps.");
            maxSteps = limit;
        }
        else throw new InvalidDataException($"Invalid or repeated option: {Token(option)}");
    }
    var stage = Stage.Parse(File.ReadAllText(args[0]), catalog);
    var network = stage.Network;
    string layout = network == null ? $"route={stage.Route.Count}" :
        $"routes={network.Routes.Count}  roads={network.Roads.Count}  waves={network.Waves.Count}  " +
        $"units={stage.UnitCount}  sites={string.Join(",", network.Sites.Select(s => s.Id))}";
    if (!traceOnly)
    {
        Console.WriteLine($"{stage.Id}  {stage.Width}x{stage.Height}  {layout}");
        foreach (var pack in stage.RequiredPackages)
            Console.WriteLine($"pack {pack.Id} v{pack.Version} sha256={pack.Sha256}");
        if (validate) return 0;
    }
    var battle = new Battle(stage);
    var trace = traceOnly ? new MoonhookTrace(battle, Console.Out, includeInputs ? Console.WriteLine : null) : null;
    BattleFact lastEvent = default;
    battle.FactCommitted += fact => { if (fact.Kind != BattleFactKind.Income) lastEvent = fact; };
    for (int i = first; i < args.Length; i++)
    {
        bool valid;
        if (network == null) valid = int.TryParse(args[i], out int cell) && battle.ToggleTower(cell);
        else
        {
            var spec = args[i].Split('=');
            int slot = network.Sites.Select(s => s.Id).ToList().IndexOf(spec[0]);
            if (slot < 0 || spec.Length > 2) throw new InvalidDataException($"Unknown deployment: {args[i]}");
            var terrain = network.Sites[slot].Kind;
            var allowed = battle.AllowedDefenders(terrain);
            var unit = spec.Length == 1 ? allowed.FirstOrDefault() : allowed.FirstOrDefault(u => u.Id == spec[1]);
            if (unit == null)
            {
                if (spec.Length == 1) throw new InvalidDataException($"No allowed defender at {spec[0]}");
                if (stage.Catalog.TryGetDefender(spec[1], out var known) && known.Terrain == terrain)
                    throw new InvalidDataException($"Defender not in stage roster: {args[i]}");
                throw new InvalidDataException($"Unknown defender or wrong terrain: {args[i]}");
            }
            valid = battle.UnitAt(slot) == null && battle.Deploy(slot, unit);
            if (valid && !traceOnly) Console.WriteLine($"  {spec[0]} = {unit.Id}");
        }
        if (!valid) throw new InvalidDataException($"Invalid deployment: {args[i]}");
    }
    battle.Start();
    trace?.Frame();
    int budget = maxSteps ?? 1_000_000;
    while (battle.State == Phase.Running)
    {
        // Check a committed boundary. An outcome on the last allowed step still wins.
        if (battle.Tick >= budget) return Incomplete(battle, lastEvent, "max-steps", budget);
        // The text runner has no interactive HUD. Consume authored notices
        // explicitly at the same boundary, including pre-battle deployment.
        while (battle.PendingTrigger is TriggerNotice notice)
        {
            var result = battle.Actions.ConfirmTrigger(notice);
            trace?.Input(result);
            if (!result.Accepted)
                throw new InvalidDataException("Cannot acknowledge a stage trigger.");
            if (!traceOnly) Console.WriteLine($"trigger={notice.Rule.Id} tick={notice.Fact.Tick}");
        }
        int before = battle.Tick;
        battle.Step();
        if (battle.Tick == before && battle.State == Phase.Running)
            return Incomplete(battle, lastEvent, battle.IsPaused ? "paused" : "no-progress", budget);
        trace?.Frame();
    }
    if (!traceOnly && network != null) Console.WriteLine($"wave={battle.WaveIndex + 1}  spawned={battle.Spawned}  blocked={battle.Blocks}");
    if (!traceOnly) Console.WriteLine($"{battle.State}  tick={battle.Tick}  defeated={battle.Defeated}  health={battle.Health}");
    return battle.State == Phase.Victory ? 0 : 1;
}
catch (Exception e) when (e is IOException || e is InvalidDataException || e is JsonException || e is UnauthorizedAccessException)
{
    if (e.Data[typeof(DraftProblem)] is DraftProblem p && p.ExpectedPackVersion > 0)
        Console.Error.WriteLine(Describe(p));
    else Console.Error.WriteLine(e.Message);
    return 2;
}

static string Describe(DraftProblem p)
{
    string issue = p.Code + (string.IsNullOrEmpty(p.FieldPath) ? "" : $" at {Token(p.FieldPath)}");
    return p.ExpectedPackVersion > 0
        ? $"{issue}: {Token(p.ReferenceId)} v{p.ExpectedPackVersion}. Restore the exact pack and retry." : issue;
}

static int Preflight(string path, UnitCatalog catalog)
{
    string text;
    try { text = DraftText.Read(path); }
    catch (Exception e) when (e is IOException || e is InvalidDataException || e is UnauthorizedAccessException ||
                              e is DecoderFallbackException)
    {
        string reason = e is DecoderFallbackException ? "Draft must use UTF-8." : e.Message;
        Console.Error.WriteLine($"readable=no editable=no playable=no {reason}");
        return 2;
    }
    if (!StageDraft.TryParse(text, catalog, out var draft, out int version, out var problem))
    {
        Console.Error.WriteLine($"readable=yes editable=no playable=no {Describe(problem)}");
        return 2;
    }
    // Studio can import and edit an unfinished map. Only --validate requires a complete Stage.
    var issue = DraftDiagnostics.Inspect(draft).FirstOrDefault();
    string status = issue == null ? "yes" : "no " + Describe(issue);
    Console.WriteLine($"{draft.Id} v{version} readable=yes editable=yes playable={status}");
    return 0;
}

static int Incomplete(Battle battle, BattleFact last, string reason, int budget)
{
    // The trace on stdout remains a prefix of a normal run.
    Console.Error.WriteLine($"Incomplete reason={reason} tick={battle.Tick} maxSteps={budget} " +
        $"wave={battle.WaveIndex + 1} remaining={battle.Runners.Count} unspawned={battle.Map.UnitCount - battle.Spawned} " +
        $"lastNonIncome={last.Kind}@{last.Tick} source={last.SourceId} target={last.TargetId}");
    Console.Error.WriteLine($"paused={battle.IsPaused} player={battle.PlayerPaused} tutorial={battle.Tutorial?.PausesClock == true} " +
        $"trigger={battle.TriggerPaused} pending={battle.PendingTriggerCount} next={battle.PendingTrigger?.Rule.Id}");
    static string Actor(Combatant actor) =>
        $"instance={actor.InstanceId} hp={actor.Life} position={actor.Position.X},{actor.Position.Y} " +
        $"attack={actor.Attack} target={actor.TargetInstanceId} ready={actor.ReadyTick} impact={actor.ImpactTick}";
    foreach (int slot in battle.DeploymentOrder)
    {
        var post = battle.DeploymentAt(slot);
        string site = battle.Map.Network?.Sites[slot].Id ?? slot.ToString(CultureInfo.InvariantCulture);
        string held = post.Occupant is Runner runner
            ? FormattableString.Invariant($"holds={runner.InstanceId} distance={Math.Sqrt(post.Position.DistanceSquared(runner.Position)):0.###}")
            : "holds=none";
        if (post.Unit.BlockCapacity > 1 || post.Unit.BlockRange > 0)
            held += $" used={post.BlockUsed}/{post.Unit.BlockCapacity} occupants=" +
                string.Join(",", post.Occupants.Select(r => $"{r.InstanceId}:{r.Enemy.BlockCost}"));
        if (post.AimPoint is MapPosition aim)
            held += $" aim={aim.X},{aim.Y} radius={post.Unit.AreaRadius}";
        Console.Error.WriteLine($"site={site} {post.Unit.Id} {Actor(post)} {held}");
    }
    foreach (var runner in battle.Runners)
        Console.Error.WriteLine($"runner={runner.Id} {runner.EnemyId} {Actor(runner)} heldSlot={runner.HeldAt} advance={runner.LastAdvance}");
    return 3;
}
