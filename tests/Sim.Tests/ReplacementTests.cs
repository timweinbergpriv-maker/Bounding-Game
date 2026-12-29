using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>Squads that have lost men get new ones: by lorry, at the base or an outpost, for supply.</summary>
public class ReplacementTests
{
    private static readonly OperationValues Rules = Balance.Default.Operation;
    private static readonly ReplacementValues Replacements = Rules.Replacements;

    private static void Run(Simulation simulation, float seconds)
    {
        for (var i = 0; i < seconds * Simulation.TicksPerSecond; i++) simulation.Step();
    }

    private static Squad SquadOf(Simulation simulation, int player, SquadType type) =>
        simulation.Squads.First(squad => squad.Player == player && squad.Type == type);

    private static int Alive(Squad squad) => squad.Members.Count(member => member.Condition.IsAlive);

    private static void Kill(Squad squad, params int[] numbers)
    {
        var random = new RandomStream(1, 0);
        foreach (var number in numbers) squad.Members[number].Condition.Suffer(Wound.Dead, random);
    }

    /// <summary>Puts every living man of the squad on free ground around the place at once, without the walk.</summary>
    private static void Put(Simulation simulation, Squad squad, Vector2 place)
    {
        var free = new Queue<Vector2>(Enumerable.Range(-4, 9).SelectMany(x => Enumerable.Range(-4, 9).Select(z => place + new Vector2(x * 1.5f, z * 1.5f)))
            .Where(simulation.Map.IsPassable).OrderBy(spot => Vector2.Distance(spot, place)));
        foreach (var member in squad.Members.Where(member => member.Condition.IsAlive))
        {
            member.Position = member.Destination = free.Dequeue();
            member.OrderedPlace = null;
        }
        simulation.Submit(squad.Player, new MoveCommand([squad.Id], new Order(squad.Centre, Freedom: Freedom.Tight, FireRule: FireRule.Hold)));
    }

    /// <summary>Runs until the squad is at full strength again and all its men are with it.</summary>
    private static bool IsFilled(Simulation simulation, Squad squad, float seconds)
    {
        var size = Balance.Default.Squads[squad.Type].Size;
        for (var tick = 0; tick < seconds * Simulation.TicksPerSecond; tick++)
        {
            if (Alive(squad) == size && !squad.Members.Any(member => member.IsAway)) return true;
            simulation.Step();
        }
        return false;
    }

    [Fact]
    public void A_squad_at_the_base_gets_new_men_by_lorry_and_pays_for_each()
    {
        var simulation = OperationTests.Quiet();
        var operation = simulation.World.Operation!;
        var side = operation.Sides[0];
        var rifles = SquadOf(simulation, 0, SquadType.Rifle);
        Assert.True(side.Base.DistanceTo(rifles.Centre) <= Rules.RefillRange, "The riflemen do not start at the base.");
        Kill(rifles, 2, 5);
        var before = rifles.Members.Count;
        Run(simulation, 2);
        Assert.Equal(2, simulation.TakeSnapshot(0).Operation!.Structures.Single(structure => structure.Kind == StructureKind.Base && structure.Player == 0).Wanted);
        Assert.Equal(0, simulation.TakeSnapshot(1).Operation!.Structures.Where(structure => structure.Player == 0).Sum(structure => structure.Wanted));

        var news = 0;
        var paid = false;
        for (var tick = 0; tick < 120 * Simulation.TicksPerSecond && rifles.Members.Count == before; tick++)
        {
            var supply = side.Supply;
            simulation.Step();
            news += simulation.Events.OfType<NewsEvent>().Count(told => told is { Player: 0, News: News.MenArrived });
            // The lorry unloads in the same step, so the supply goes up by its load and down by the men.
            if (rifles.Members.Count > before)
                paid = MathF.Abs(side.Supply - supply - (Rules.BaseInflow * Rules.TruckSeconds / 60 - 2 * Rules.Squads[SquadType.Rifle].Replacement)) < 0.5f;
        }
        Assert.Equal(before + 2, rifles.Members.Count);
        Assert.True(paid, "The two men were not paid for.");
        Assert.Equal(1, news);
        var joined = rifles.Members.Skip(before).ToList();
        Assert.All(joined, man => Assert.True(man is { IsAway: true, Experience: Experience.New }));
        // One for each fireteam that lost a man.
        Assert.Equal([0, 1], joined.Select(man => man.Fireteam).Order());

        Assert.True(IsFilled(simulation, rifles, 60), "The new men never reached their squad.");
        Assert.All(joined, man => Assert.True(Vector2.Distance(man.Position, rifles.Centre) < 20));
        Assert.Equal(0, side.Base.Wanted);
        // The lorry that brought them drives off the map again.
        Run(simulation, 1);
        Assert.Equal(before + 2, rifles.Members.Count);
    }

