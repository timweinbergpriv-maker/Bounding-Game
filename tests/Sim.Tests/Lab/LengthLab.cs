using System.Collections.Concurrent;
using Bounding.Sim;
using Xunit.Abstractions;

namespace Bounding.Tests.Lab;

/// <summary>
/// How long an operation between two computers takes and what decides it. Checks nothing, only runs when asked for:
/// <c>BOUNDING_LAB=1 dotnet test tests/Sim.Tests -c Release --filter Lab.LengthLab --logger "console;verbosity=detailed"</c>.
/// </summary>
public class LengthLab(ITestOutputHelper output)
{
    private const int LongestMinutes = 120;

    [Fact]
    public void How_long_an_operation_takes()
    {
        if (Environment.GetEnvironmentVariable("BOUNDING_LAB") is null) return;
        var seeds = int.Parse(Environment.GetEnvironmentVariable("BOUNDING_SEEDS") ?? "2");
        (BotLevel? Own, BotLevel Enemy)[] pairs = [(BotLevel.Normal, BotLevel.Easy), (BotLevel.Normal, BotLevel.Normal), (null, BotLevel.Easy)];
        string[] maps = [DefenceLab.Maps[0], DefenceLab.Maps[1], DefenceLab.Maps[3]];
        var lines = new ConcurrentDictionary<(int, int, int), string>();
        Parallel.ForEach(
            from map in Enumerable.Range(0, maps.Length) from pair in Enumerable.Range(0, pairs.Length) from seed in Enumerable.Range(1, seeds) select (map, pair, seed), game =>
        {
            var land = maps[game.map] == "village" ? VillageMatch.CreateMap() : MapGenerator.Create(MapSettings.FromCode(maps[game.map])!);
            var simulation = new Simulation(land, (uint)game.seed);
            simulation.BeginOperation(victory: new VictoryRules(Enum.Parse<VictoryGoal>(Environment.GetEnvironmentVariable("BOUNDING_VICTORY") ?? "Base")));
            var (own, enemy) = pairs[game.pair];
            List<IBot> bots = [new OperationBot(1, simulation.Map, enemy)];
            if (own is { } level) bots.Add(new OperationBot(0, simulation.Map, level));
            var state = simulation.TakeSnapshot(0).Operation!;
            while (state.Winner < 0 && simulation.Tick < LongestMinutes * 60 * Simulation.TicksPerSecond)
            {
                foreach (var bot in bots)
                    if (bot.IsDue(simulation.Tick))
                        foreach (var command in bot.Think(simulation.TakeSnapshot(bot.Player))) simulation.Submit(bot.Player, command);
                simulation.Step();
                if (simulation.Tick % Simulation.TicksPerSecond == 0) state = simulation.TakeSnapshot(0).Operation!;
            }
            lines[(game.map, game.pair, game.seed)] = $"{maps[game.map][..Math.Min(14, maps[game.map].Length)],-14} {own?.ToString() ?? "untätig"} gegen {enemy}, {game.seed}: "
                + $"{state.Ending}, Sieger {state.Winner}, nach {simulation.Tick / 60f / Simulation.TicksPerSecond:0.0} min, {state.Sites.Length} Orte, Rückhalt {state.Support:0} zu {state.EnemySupport:0}, "
                + $"noch im Feld {Fit(0)} zu {Fit(1)}";
            int Fit(int player) => simulation.Soldiers.Count(man => man.Squad.Player == player && man.Condition is { IsConscious: true, Wound: < Wound.Severe });
        });
        foreach (var (_, line) in lines.OrderBy(line => line.Key)) output.WriteLine(line);
    }
}
