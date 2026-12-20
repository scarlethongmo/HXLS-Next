using System;
using System.IO;
using System.Linq;
using Hxls.Content;
using Hxls.Simulation;
using Newtonsoft.Json;

if (args.Length == 0)
{
    Console.Error.WriteLine("Usage: Sim <stage.json> [--validate | cell ... | site-id[=unit-id] ...]");
    return 2;
}
try
{
    var stage = Stage.Parse(File.ReadAllText(args[0]));
    var network = stage.Network;
    string layout = network == null ? $"route={stage.Route.Count}" :
        $"routes={network.Routes.Count}  roads={network.Roads.Count}  waves={network.Waves.Count}  " +
        $"units={stage.UnitCount}  sites={string.Join(",", network.Sites.Select(s => s.Id))}";
    Console.WriteLine($"{stage.Id}  {stage.Width}x{stage.Height}  {layout}");
    if (args.Length == 2 && args[1] == "--validate") return 0;
    var battle = new Battle(stage);
    for (int i = 1; i < args.Length; i++)
    {
        bool valid;
        if (network == null) valid = int.TryParse(args[i], out int cell) && battle.ToggleTower(cell);
        else
        {
            var spec = args[i].Split('=');
            int slot = network.Sites.Select(s => s.Id).ToList().IndexOf(spec[0]);
            if (slot < 0 || spec.Length > 2) throw new InvalidDataException($"Unknown deployment: {args[i]}");
            var terrain = network.Sites[slot].Kind;
            var unit = spec.Length == 1 ? battle.AllowedDefenders(terrain).FirstOrDefault()
                : Roster.For(terrain).FirstOrDefault(u => u.Id == spec[1]);
            if (unit == null)
                throw new InvalidDataException(spec.Length == 1 ? $"No allowed defender at {spec[0]}"
                    : $"Unknown defender or wrong terrain: {args[i]}");
            if (battle.QuoteDeploy(slot, unit).Placement == PlacementIssue.NotInRoster)
                throw new InvalidDataException($"Defender not in stage roster: {args[i]}");
            valid = battle.UnitAt(slot) == null && battle.Deploy(slot, unit);
            if (valid) Console.WriteLine($"  {spec[0]} = {unit.Id}");
        }
        if (!valid) throw new InvalidDataException($"Invalid deployment: {args[i]}");
    }
    battle.Start();
    while (battle.State == Phase.Running)
    {
        // The text runner has no interactive HUD. Consume authored notices
        // explicitly at the same boundary, including pre-battle deployment.
        while (battle.PendingTrigger is TriggerNotice notice)
        {
            if (!battle.Actions.ConfirmTrigger(notice).Accepted)
                throw new InvalidDataException("Cannot acknowledge a stage trigger.");
            Console.WriteLine($"trigger={notice.Rule.Id} tick={notice.Fact.Tick}");
        }
        battle.Step();
    }
    if (network != null) Console.WriteLine($"wave={battle.WaveIndex + 1}  spawned={battle.Spawned}  blocked={battle.Blocks}");
    Console.WriteLine($"{battle.State}  tick={battle.Tick}  defeated={battle.Defeated}  health={battle.Health}");
    return battle.State == Phase.Victory ? 0 : 1;
}
catch (Exception e) when (e is IOException || e is InvalidDataException || e is JsonException || e is UnauthorizedAccessException)
{
    Console.Error.WriteLine(e.Message);
    return 2;
}
