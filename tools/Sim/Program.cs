using System;
using System.IO;
using Hxls.Content;
using Hxls.Simulation;
using Newtonsoft.Json;

if (args.Length == 0)
{
    Console.Error.WriteLine("Usage: Sim <stage.json> [--validate | cell ...]");
    return 2;
}
try
{
    var stage = Stage.Parse(File.ReadAllText(args[0]));
    Console.WriteLine($"{stage.Id}  {stage.Width}x{stage.Height}  route={stage.Route.Count}");
    if (args.Length == 2 && args[1] == "--validate") return 0;
    var battle = new Battle(stage);
    for (int i = 1; i < args.Length; i++)
        if (!int.TryParse(args[i], out int cell) || !battle.ToggleTower(cell))
            throw new InvalidDataException($"Invalid deployment: {args[i]}");
    battle.Start();
    while (battle.State == Phase.Running) battle.Step();
    Console.WriteLine($"{battle.State}  tick={battle.Tick}  defeated={battle.Defeated}  health={battle.Health}");
    return battle.State == Phase.Victory ? 0 : 1;
}
catch (Exception e) when (e is IOException || e is InvalidDataException || e is JsonException || e is UnauthorizedAccessException)
{
    Console.Error.WriteLine(e.Message);
    return 2;
}
