using System;
using System.IO;
using System.Linq;
using Hxls.Content;
using Hxls.Simulation;
using Hxls.Packs;
using Hxls.Verification;
using Newtonsoft.Json;

static string Token(string value) => new string((value ?? "").Where(c => !char.IsControl(c)).Take(96).ToArray());

if (args.Length == 0)
{
    Console.Error.WriteLine("Usage: Sim <stage.json> [--packs <folder>] [--validate | [--trace] cell ... | [--trace] site-id[=unit-id] ...]");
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
    bool traceOnly = args.ElementAtOrDefault(first) == "--trace";
    if (traceOnly) first++;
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
        if (args.Length == first + 1 && args[first] == "--validate") return 0;
    }
    var battle = new Battle(stage);
    var trace = traceOnly ? new MoonhookTrace(battle, Console.Out) : null;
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
    while (battle.State == Phase.Running)
    {
        // The text runner has no interactive HUD. Consume authored notices
        // explicitly at the same boundary, including pre-battle deployment.
        while (battle.PendingTrigger is TriggerNotice notice)
        {
            if (!battle.Actions.ConfirmTrigger(notice).Accepted)
                throw new InvalidDataException("Cannot acknowledge a stage trigger.");
            if (!traceOnly) Console.WriteLine($"trigger={notice.Rule.Id} tick={notice.Fact.Tick}");
        }
        battle.Step();
        trace?.Frame();
    }
    if (!traceOnly && network != null) Console.WriteLine($"wave={battle.WaveIndex + 1}  spawned={battle.Spawned}  blocked={battle.Blocks}");
    if (!traceOnly) Console.WriteLine($"{battle.State}  tick={battle.Tick}  defeated={battle.Defeated}  health={battle.Health}");
    return battle.State == Phase.Victory ? 0 : 1;
}
catch (Exception e) when (e is IOException || e is InvalidDataException || e is JsonException || e is UnauthorizedAccessException)
{
    if (e.Data[typeof(DraftProblem)] is DraftProblem p && p.ExpectedPackVersion > 0)
        Console.Error.WriteLine($"{p.Code} at {p.FieldPath}: {p.ReferenceId} v{p.ExpectedPackVersion}. Restore the exact pack and retry.");
    else Console.Error.WriteLine(e.Message);
    return 2;
}
