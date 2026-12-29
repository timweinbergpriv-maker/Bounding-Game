using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>No round gets lost, and squads that run low send for more by themselves.</summary>
public class AmmunitionTests
{
    private static readonly WeaponValues Rifle = Balance.Default.Weapons[WeaponType.Rifle];

    private static void Run(Simulation simulation, float seconds)
    {
        for (var tick = 0; tick < seconds * Simulation.TicksPerSecond; tick++) simulation.Step();
    }

    private static void Spend(Weapon weapon, int rounds)
    {
        for (var i = 0; i < rounds; i++) weapon.Spend();
    }

    [Fact]
    public void Changing_a_half_empty_magazine_loses_no_round()
    {
        var weapon = new Weapon(WeaponType.Rifle);
        var full = weapon.Total;
        for (var i = 0; i < Rifle.SpareMagazines; i++)
        {
            Spend(weapon, 12);
            weapon.Reload();
        }
        Assert.Equal(full - 12 * Rifle.SpareMagazines, weapon.Total);
        Assert.Equal((0, Rifle.Magazine), (weapon.SpareMagazines, weapon.Rounds));

        // With no full magazine left he loads what he has kept, down to the last round.
        while (weapon.Total > 0)
        {
            Spend(weapon, weapon.Rounds);
            weapon.Reload();
        }
        Assert.Equal((0, 0), (weapon.Loose, weapon.NextMagazine));
    }

    [Fact]
    public void Nobody_puts_in_a_magazine_with_less_than_he_has()
    {
        var weapon = new Weapon(WeaponType.Rifle) { SpareMagazines = 0, Loose = 10 };
        Spend(weapon, 15);
        weapon.Reload();
        Assert.Equal((15, 10), (weapon.Rounds, weapon.Loose));
    }

    [Fact]
    public void What_he_is_given_never_makes_more_than_a_full_load()
    {
        var weapon = new Weapon(WeaponType.Rifle) { SpareMagazines = Rifle.SpareMagazines - 1, Loose = 50 };
        weapon.Receive();
        Assert.Equal(1, weapon.Share);
        Assert.Equal(0, weapon.Loose);
    }

    [Fact]
    public void In_a_quiet_moment_loose_rounds_become_a_magazine()
    {
        var simulation = new Simulation(new GameMap(60, 60), 1);
        var weapon = simulation.AddSquad(0, SquadType.Rifle, new(30, 30), 0).Members[0].Weapon;
        (weapon.SpareMagazines, weapon.Loose) = (1, Rifle.Magazine + 5);
        Run(simulation, 40);
        Assert.Equal((2, 5), (weapon.SpareMagazines, weapon.Loose));
    }

    /// <summary>A squad that has fired most of its ammunition, 80 m from crates with so many magazines.</summary>
    private static (Simulation Simulation, Squad Squad) LowSquad(int magazines, Freedom freedom = Freedom.Normal, SquadType type = SquadType.Rifle)
    {
        var simulation = new Simulation(new GameMap(160, 60), 1);
        var squad = simulation.AddSquad(0, type, new(110, 30), 0);
        simulation.World.Ammunition.PutDown(0, new(30, 30), magazines);
        simulation.Submit(0, new MoveCommand([squad.Id], new Order(new(110, 30), Freedom: freedom)));
        foreach (var man in squad.Members) man.Weapon.SpareMagazines = 1;
        return (simulation, squad);
    }

    [Fact]
    public void A_runner_brings_ammunition_for_the_whole_squad()
    {
        var (simulation, squad) = LowSquad(100);
        Run(simulation, 30);
        Assert.Single(squad.Members, man => man.Action is FetchAmmunitionAction);
        Assert.True(squad.Leader!.Action is not FetchAmmunitionAction);
        Run(simulation, 90);
        Assert.All(squad.Members, man => Assert.Equal(Rifle.SpareMagazines, man.Weapon.SpareMagazines));
        Assert.All(squad.Members, man => Assert.True(Vector2.Distance(man.Position, squad.Centre) < 20 && man.Carried is null));
        Assert.Equal(100 - 8 * (Rifle.SpareMagazines - 1), simulation.World.Ammunition.Dumps[0].Magazines);
    }

