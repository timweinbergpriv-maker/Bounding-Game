using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>What the engineers of the computer player do when there is nothing to build at the base.</summary>
public class EngineerBotTests
{
    /// <summary>
    /// A match in which player 0 holds the site nearest to the base and has all his buildings, as far as the
    /// bot can tell, and nobody disturbs him. Only the engineers and the machine guns get orders.
    /// </summary>
    private sealed class Yard
    {
        private readonly EngineerBot _bot;

        public Yard(string? code = null)
        {
            if (code is null) Simulation = OperationTests.Quiet();
            else
            {
                Simulation = new(MapCatalog.Find(code)!.Create(), 1);
                Simulation.BeginOperation();
            }
            foreach (var man in Simulation.Soldiers.Where(man => man.Squad.Player == 1)) Simulation.World.Combat.Strike(man, Wound.Dead);
            Home = Simulation.World.Operation!.Sides[0].Base.Centre;
            Site = Simulation.World.Operation.Sites.MinBy(site => Vector2.Distance(site.Position, Home))!.Position;
            Engineers = Simulation.Squads.First(squad => squad is { Player: 0, Type: SquadType.Engineer });
            _bot = new EngineerBot(0, Simulation.Map);
        }

        public Simulation Simulation { get; }
        public Vector2 Home { get; }
        public Vector2 Site { get; }
        public Squad Engineers { get; }
        public bool Builds { get; init; } = true;
        public bool HasMetVehicles { get; init; }
        public bool HasMetDrones { get; init; }
        public bool HasPositions { get; init; }
        public float Supply { get; init; } = 1000;

        /// <summary>So many of the places farthest from the base belong to the enemy.</summary>
        public int EnemySites { get; init; }
        public List<Command> Given { get; } = [];

        public WorkState[] Works => Simulation.TakeSnapshot(0).Works;

        public int Count(WorkKind kind) => Works.Count(work => work.Kind == kind && work is { Player: 0, Progress: >= 1 });

        public void Play(float seconds)
        {
            for (var i = 0; i < seconds * Simulation.TicksPerSecond; i++)
            {
                if (Simulation.Tick % (2 * Simulation.TicksPerSecond) == 1) Think();
                Simulation.Step();
            }
        }

        private void Think()
        {
            Simulation.World.Operation!.Sides[0].Supply = Supply;
            var snapshot = Simulation.TakeSnapshot(0);
            var state = snapshot.Operation!;
            var home = state.Structures.First(structure => structure is { Player: 0, Kind: StructureKind.Base });
            var hostile = state.Sites.Select(site => site.Position).OrderByDescending(place => Vector2.Distance(place, Home)).Take(EnemySites).ToList();
            state = state with
            {
                Sites = [.. state.Sites.Select(site => site with { Owner = site.Position == Site ? 0 : hostile.Contains(site.Position) ? 1 : -1, IsLinked = site.Position == Site, Taker = -1 })],
                Structures = [.. state.Structures, home with { Id = 99, Kind = StructureKind.AidStation }],
            };
            var commands = new List<Command>();
            _bot.Think(snapshot, state, Builds, HasMetVehicles, HasMetDrones, commands, HasPositions);
            Given.AddRange(commands);
            foreach (var command in commands) Simulation.Submit(0, command);
        }
    }

    [Fact]
    public void A_place_it_holds_gets_a_nest_with_a_gun_in_it_wire_and_mines()
    {
        var yard = new Yard();
        var gun = yard.Simulation.AddSquad(0, SquadType.MachineGun, yard.Site, 0);
        yard.Play(900);

        Assert.Equal(3, yard.Count(WorkKind.GunNest));
        Assert.True(yard.Count(WorkKind.Wire) >= 10, $"Wire: {yard.Count(WorkKind.Wire)}");
        Assert.True(yard.Count(WorkKind.Mine) >= 5, $"Mines: {yard.Count(WorkKind.Mine)}");
        Assert.Contains(gun.Members, man => man.Weapon.Type == WeaponType.MachineGun && yard.Simulation.World.Works.IsNest(yard.Simulation.Map.CellOf(man.Position)));
        // Nothing was met that these help against, and without that they are a waste.
        Assert.Equal(0, yard.Count(WorkKind.TankMine) + yard.Count(WorkKind.DroneNet));
        // Nobody works for ever on the same thing.
        Assert.InRange(yard.Given.OfType<FortifyCommand>().Count(), 3, 12);
    }

