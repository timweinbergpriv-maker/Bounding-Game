using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

public class DestructionTests
{
    /// <summary>One house with its front to the south in the middle of a meadow.</summary>
    private static (Simulation Simulation, Building House) Meadow()
    {
        var map = new GameMap(80, 80);
        var house = Houses.Plan(35, 35, 10, 8, 6, 0, 1);
        map.AddBuilding(house);
        return (new Simulation(map, 7) { AllowsTrials = true }, house);
    }

    private static Vector2 Middle(Building house) => new(house.X + house.Width / 2f, house.Z + house.Depth / 2f);

    private static void Shell(Simulation simulation, Vector2 place)
    {
        simulation.Submit(0, new TrialShellCommand(place));
        simulation.Step();
    }

    private static int BringDown(Simulation simulation, Building house)
    {
        var shells = 0;
        for (; house.Condition != HouseCondition.Ruin; shells++) Shell(simulation, Middle(house));
        return shells;
    }

    [Fact]
    public void A_house_starts_sound_and_goes_through_every_state()
    {
        var (simulation, house) = Meadow();
        Assert.Equal(HouseCondition.Intact, house.Condition);
        var seen = new List<HouseCondition>();
        for (var i = 0; i < 400 && house.Condition != HouseCondition.Ruin; i++)
        {
            simulation.World.Grenades.Burst(Middle(house), Explosive.HandGrenade, 0);
            if (seen.LastOrDefault() != house.Condition) seen.Add(house.Condition);
        }
        Assert.Equal([HouseCondition.Damaged, HouseCondition.Shattered, HouseCondition.Ruin], seen);
    }

    [Fact]
    public void A_few_shells_bring_a_house_down_but_a_few_hand_grenades_do_not()
    {
        var (simulation, house) = Meadow();
        for (var i = 0; i < 4; i++) simulation.World.Grenades.Burst(Middle(house), Explosive.HandGrenade, 0);
        Assert.Equal(HouseCondition.Intact, house.Condition);
        Assert.InRange(BringDown(simulation, house), 2, 4);
    }

    [Fact]
    public void A_ruin_is_no_house_any_more()
    {
        var (simulation, house) = Meadow();
        BringDown(simulation, house);
        var map = simulation.Map;
        for (var z = house.Z; z < house.Z + house.Depth; z++)
        {
            for (var x = house.X; x < house.X + house.Width; x++)
            {
                Assert.True(map[x, z] is Terrain.Rubble or Terrain.Stump);
                Assert.Null(map.HouseAt(x, z));
                Assert.Null(map.GapsAt(x, z));
                Assert.True(map.IsPassable(x, z));
            }
        }
        // One can look across it now, but a man lying in it is still covered.
        var (from, to) = (new Vector3(20, 1.5f, 39.5f), new Vector3(60, 1.5f, 39.5f));
        Assert.True(Trace.Visibility(map, from, to) > 0.9f);
        var middle = map.CellOf(Middle(house));
        Assert.True(simulation.World.Cover.Protection(middle, new Vector2(1, 0), Stance.Prone) > 80);
        Assert.True(simulation.World.Cover.Protection(middle, new Vector2(1, 0), Stance.Standing) < 50);
        Assert.NotNull(new Pathfinder(map).FindPath(new(30, 39), Middle(house)));
    }

    [Fact]
    public void A_shell_in_front_of_a_wall_opens_a_way_in()
    {
        var (simulation, house) = Meadow();
        var map = simulation.Map;
        Shell(simulation, new(house.X - 1.5f, house.Z + 3.5f));
        var breach = house.Openings.First(o => o.Kind == OpeningKind.Breach);
        Assert.Equal(house.X, breach.X);
        Assert.Equal(Terrain.Breach, map[breach.X, breach.Z]);
        Assert.NotEqual(HouseCondition.Ruin, house.Condition);

        // Straight through the hole, for a man as for a bullet.
        var path = new Pathfinder(map).FindPath(new(house.X - 3, breach.Z + 0.5f), new(house.X + 1.5f, breach.Z + 0.5f));
        Assert.NotNull(path);
        Assert.True(path.Count <= 3);
        var height = map.SurfaceAt(new(house.X, breach.Z)) + 1.2f;
        Assert.Equal(1, Trace.Reach(map, new(house.X - 4, height, breach.Z + 0.5f), new(house.X + 1.5f, height, breach.Z + 0.5f), () => false));
        // The far side of the house has not lost a wall.
        Assert.DoesNotContain(house.Openings, o => o.Kind == OpeningKind.Breach && o.X == house.X + house.Width - 1);
    }