    [Fact]
    public void Away_from_the_base_and_from_outposts_nobody_comes()
    {
        var simulation = OperationTests.Quiet();
        var side = simulation.World.Operation!.Sides[0];
        var rifles = SquadOf(simulation, 0, SquadType.Rifle);
        Kill(rifles, 2, 5);
        var middle = new Vector2(simulation.Map.Width, simulation.Map.Depth) / 2;
        Put(simulation, rifles, side.Base.Outside(middle, Rules.RefillRange + 30));
        Run(simulation, 90);
        Assert.Equal(6, Alive(rifles));
        Assert.Equal(0, side.Base.Wanted);
    }

    [Fact]
    public void A_side_at_its_strength_gets_nobody()
    {
        var simulation = OperationTests.Quiet();
        var side = simulation.World.Operation!.Sides[0];
        var rifles = SquadOf(simulation, 0, SquadType.Rifle);
        var middle = new Vector2(simulation.Map.Width, simulation.Map.Depth) / 2;
        // More squads than the side can keep. They are complete, so they wait for nobody.
        var limit = side.MenLimit;
        while (simulation.Soldiers.Count(soldier => soldier.Squad.Player == 0 && soldier.Condition.IsAlive) < limit + 2)
            simulation.AddSquad(0, SquadType.Rifle, side.Base.Outside(middle, 10), 0);
        Kill(rifles, 2, 5);
        Run(simulation, 90);
        Assert.Equal(limit, side.MenLimit);
        Assert.Equal(6, Alive(rifles));
        Assert.Equal(2, side.Base.Wanted);
    }

    [Fact]
    public void Without_supply_nobody_comes()
    {
        var simulation = OperationTests.Quiet();
        var side = simulation.World.Operation!.Sides[0];
        var rifles = SquadOf(simulation, 0, SquadType.Rifle);
        Kill(rifles, 2, 5);
        for (var tick = 0; tick < 90 * Simulation.TicksPerSecond; tick++)
        {
            // One lorry brings less than a man costs.
            side.Supply = MathF.Min(side.Supply, Rules.Squads[SquadType.Rifle].Replacement - Rules.BaseInflow * Rules.TruckSeconds / 60 - 1);
            simulation.Step();
        }
        Assert.Equal(6, Alive(rifles));
    }

    [Fact]
    public void A_lorry_brings_only_so_many_and_the_next_one_the_rest()
    {
        var simulation = OperationTests.Quiet();
        var rifles = SquadOf(simulation, 0, SquadType.Rifle);
        Kill(rifles, 1, 2, 3, 5, 6, 7);
        var before = rifles.Members.Count;
        var steps = new List<int>();
        for (var tick = 0; tick < 150 * Simulation.TicksPerSecond && Alive(rifles) < 8; tick++)
        {
            var had = rifles.Members.Count;
            simulation.Step();
            if (rifles.Members.Count > had) steps.Add(rifles.Members.Count - had);
        }
        Assert.Equal([Replacements.PerLorry, 6 - Replacements.PerLorry], steps);
        Assert.Equal(before + 6, rifles.Members.Count);
    }

    [Fact]
    public void Whoever_replaces_the_gunner_gets_the_weapon_of_the_squad()
    {
        var simulation = OperationTests.Quiet();
        var side = simulation.World.Operation!.Sides[0];
        var middle = new Vector2(simulation.Map.Width, simulation.Map.Depth) / 2;
        var place = side.Base.Outside(middle, 8);
        var gunners = simulation.AddSquad(0, SquadType.MachineGun, place, 0);
        var crew = simulation.AddSquad(0, SquadType.AntiTank, place + new Vector2(0, 6), 0);
        Put(simulation, gunners, place);
        Put(simulation, crew, place + new Vector2(0, 8));
        Assert.Equal(WeaponType.MachineGun, gunners.Members[1].Weapon.Type);
        Assert.NotNull(crew.Members[1].Gear);
        Kill(gunners, 1);
        Kill(crew, 2);

        Assert.True(IsFilled(simulation, gunners, 120), "Nobody came for the machine gun.");
        Assert.True(IsFilled(simulation, crew, 120), "Nobody came for the launcher crew.");
        Assert.Equal(WeaponType.MachineGun, gunners.Members[^1].Weapon.Type);
        // The launcher is still carried, so its crew gets a rifleman.
        Assert.Equal(WeaponType.Rifle, crew.Members[^1].Weapon.Type);
        Assert.Null(crew.Members[^1].Gear);
    }