    [Fact]
    public void Against_vehicles_it_mines_the_road_and_the_own_lorries_still_get_through()
    {
        var yard = new Yard { HasMetVehicles = true };
        yard.Play(600);
        Assert.True(yard.Count(WorkKind.TankMine) >= 4, $"Tank mines: {yard.Count(WorkKind.TankMine)}");
        var roads = SupplyRoads.Of(yard.Simulation.Map);
        Assert.Contains(yard.Works, work => work.Kind == WorkKind.TankMine && roads.Points.Any(point => Vector2.Distance(point, new(work.X + 0.5f, work.Z + 0.5f)) < 4));

        var operation = yard.Simulation.World.Operation!;
        Assert.True(yard.Simulation.TakeSnapshot(0).Operation!.IsBaseLinked);
        operation.Sides[0].Supply = 0;
        for (var i = 0; i < 90 * Simulation.TicksPerSecond; i++) yard.Simulation.Step();
        Assert.True(operation.Sides[0].Supply > 0, "No lorry came through.");
    }

    [Fact]
    public void Against_vehicles_it_closes_the_ground_beside_the_mined_road_with_tank_traps()
    {
        var yard = new Yard { HasMetVehicles = true };
        yard.Simulation.AddSquad(0, SquadType.MachineGun, yard.Site, 0);
        yard.Play(1500);
        var traps = yard.Works.Where(work => work is { Kind: WorkKind.TankTrap, Player: 0, Progress: >= 1 }).ToList();
        Assert.True(traps.Count >= 6, $"Traps: {traps.Count}");
        Assert.All(traps, trap => Assert.Contains(yard.Works, work => work.Kind == WorkKind.TankMine && Vector2.Distance(new(work.X, work.Z), new(trap.X, trap.Z)) < 25));
        Assert.True(yard.Simulation.TakeSnapshot(0).Operation!.IsBaseLinked);
    }

    [Fact]
    public void A_rifle_squad_at_its_place_gets_a_trench_and_stands_in_it()
    {
        var yard = new Yard();
        yard.Simulation.AddSquad(0, SquadType.MachineGun, yard.Site, 0);
        var riflemen = yard.Simulation.AddSquad(0, SquadType.Rifle, yard.Site + new Vector2(6, 0), 0);
        yard.Play(700);

        Assert.True(yard.Count(WorkKind.Trench) >= 10, $"Trench: {yard.Count(WorkKind.Trench)}");
        var dug = riflemen.Members.Count(man => yard.Simulation.Map.DugAt((int)man.Position.X, (int)man.Position.Y) > 1);
        Assert.True(dug >= riflemen.Members.Count / 2, $"In the trench: {dug}");
    }

    /// <summary>A trench costs nothing. It is dug while the supply for the nest that comes first is still missing.</summary>
    [Fact]
    public void Without_supply_they_dig_a_trench_and_nothing_else()
    {
        var yard = new Yard { Supply = 0 };
        yard.Simulation.AddSquad(0, SquadType.MachineGun, yard.Site, 0);
        yard.Simulation.AddSquad(0, SquadType.Rifle, yard.Site + new Vector2(6, 0), 0);
        yard.Play(420);
        Assert.True(yard.Count(WorkKind.Trench) >= 10, $"Trench: {yard.Count(WorkKind.Trench)}");
        Assert.All(yard.Given.OfType<FortifyCommand>(), command => Assert.Equal(WorkKind.Trench, command.Kind));
    }

    /// <summary>The side that is behind blows up bridges, but always leaves a way across.</summary>
    [Theory]
    [InlineData(2, true)]
    [InlineData(0, false)]
    public void They_blow_up_a_bridge_when_the_enemy_holds_more_places(int enemySites, bool isExpected)
    {
        var yard = new Yard("river-town-3") { EnemySites = enemySites, Builds = false, HasPositions = true };
        var map = yard.Simulation.Map;
        yard.Play(isExpected ? 420 : 60);
        Assert.Equal(isExpected, map.Bridges.Any(map.IsDown));
        Assert.Contains(map.Bridges, bridge => !map.IsDown(bridge));
        Assert.Equal(isExpected, yard.Given.OfType<ActCommand>().Any(command => command.Deed == Deed.Demolish));
        Assert.DoesNotContain(yard.Given.OfType<ActCommand>(), command => command.Deed == Deed.Mend);
        Assert.All(yard.Engineers.Members, man => Assert.Equal(Wound.None, man.Condition.Wound));
    }

    [Fact]
    public void Against_drones_it_puts_a_net_over_the_nest()
    {
        var yard = new Yard { HasMetDrones = true };
        yard.Simulation.AddSquad(0, SquadType.MachineGun, yard.Site, 0);
        yard.Play(900);
        var nest = yard.Works.First(work => work.Kind == WorkKind.GunNest);
        Assert.NotNull(yard.Simulation.World.Works.NetOver(new(nest.X + 0.5f, nest.Z + 0.5f)));
    }

