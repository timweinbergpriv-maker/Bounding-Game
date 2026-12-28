using System.Numerics;
using Bounding.Sim;
using Xunit.Abstractions;

namespace Bounding.Tests.Lab;

/// <summary>
/// Attacks on defenders who were told nothing, to compare what side 0 achieves with and without
/// the squads settling things over the radio. Runs only on request:
/// BOUNDING_LAB=1 dotnet test tests/Sim.Tests -c Release --filter RadioNetLab --logger "console;verbosity=detailed"
/// </summary>
public class RadioNetLab(ITestOutputHelper output)
{
    private static readonly int Runs = int.TryParse(Environment.GetEnvironmentVariable("BOUNDING_RUNS"), out var runs) ? runs : 200;

    private static readonly (string Name, float Seconds, Func<uint, Simulation> Create)[] Battles =
    [
        ("Ein Trupp greift an, MG steht daneben", 240, seed => Attack(seed, false)),
        ("Zwei Trupps und MG mit demselben Ziel", 300, seed => Attack(seed, true)),
        ("Zwei Trupps umgehen MG hinter Hecke", 300, Hedge),
        ("Zug greift Stellung an, MG und Sanitäter hinten", 420, Platoon),
        ("Trupp hält Mauer gegen drei, Reserve hinter Haus", 300, seed => Defence(seed, 3)),
        ("Trupp hält Mauer gegen zwei, Reserve hinter Haus", 300, seed => Defence(seed, 2)),
    ];

    [Fact]
    public void Report()
    {
        if (Environment.GetEnvironmentVariable("BOUNDING_LAB") != "1") return;
        output.WriteLine($"{"Gefecht",-50}{"gewonnen",10}{"eigene Ausfälle",17}{"davon tot",11}{"Gegner Ausfälle",17}{"Sekunden",10}");
        foreach (var (name, seconds, create) in Battles)
        {
            int won = 0, down = 0, dead = 0, enemyDown = 0;
            long ticks = 0;
            Parallel.For(1, Runs + 1, seed =>
            {
                var simulation = create((uint)seed);
                Quiet(simulation);
                while (simulation.Tick < seconds * Simulation.TicksPerSecond && !IsBeaten(simulation, 1) && !IsBeaten(simulation, 0)) simulation.Step();
                if (IsBeaten(simulation, 1)) Interlocked.Increment(ref won);
                Interlocked.Add(ref down, simulation.Soldiers.Count(s => s.Squad.Player == 0 && !s.Condition.IsConscious));
                Interlocked.Add(ref dead, simulation.Soldiers.Count(s => s.Squad.Player == 0 && !s.Condition.IsAlive));
                Interlocked.Add(ref enemyDown, simulation.Soldiers.Count(s => s.Squad.Player == 1 && !s.Condition.IsConscious));
                Interlocked.Add(ref ticks, simulation.Tick);
            });
            output.WriteLine($"{name,-50}{won,10}{(float)down / Runs,17:0.00}{(float)dead / Runs,11:0.00}{(float)enemyDown / Runs,17:0.00}{ticks / 20f / Runs,10:0}");
        }
    }

    /// <summary>The defenders have no order and so behave as they did before there was a net.</summary>
    private static void Quiet(Simulation simulation) =>
        simulation.World.Net.QuietPlayer = Environment.GetEnvironmentVariable("BOUNDING_QUIET") == "0" ? 0 : 1;

    /// <summary>Here side 0 defends, so it is compared with itself: once more with BOUNDING_QUIET=0.</summary>
    private static Simulation Defence(uint seed, int attackers)
    {
        var map = new GameMap(260, 100);
        map.Fill(100, 30, 1, 40, Terrain.LowWall);
        map.AddBuilding(new Building(50, 10, 6, 80, 6));
        var simulation = new Simulation(map, seed);
        simulation.AddSquad(0, SquadType.Rifle, new(96, 50), 0);
        simulation.AddSquad(0, SquadType.Rifle, new(20, 50), 0);
        var enemies = new[] { 35, 65, 50 }.Take(attackers).Select(z => simulation.AddSquad(1, SquadType.Rifle, new(220, z), MathF.PI).Id).ToArray();
        simulation.Submit(1, new MoveCommand(enemies, new Order(new(120, 50), null, Formation.Line)));
        return simulation;
    }

