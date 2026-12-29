using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>What a single man does for his own skin: running into a house, and getting out of one a tank fires at.</summary>
public class ShelterTests
{
    private const int Runs = 16;

    [Fact]
    public void Shot_at_beside_a_house_men_run_inside_of_their_own_accord()
    {
        int fit = 0, inside = 0;
        Parallel.For(1, Runs + 1, seed =>
        {
            var map = new GameMap(300, 300);
            map.AddBuilding(Houses.Plan(100, 95, 9, 8, 4, 1, 0));
            var simulation = new Simulation(map, (uint)seed);
            // Nobody has told the squad to go anywhere. The gun fires from the side, so the house is not in between.
            var squad = simulation.AddSquad(0, SquadType.Rifle, new Vector2(118, 99), MathF.PI / 2);
            simulation.AddSquad(1, SquadType.MachineGun, new Vector2(118, 230), -MathF.PI / 2);
            for (var tick = 0; tick < 90 * Simulation.TicksPerSecond; tick++) simulation.Step();
            Interlocked.Add(ref fit, squad.Fit.Count());
            Interlocked.Add(ref inside, squad.Fit.Count(man => map.HouseAt(man.Position) is not null));
        });
        Assert.True(inside * 3 >= fit, $"{inside} von {fit} Einsatzfähigen sind im Haus");
    }

    [Fact]
    public void Shelled_by_a_tank_the_squad_leaves_its_house_and_goes_back_when_the_tank_is_gone()
    {
        int fitUnderFire = 0, insideUnderFire = 0, fitAfter = 0, insideAfter = 0, told = 0;
        Parallel.For(1, Runs + 1, seed =>
        {
            var map = new GameMap(360, 300);
            var house = Houses.Plan(180, 150, 9, 8, 4, -1, 0);
            map.AddBuilding(house);
            var simulation = new Simulation(map, (uint)seed);
            var centre = new Vector2(184.5f, 154);
            var squad = simulation.AddSquad(0, SquadType.Rifle, centre + new Vector2(20, 0), MathF.PI);
            simulation.Submit(0, new MoveCommand([squad.Id], new Order(centre, MathF.PI, Formation.Line)));
            for (var tick = 0; tick < 40 * Simulation.TicksPerSecond; tick++) simulation.Step();
            var tank = simulation.AddSquad(1, SquadType.Tank, new Vector2(60, 154), 0);
            simulation.Submit(1, new AttackCommand([tank.Id], new Order(new Vector2(110, 154), 0, Formation.Line)));
            var wasTold = false;
            for (var tick = 0; tick < 240 * Simulation.TicksPerSecond; tick++)
            {
                simulation.Step();
                if (tick % Simulation.TicksPerSecond == 0 && !wasTold)
                    wasTold = simulation.TakeSnapshot(0).Squads.First(s => s.Id == squad.Id).Trouble == "Weicht dem Panzer aus, geht danach zurück ins Haus";
                if (tick == 60 * Simulation.TicksPerSecond)
                {
                    Interlocked.Add(ref fitUnderFire, squad.Fit.Count());
                    Interlocked.Add(ref insideUnderFire, squad.Fit.Count(man => map.HouseAt(man.Position) is not null));
                }
                // The tank is taken out of the fight: now the order to hold the house counts again.
                if (tick == 120 * Simulation.TicksPerSecond)
                    foreach (var man in tank.Members) simulation.World.Combat.Strike(man, Wound.Dead);
            }
            Interlocked.Add(ref fitAfter, squad.Fit.Count());
            Interlocked.Add(ref insideAfter, squad.Fit.Count(man => map.HouseAt(man.Position) is not null));
            if (wasTold) Interlocked.Increment(ref told);
        });
        Assert.True(insideUnderFire * 2 <= fitUnderFire, $"Unter dem Feuer des Panzers sind {insideUnderFire} von {fitUnderFire} Einsatzfähigen noch im Haus");
        Assert.True(insideAfter * 3 >= fitAfter * 2, $"Nach dem Panzer sind {insideAfter} von {fitAfter} Einsatzfähigen wieder im Haus");
        Assert.True(told * 2 >= Runs, $"In {told} von {Runs} Gefechten stand beim Trupp, dass er dem Panzer ausweicht");
    }
}