    [Fact]
    public void Men_inside_are_hurt_when_the_house_falls_and_the_rest_fight_on_in_the_rubble()
    {
        int hurt = 0, men = 0;
        for (var seed = 0u; seed < 20; seed++)
        {
            var map = new GameMap(80, 80);
            var house = Houses.Plan(35, 35, 10, 8, 6, 0, 1);
            map.AddBuilding(house);
            var simulation = new Simulation(map, seed);
            var squad = simulation.AddSquad(0, SquadType.Rifle, new(39, 50), 0);
            simulation.Submit(0, new MoveCommand([squad.Id], new Order(Middle(house), MathF.PI / 2)));
            for (var i = 0; i < 40 * Simulation.TicksPerSecond; i++) simulation.Step();
            Assert.True(squad.Members.Count(m => house.Contains(m.Position)) >= 6);

            // As if it had been hit from outside again and again.
            house.Damage = 0.9999f;
            simulation.World.Grenades.Burst(new(house.X - 1, house.Z - 1), Explosive.HandGrenade, 1);
            Assert.Equal(HouseCondition.Ruin, house.Condition);
            Assert.Contains(simulation.Events, e => e is RadioEvent { Text: "Das Haus ist eingestürzt!" } || squad.Leader is null || !squad.Leader.Condition.IsConscious);
            men += squad.Members.Count;
            hurt += squad.Members.Count(m => m.Condition.Wound >= Wound.Severe);
            for (var i = 0; i < 30 * Simulation.TicksPerSecond; i++) simulation.Step();
        }
        Assert.InRange(hurt / (float)men, 0.55f, 0.95f);
    }

    [Theory]
    [InlineData(Terrain.LowWall, Terrain.Rubble)]
    [InlineData(Terrain.Hedge, Terrain.Grass)]
    [InlineData(Terrain.Tree, Terrain.FallenTree)]
    [InlineData(Terrain.Sandbags, Terrain.Grass)]
    public void Everything_that_stands_can_be_blown_away(Terrain before, Terrain after)
    {
        var map = new GameMap(60, 60);
        for (var z = 20; z < 40; z++) map.Set(30, z, before);
        var simulation = new Simulation(map, 1) { AllowsTrials = true };
        Shell(simulation, new(28.5f, 30.5f));
        Assert.Equal(after, map[30, 30]);
        Assert.Equal(before, map[30, 21]);
    }

    [Fact]
    public void Each_side_knows_only_the_damage_it_has_seen()
    {
        var (simulation, house) = Meadow();
        simulation.AddSquad(0, SquadType.Rifle, new(39, 65), -MathF.PI / 2);
        BringDown(simulation, house);
        for (var i = 0; i < 40; i++) simulation.Step();
        Assert.Contains(new WreckState(house.X, house.Z, WreckKind.House, 1), simulation.TakeSnapshot(0).Wrecks);
        Assert.Empty(simulation.TakeSnapshot(1).Wrecks);
    }

