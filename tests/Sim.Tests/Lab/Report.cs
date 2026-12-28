using System.Globalization;
using System.Text;
using Bounding.Sim;
using Xunit.Abstractions;

namespace Bounding.Tests.Lab;

/// <summary>
/// Prints what the soldiers of side 0 get wrong in each test battle. It checks nothing and only
/// runs when asked for: <c>BOUNDING_LAB=1 dotnet test tests/Sim.Tests -c Release --filter Lab.Report
/// --logger "console;verbosity=detailed"</c>.
/// </summary>
public class Report(ITestOutputHelper output)
{
    private const int Runs = 60;

    [Fact]
    public void Measure_all_test_battles() => Measure(Scenarios.All, Runs);

    /// <summary>Both armies on the maps that are played. Fewer runs, because each takes minutes of match time.</summary>
    [Fact]
    public void Measure_whole_matches() => Measure(Scenarios.Whole, 16);

    private void Measure((string Name, Func<uint, Scenario> Create)[] scenarios, int runs)
    {
        if (Environment.GetEnvironmentVariable("BOUNDING_LAB") is null) return;
        var text = new StringBuilder();
        var reasons = new StringBuilder();
        var looks = new StringBuilder();
        looks.AppendLine("Wie es aussieht, Seite 0. Blickwechsel und Kehrtwenden je Mann und Minute.");
        looks.AppendLine($"{"Gefecht",-28}{"Blickwechsel",12}{"liegt im Haus",14}{"Kehrtwenden",12}{"weit ab",12}   abseits bei (Sekunden je Gefecht)");
        text.AppendLine("Mittel über " + runs + " Gefechte je Zeile, Seite 0. s = Sekunden, m = Meter.");
        text.AppendLine($"{"Gefecht",-28}{"merkt s",8}{"auf m",7}{"erwidert s",11}{"nah: Schuss s",14}{"ahnungslos",11}{"untätig",8}{"sieht,hält",11}{"sieht,geht",11}{"ungedeckt",10}{"Ausfälle",9}{"Gegner",7}{"ms/Schritt",11}");
        foreach (var (name, create) in scenarios)
        {
            var logs = new BattleLog[runs];
            var time = new double[runs];
            Parallel.For(0, runs, i =>
            {
                var scenario = create((uint)i + 1);
                var watch = System.Diagnostics.Stopwatch.StartNew();
                logs[i] = scenario.Play();
                time[i] = watch.Elapsed.TotalMilliseconds / logs[i].Tick;
            });

            text.Append($"{name,-28}");
            text.Append(Cell(Mean(logs, l => l.FirstKnown[0] < 0 ? float.NaN : l.Seconds(l.FirstKnown[0])), 8, runs));
            text.Append(Cell(Mean(logs, l => l.KnownAtMetres[0]), 7, runs));
            text.Append(Cell(Mean(logs, l => l.ReturnFire(0)), 11, runs));
            text.Append(Cell(Mean(logs, l => l.NearReaction[0]), 14, runs));
            text.Append(Share(logs, l => l.Unaware[0], l => l.NearEnemy[0], 11));
            text.Append(Share(logs, l => l.Idle[0], l => l.InCombat[0], 8));
            text.Append(Share(logs, l => l.SeesButHolds[0], l => l.InCombat[0], 11));
            text.Append(Share(logs, l => l.SeesButWalks[0], l => l.InCombat[0], 11));
            text.Append(Share(logs, l => l.Exposed[0], l => l.InCombat[0], 10));
            text.Append(Share(logs, l => l.Down(0), l => l.Men(0), 9));
            text.Append(Share(logs, l => l.Down(1), l => l.Men(1), 7));
            text.AppendLine(time.Average().ToString("0.000", CultureInfo.InvariantCulture).PadLeft(11));

            looks.Append($"{name,-28}");
            looks.Append((60 * logs.Sum(l => l.Glances[0]) / MathF.Max(1, logs.Sum(l => l.AtRest[0]))).ToString("0.0", CultureInfo.InvariantCulture).PadLeft(12));
            looks.Append(Share(logs, l => l.ProneIndoors[0], l => l.Indoors[0], 14));
            looks.Append((60 * logs.Sum(l => l.Reversals[0]) / MathF.Max(1, logs.Sum(l => l.Moving[0]))).ToString("0.0", CultureInfo.InvariantCulture).PadLeft(12));
            looks.Append(Share(logs, l => l.Astray[0], l => l.Ordered[0], 12));
            var drills = logs.SelectMany(l => l.AstrayDrills).GroupBy(p => p.Key, p => p.Value)
                .Select(g => (Drill: g.Key, Seconds: g.Sum())).OrderByDescending(d => d.Seconds).Take(4);
            looks.AppendLine("   " + string.Join("; ", drills.Select(d => $"{d.Drill} {d.Seconds / runs:0} s")));

            var idle = logs.SelectMany(l => l.IdleReasons).GroupBy(p => p.Key, p => p.Value)
                .Select(g => (Reason: g.Key, Share: 100 * g.Sum() / logs.Sum(l => l.InCombat[0])))
                .Where(r => r.Share >= 1).OrderByDescending(r => r.Share);
            reasons.AppendLine($"{name}: " + string.Join(", ", idle.Select(r => $"{r.Reason} {r.Share:0} %")));
        }
        output.WriteLine(text.ToString());
        output.WriteLine(looks.ToString());
        output.WriteLine("Warum untätig (Anteil an der Gefechtszeit):");
        output.WriteLine(reasons.ToString());
    }