    private static bool IsBeaten(Simulation simulation, int player) => simulation.Squads.Where(squad => squad.Player == player)
        .All(squad => squad.Fit.All(m => m.Condition.Spirit == Spirit.Broken));

    private static Simulation Attack(uint seed, bool isTogether)
    {
        var map = new GameMap(220, 100);
        map.Fill(167, 40, 1, 20, Terrain.LowWall);
        var simulation = new Simulation(map, seed);
        var first = simulation.AddSquad(0, SquadType.Rifle, new(60, 40), 0);
        var gun = simulation.AddSquad(0, SquadType.MachineGun, new(50, 70), 0);
        simulation.AddSquad(1, SquadType.MachineGun, new(170, 50), MathF.PI);
        simulation.AddSquad(1, SquadType.Rifle, new(172, 44), MathF.PI);
        int[] ordered = [first.Id];
        if (isTogether) ordered = [first.Id, gun.Id, simulation.AddSquad(0, SquadType.Rifle, new(60, 55), 0).Id];
        simulation.Submit(0, new MoveCommand(ordered, new Order(new(170, 50), 0, Formation.Line)));
        return simulation;
    }

    private static Simulation Hedge(uint seed)
    {
        var map = new GameMap(220, 140);
        map.Fill(167, 52, 1, 16, Terrain.LowWall);
        map.Fill(30, 82, 175, 1, Terrain.Hedge);
        var simulation = new Simulation(map, seed);
        var first = simulation.AddSquad(0, SquadType.Rifle, new(40, 54), 0);
        var second = simulation.AddSquad(0, SquadType.Rifle, new(40, 70), 0);
        simulation.AddSquad(1, SquadType.MachineGun, new(170, 60), MathF.PI);
        simulation.Submit(0, new MoveCommand([first.Id, second.Id], new Order(new(170, 60), 0, Formation.Line)));
        return simulation;
    }

    private static Simulation Platoon(uint seed)
    {
        var map = new GameMap(300, 200);
        var random = new RandomStream(seed, 4711);
        for (var i = 0; i < 30; i++)
        {
            int x = 20 + (int)(random.Next() * 250), z = 20 + (int)(random.Next() * 150);
            if (i % 3 == 0) map.Fill(x, z, 1 + (int)(random.Next() * 10), 1, Terrain.LowWall);
            else if (i % 3 == 1) map.Fill(x, z, 1, 1 + (int)(random.Next() * 10), Terrain.LowWall);
            else map.Fill(x, z, 6 + (int)(random.Next() * 20), 1, Terrain.Hedge);
        }
        map.Fill(228, 80, 1, 40, Terrain.LowWall);
        var simulation = new Simulation(map, seed);
        var first = simulation.AddSquad(0, SquadType.Rifle, new(40, 70), 0);
        var second = simulation.AddSquad(0, SquadType.Rifle, new(40, 100), 0);
        var third = simulation.AddSquad(0, SquadType.Rifle, new(40, 130), 0);
        simulation.AddSquad(0, SquadType.MachineGun, new(60, 110), 0);
        simulation.AddSquad(0, SquadType.Medic, new(20, 100), 0);
        simulation.AddSquad(1, SquadType.MachineGun, new(232, 100), MathF.PI);
        simulation.AddSquad(1, SquadType.Rifle, new(232, 86), MathF.PI);
        simulation.AddSquad(1, SquadType.Rifle, new(232, 114), MathF.PI);
        simulation.Submit(0, new MoveCommand([first.Id], new Order(new(225, 80), 0, Formation.Line)));
        simulation.Submit(0, new MoveCommand([second.Id], new Order(new(225, 100), 0, Formation.Line)));
        simulation.Submit(0, new MoveCommand([third.Id], new Order(new(225, 120), 0, Formation.Line)));
        return simulation;
    }
}