    [Fact]
    public void Shells_wear_down_the_buildings_of_a_base_but_never_the_base_itself()
    {
        var simulation = new Simulation(VillageMatch.CreateMap(), 1) { AllowsTrials = true };
        simulation.BeginOperation();
        var home = simulation.World.Operation!.Sides[0].Base;
        var place = Enumerable.Range(0, 600).Select(i => home.Centre + (8 + i / 24) * Formations.Direction(i * MathF.Tau / 24))
            .First(place => simulation.CanBuild(0, StructureKind.Barracks, place));
        simulation.Submit(0, new BuildCommand([], StructureKind.Barracks, place));
        simulation.Step();
        var barracks = simulation.World.Operation.Structures.Single(structure => structure is { Player: 0, Kind: StructureKind.Barracks });
        barracks.Built = 1;
        barracks.HasStood = true;

        Shell(simulation, barracks.Centre);
        Assert.InRange(barracks.Built, 0.2f, 0.95f);
        Assert.True(simulation.TakeSnapshot(0).Operation!.Structures.Single(structure => structure.Id == barracks.Id).IsDamaged);
        for (var i = 0; i < 10; i++) Shell(simulation, barracks.Centre);
        Assert.DoesNotContain(barracks, simulation.World.Operation.Structures);

        for (var i = 0; i < 20; i++) Shell(simulation, home.Centre);
        Assert.Contains(home, simulation.World.Operation.Structures);
        Assert.Equal(-1, simulation.World.Operation.Winner);
    }

    [Fact]
    public void Whoever_tries_out_a_shell_sees_what_it_did()
    {
        var (simulation, house) = Meadow();
        Shell(simulation, Middle(house));
        Assert.NotEmpty(simulation.TakeSnapshot(0).Wrecks);
        Assert.Empty(simulation.TakeSnapshot(1).Wrecks);
    }

    [Fact]
    public void The_map_of_a_guest_ends_up_the_same()
    {
        var simulation = VillageMatch.Create(1);
        simulation.AllowsTrials = true;
        Shell(simulation, new(83, 86));
        Shell(simulation, new(68.5f, 84));
        foreach (var house in simulation.Map.Buildings.Take(1)) BringDown(simulation, house);
        var guest = VillageMatch.CreateMap();
        foreach (var (number, house) in simulation.Map.Buildings.Index())
            guest.Show(new WreckState(house.X, house.Z, WreckKind.House, house.Damage));
        for (var z = 0; z < guest.Depth; z++)
            for (var x = 0; x < guest.Width; x++)
                if (guest[x, z] != simulation.Map[x, z]) guest.Show(new WreckState(x, z, WreckKind.Cell, 1));
        for (var z = 0; z < guest.Depth; z++)
        {
            for (var x = 0; x < guest.Width; x++)
            {
                Assert.Equal(simulation.Map[x, z], guest[x, z]);
                Assert.Equal(simulation.Map.ObstacleHeight(x, z), guest.ObstacleHeight(x, z));
            }
        }
    }

    [Fact]
    public void Shells_come_down_only_where_trials_are_allowed()
    {
        var (simulation, house) = Meadow();
        simulation.AllowsTrials = false;
        Shell(simulation, Middle(house));
        Assert.Equal(0, house.Damage);
    }

    [Fact]
    public void Damage_is_saved_with_the_match()
    {
        var (simulation, house) = Meadow();
        simulation.AddSquad(0, SquadType.Rifle, new(39, 65), -MathF.PI / 2);
        var session = new LocalSession(simulation, 0);
        session.Send(new TrialShellCommand(new(house.X - 1.5f, house.Z + 3.5f)));
        for (var i = 0; i < 40; i++) session.Advance(Simulation.TickSeconds);
        using var file = new MemoryStream();
        session.Save(file, "Test", new DateTime(2026, 12, 28), "");
        var loaded = LocalSession.Load(new MemoryStream(file.ToArray())).Session;
        Assert.Equal(simulation.Map.Buildings, loaded.Map.Buildings);
        Assert.NotEmpty(loaded.Current.Wrecks);
        Assert.Equal(session.Current.Wrecks, loaded.Current.Wrecks);

        // Both have to break the same things at the next hit.
        foreach (var match in new[] { session, loaded })
        {
            match.Send(new TrialShellCommand(Middle(house)));
            for (var i = 0; i < 40; i++) match.Advance(Simulation.TickSeconds);
        }
        Assert.Equal(session.Current.Wrecks, loaded.Current.Wrecks);
    }
}