    /// <summary>A full army on each side: how long one step of the simulation takes on one core.</summary>
    [Fact]
    public void Measure_step_times()
    {
        if (Environment.GetEnvironmentVariable("BOUNDING_LAB") is null) return;
        // The first round only warms up.
        for (var round = 0; round < 2; round++)
        {
            var simulation = VillageMatch.Create(1);
            int[] west = [.. simulation.Squads.Where(s => s.Player == 0).Select(s => s.Id)];
            int[] east = [.. simulation.Squads.Where(s => s.Player == 1).Select(s => s.Id)];
            simulation.Submit(0, new MoveCommand(west, new Order(new(170, 100), null, Formation.Line)));
            simulation.Submit(1, new MoveCommand(east, new Order(new(30, 100), null, Formation.Line)));
            var times = new List<double>();
            var watch = new System.Diagnostics.Stopwatch();
            GC.Collect();
            for (var i = 0; i < 180 * Simulation.TicksPerSecond; i++)
            {
                watch.Restart();
                simulation.Step();
                times.Add(watch.Elapsed.TotalMilliseconds);
            }
            times.Sort();
            if (round == 0) continue;
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{simulation.Soldiers.Count} Soldaten, 180 s: Mittel {times.Average():0.00} ms je Schritt, 99 % unter {times[(int)(times.Count * 0.99)]:0.00} ms, längster {times[^1]:0.0} ms (Zeit je Schritt: 50 ms)"));
        }
    }

    /// <summary>The same for whole matches on the maps that are played, with the opponent of the game giving the orders.</summary>
    [Fact]
    public void Measure_step_times_of_whole_matches()
    {
        if (Environment.GetEnvironmentVariable("BOUNDING_LAB") is null) return;
        foreach (var (name, create) in Scenarios.Whole)
        {
            var scenario = create(1);
            var times = new List<double>();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            scenario.Play(_ =>
            {
                times.Add(watch.Elapsed.TotalMilliseconds);
                watch.Restart();
            });
            times.Sort();
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{name}, {scenario.Simulation.Soldiers.Count} Soldaten: Mittel {times.Average():0.00} ms je Schritt, 99 % unter {times[(int)(times.Count * 0.99)]:0.00} ms, längster {times[^1]:0.0} ms"));
        }
    }

    private static string Cell((float Mean, int Count) value, int width, int runs) =>
        (value.Count == 0 ? "-" : value.Mean.ToString("0.0", CultureInfo.InvariantCulture) + (value.Count < runs ? $"({value.Count})" : "")).PadLeft(width);

    private static (float, int) Mean(BattleLog[] logs, Func<BattleLog, float> value)
    {
        var values = logs.Select(value).Where(v => !float.IsNaN(v)).ToList();
        return (values.Count == 0 ? 0 : values.Average(), values.Count);
    }

    private static string Share(BattleLog[] logs, Func<BattleLog, float> part, Func<BattleLog, float> whole, int width)
    {
        var all = logs.Sum(whole);
        return (all <= 0 ? "-" : (100 * logs.Sum(part) / all).ToString("0", CultureInfo.InvariantCulture) + " %").PadLeft(width);
    }
}