    [Fact]
    public void Its_foremost_place_and_its_base_get_a_dugout_that_a_squad_there_runs_into()
    {
        var yard = new Yard();
        var squad = yard.Simulation.AddSquad(0, SquadType.Rifle, yard.Site, 0);
        yard.Play(1200);
        var roofs = yard.Works.Where(work => work is { Kind: WorkKind.Dugout, Progress: >= 1 }).Select(work => new Vector2(work.X + 0.5f, work.Z + 0.5f)).ToList();
        Assert.True(roofs.Count(roof => Vector2.Distance(roof, yard.Site) < 40) >= 5, "None at the site.");
        Assert.True(roofs.Count(roof => Vector2.Distance(roof, yard.Home) < 40) >= 5, "None at the base.");
        // One for each place is enough.
        Assert.InRange(roofs.Count, 10, 16);

        squad.Tactics.TakeShelter(squad.Leader!.Position + new Vector2(10, 0));
        for (var i = 0; i < 15 * Simulation.TicksPerSecond; i++) yard.Simulation.Step();
        Assert.True(squad.Members.Count(man => yard.Simulation.World.Works.IsDugout(man.Position)) >= squad.Members.Count / 2, "They did not get under the roof.");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Wire_of_the_enemy_at_its_place_is_cleared_on_every_level(bool builds)
    {
        var yard = new Yard { Builds = builds };
        for (var i = 0; i < 6; i++) yard.Simulation.World.Works.Raise(1, WorkKind.Wire, yard.Site + new Vector2(3 + i, 0));
        yard.Simulation.AddSquad(0, SquadType.Rifle, yard.Site, 0);
        yard.Play(5);
        Assert.Contains(yard.Works, work => work.Player == 1);
        yard.Play(300);
        Assert.DoesNotContain(yard.Works, work => work.Player == 1);
        if (!builds) Assert.Empty(yard.Given.OfType<FortifyCommand>());
    }

    [Fact]
    public void With_the_enemy_close_by_they_go_home_and_come_back_later()
    {
        var yard = new Yard();
        for (var i = 0; i < 300 && yard.Given.OfType<FortifyCommand>().FirstOrDefault() is null; i++) yard.Play(1);
        var work = yard.Given.OfType<FortifyCommand>().First();
        var place = (work.From + work.To) / 2;
        // Somebody who stands there and does not shoot.
        var enemy = yard.Simulation.AddSquad(1, SquadType.Medic, place + Vector2.Normalize(place - yard.Home) * 25, 0);
        var spotter = yard.Simulation.AddSquad(0, SquadType.Medic, place, 0);
        yard.Play(20);
        Assert.Contains(yard.Given.SkipWhile(command => command != (Command)work), command => command is MoveCommand move && move.Order.Target == yard.Home);
        Assert.NotNull(enemy);
        Assert.NotNull(spotter);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void In_front_of_an_outpost_they_dig_a_position_with_a_covered_way(bool hasPositions)
    {
        var yard = new Yard { HasPositions = hasPositions };
        var place = OutpostTests.Rooms(yard.Simulation, 0).First();
        yard.Simulation.Submit(0, new BuildCommand([yard.Engineers.Id], StructureKind.Outpost, place));
        for (var i = 0; i < 240 * Simulation.TicksPerSecond && !yard.Simulation.World.Operation!.Structures.Exists(structure => structure is { Kind: StructureKind.Outpost, Built: >= 1 }); i++) yard.Simulation.Step();
        yard.Play(420);

        var before = yard.Works.Where(work => work.Progress >= 1 && Vector2.Distance(new(work.X, work.Z), place) < 20).ToLookup(work => work.Kind);
        Assert.Equal(hasPositions, before[WorkKind.Trench].Count() >= 10 && before[WorkKind.Dugout].Count() >= 6);
        // It is done with one order, and nobody comes back to it.
        Assert.Equal(hasPositions ? 1 : 0, yard.Given.OfType<ActCommand>().Count(command => command.Deed == Deed.Entrench));
    }

    [Fact]
    public void The_easy_opponent_builds_no_obstacles()
    {
        Assert.False(Balance.Default.Opponents[BotLevel.Easy].Fortifies);
        Assert.True(Balance.Default.Opponents[BotLevel.Normal].Fortifies);
        Assert.True(Balance.Default.Opponents[BotLevel.Hard].Fortifies);
    }
}