    [Fact]
    public void A_machine_gun_gets_its_belts_from_a_runner_too()
    {
        var (simulation, squad) = LowSquad(100, type: SquadType.MachineGun);
        Run(simulation, 120);
        Assert.All(squad.Members, man => Assert.Equal(man.Weapon.Values.SpareMagazines, man.Weapon.SpareMagazines));
    }

    [Fact]
    public void Crates_give_no_more_than_was_in_them()
    {
        var (simulation, squad) = LowSquad(10);
        Run(simulation, 200);
        Assert.Equal(8 + 10, squad.Members.Sum(man => man.Weapon.SpareMagazines));
        Assert.Equal(0, simulation.World.Ammunition.Dumps[0].Magazines);
    }

    [Fact]
    public void Nobody_goes_when_the_squad_is_to_do_only_what_it_is_told()
    {
        var (simulation, squad) = LowSquad(100, Freedom.Tight);
        Run(simulation, 60);
        Assert.All(squad.Members, man => Assert.Equal(1, man.Weapon.SpareMagazines));
    }

    [Fact]
    public void Nobody_runs_to_crates_with_the_enemy_beside_them()
    {
        var (simulation, squad) = LowSquad(100);
        var enemy = simulation.AddSquad(1, SquadType.Rifle, new(20, 30), 0);
        Assert.NotNull(simulation.World.Ammunition.Nearest(0, squad.Centre, []));
        var known = new Contact { EnemyId = enemy.Members[0].Id, Position = enemy.Centre, Kind = ContactKind.Unknown, Tick = 0, Uncertainty = 2 };
        Assert.Null(simulation.World.Ammunition.Nearest(0, squad.Centre, [known]));
    }

    [Fact]
    public void In_an_operation_the_runner_goes_to_the_base()
    {
        var simulation = new Simulation(VillageMatch.CreateMap(), 1);
        simulation.BeginLesson();
        var operation = simulation.World.Operation!;
        var place = Enumerable.Range(0, 200).Select(turn => operation.Sides[0].Base.Centre + Formations.Direction(turn * 0.4f) * 75)
            .First(spot => simulation.Map.IsPassable(spot) && simulation.Map.HouseAt(spot) is null && !operation.IsSupplied(0, spot)
                && simulation.World.Ammunition.Nearest(0, spot, []) is not null);
        var squad = simulation.AddSquad(0, SquadType.Rifle, place, 0);
        foreach (var man in squad.Members) man.Weapon.SpareMagazines = 1;
        var before = operation.Sides[0].Supply;
        Run(simulation, 20);
        Assert.Contains(squad.Members, man => man.Action is FetchAmmunitionAction);
        Run(simulation, 160);
        Assert.All(squad.Members, man => Assert.Equal(Rifle.SpareMagazines, man.Weapon.SpareMagazines));
        Assert.True(operation.Sides[0].Supply != before);
    }

    [Fact]
    public void A_match_saved_while_a_runner_is_out_goes_on_the_same()
    {
        var (simulation, _) = LowSquad(100);
        var original = new LocalSession(simulation, 0);
        for (var tick = 0; tick < 50 * Simulation.TicksPerSecond; tick++) original.Advance(Simulation.TickSeconds);
        Assert.Contains(simulation.Soldiers, man => man.Duty is FetchAmmunitionDuty);
        using var file = new MemoryStream();
        original.Save(file, "Test", new DateTime(2026, 12, 29));
        file.Position = 0;
        var loaded = LocalSession.Load(file).Session;
        for (var tick = 0; tick < 60 * Simulation.TicksPerSecond; tick++)
        {
            original.Advance(Simulation.TickSeconds);
            loaded.Advance(Simulation.TickSeconds);
        }
        Assert.Equal(original.Simulation.StateHash(), loaded.Simulation.StateHash());
        Assert.Equal(original.Simulation.Soldiers.Select(man => man.Weapon.SpareMagazines), loaded.Simulation.Soldiers.Select(man => man.Weapon.SpareMagazines));
    }
}