    [Fact]
    public void The_crew_of_a_vehicle_is_not_filled_up()
    {
        var simulation = OperationTests.Quiet();
        var side = simulation.World.Operation!.Sides[0];
        var middle = new Vector2(simulation.Map.Width, simulation.Map.Depth) / 2;
        var tank = simulation.AddSquad(0, SquadType.Tank, side.Base.Outside(middle, 12), 0);
        Kill(tank, 3);
        Run(simulation, 90);
        Assert.Equal(3, Alive(tank));
        Assert.Equal(0, side.Base.Wanted);
    }

    [Fact]
    public void A_lorry_drives_on_to_an_outpost_where_men_are_waited_for_and_then_off_the_map()
    {
        var (simulation, outpost) = OutpostTests.WithOutpost();
        var operation = simulation.World.Operation!;
        var side = operation.Sides[0];
        var rifles = SquadOf(simulation, 0, SquadType.Rifle);
        Put(simulation, rifles, outpost.Outside(side.Base.Centre, -8 - outpost.Depth));
        Assert.True(outpost.DistanceTo(rifles.Centre) <= Rules.Outpost.Range, "The riflemen do not stand at the outpost.");
        Assert.True(side.Base.DistanceTo(rifles.Centre) > Rules.RefillRange, "The riflemen still stand at the base.");
        Kill(rifles, 2, 5);
        // Even a full outpost is driven to for them.
        outpost.Stock = Rules.Outpost.Stock;
        Run(simulation, 2);
        Assert.Equal(2, outpost.Wanted);

        Truck? truck = null;
        for (var tick = 0; tick < 150 * Simulation.TicksPerSecond && truck is null; tick++)
        {
            simulation.Step();
            truck = operation.Trucks.FirstOrDefault(one => one.Outpost == outpost.Id);
        }
        Assert.NotNull(truck);
        Assert.True(truck.Seats >= 2, "The lorry has no room for them.");

        Assert.True(IsFilled(simulation, rifles, 240), "The men never arrived at the outpost.");
        Assert.All(rifles.Members.TakeLast(2), man => Assert.Equal(Experience.New, man.Experience));
        // It does not stay or vanish at the outpost: it leaves by the edge of the map.
        var left = false;
        for (var tick = 0; tick < 240 * Simulation.TicksPerSecond && !left; tick++)
        {
            simulation.Step();
            left = !operation.Trucks.Contains(truck);
            if (!left) Assert.False(truck.IsWreck);
        }
        Assert.True(left, "The lorry never left.");
        Assert.True(Vector2.Distance(truck.Position, SupplyRoads.Of(simulation.Map).Points[side.Entry]) < 1, "The lorry vanished on the way.");
    }

    [Fact]
    public void A_match_with_new_men_on_their_way_is_saved()
    {
        var simulation = OperationTests.Quiet();
        var rifles = SquadOf(simulation, 0, SquadType.Rifle);
        Kill(rifles, 2, 5);
        var original = new LocalSession(simulation, 0);
        for (var tick = 0; tick < 120 * Simulation.TicksPerSecond && !rifles.Members.Any(member => member.IsAway); tick++) original.Advance(Simulation.TickSeconds);
        Assert.Contains(rifles.Members, member => member.IsAway);

        using var file = new MemoryStream();
        original.Save(file, "Ersatz", new DateTime(2026, 12, 29, 12, 0, 0));
        file.Position = 0;
        var loaded = LocalSession.Load(file).Session;
        for (var tick = 0; tick < 40 * Simulation.TicksPerSecond; tick++)
        {
            original.Advance(Simulation.TickSeconds);
            loaded.Advance(Simulation.TickSeconds);
        }
        var (now, then) = (original.Current, loaded.Current);
        Assert.Equal(now.Soldiers.Count(man => man.Player == 0), then.Soldiers.Count(man => man.Player == 0));
        Assert.Equal(now.Soldiers.Select(man => man.Position), then.Soldiers.Select(man => man.Position));
        Assert.Equal(now.Operation!.Supply, then.Operation!.Supply);
    }
}
