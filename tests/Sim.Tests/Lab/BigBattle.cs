using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Bounding.Sim;
using Xunit.Abstractions;

namespace Bounding.Tests.Lab;

/// <summary>
/// How long the parts of a step take in battles much larger than an operation starts with. Checks nothing, only runs when asked for:
/// <c>BOUNDING_LAB=1 dotnet test tests/Sim.Tests -c Release --filter Lab.BigBattle --logger "console;verbosity=detailed"</c>.
/// </summary>
public class BigBattle(ITestOutputHelper output)
{
    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 1)]
    [InlineData(4, 1)]
    [InlineData(4, 2)]
    public void Measure_steps(int armies, int seed)
    {
        if (Environment.GetEnvironmentVariable("BOUNDING_LAB") is null) return;
        var simulation = Create(armies, (uint)seed);
        IBot[] bots = [new GarrisonBot(0, simulation.Map), new GarrisonBot(1, simulation.Map)];
        List<double> steps = [], views = [];
        var watch = new Stopwatch();
        while (simulation.Tick < 150 * Simulation.TicksPerSecond)
        {
            foreach (var bot in bots)
                foreach (var command in bot.Think(simulation.TakeSnapshot(bot.Player)))
                    simulation.Submit(bot.Player, command);
            watch.Restart();
            simulation.Step();
            steps.Add(watch.Elapsed.TotalMilliseconds);
            watch.Restart();
            simulation.TakeSnapshot(0);
            views.Add(watch.Elapsed.TotalMilliseconds);
        }
        output.WriteLine($"{simulation.Soldiers.Count} Soldaten, Startwert {seed}, {simulation.Soldiers.Count(man => !man.Condition.IsConscious)} ausgefallen, Stand {simulation.StateHash():x}");
        output.WriteLine($"  Schritt: {Line(steps)}");
        output.WriteLine($"  Sicht eines Spielers: {Line(views)}");
    }

    /// <summary>Several armies one behind the other on each side of an 800 m map, sent towards each other.</summary>
    internal static Simulation Create(int armies, uint seed)
    {
        var map = MapGenerator.Create((MapSettings.Default with { Towns = 1, Villages = 2, Farms = 5, Seed = seed }).On(MapSize.Huge));
        var simulation = new Simulation(map, seed);
        var middle = new Vector2(map.Width, map.Depth) / 2;
        SquadType[] types =
        [
            SquadType.Rifle, SquadType.MachineGun, SquadType.Engineer, SquadType.Medic, SquadType.Rifle, SquadType.MachineGun,
            SquadType.Engineer, SquadType.Medic, SquadType.Rifle, SquadType.MachineGun, SquadType.Engineer,
        ];
        for (var army = 0; army < armies; army++)
        {
            for (var i = 0; i < types.Length; i++)
            {
                var place = new Vector2(-90 - army % 2 * 25, (i - types.Length / 2) * 18 + (army / 2 * 2 - (armies > 2 ? 1 : 0)) * 100);
                simulation.AddSquad(0, types[i], middle + place, 0);
                simulation.AddSquad(1, types[i], middle - place, MathF.PI);
            }
        }
        return simulation;
    }

    private static string Line(List<double> times)
    {
        times.Sort();
        return string.Create(CultureInfo.InvariantCulture,
            $"Mittel {times.Average():0.00} ms, 99 % unter {times[(int)(times.Count * 0.99)]:0.0}, längster {times[^1]:0.0}, über 25 ms: {times.Count(time => time > 25)}, über 50 ms: {times.Count(time => time > 50)}");
    }
}
