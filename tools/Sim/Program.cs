using System;
using System.IO;
using System.Linq;
using Hxls.Content;
using Hxls.Simulation;
using Newtonsoft.Json;

if (args.Length == 0)
{
    Console.Error.WriteLine("Usage: Sim <stage.json> [--validate | cell ... | site-id ...]");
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
        bool valid = network == null
            ? int.TryParse(args[i], out int cell) && battle.ToggleTower(cell)
            : battle.ToggleSite(network.Sites.Select(s => s.Id).ToList().IndexOf(args[i]));
        if (!valid) throw new InvalidDataException($"Invalid deployment: {args[i]}");
    }
    battle.Start();
    while (battle.State == Phase.Running) battle.Step();
    if (network != null) Console.WriteLine($"wave={battle.WaveIndex + 1}  spawned={battle.Spawned}  blocked={battle.Blocks}");
    Console.WriteLine($"{battle.State}  tick={battle.Tick}  defeated={battle.Defeated}  health={battle.Health}");
    return battle.State == Phase.Victory ? 0 : 1;
}
catch (Exception e) when (e is IOException || e is InvalidDataException || e is JsonException || e is UnauthorizedAccessException)
{
    Console.Error.WriteLine(e.Message);
    return 2;
}
