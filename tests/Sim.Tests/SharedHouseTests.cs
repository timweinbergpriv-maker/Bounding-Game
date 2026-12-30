using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>Several squads in one house share its windows and rooms instead of crowding into one corner.</summary>
public class SharedHouseTests
{
    private static (Simulation Simulation, Building House, List<Squad> Squads) Sent(int squads, int width = 14, float height = 4)
    {
        var map = new GameMap(220, 100);
        var house = Houses.Plan(120, 46, width, 8, height, -1, 0);
        map.AddBuilding(house);
        var simulation = new Simulation(map, 1);
        var own = new List<Squad>();
        for (var i = 0; i < squads; i++) own.Add(simulation.AddSquad(1, i == 1 ? SquadType.MachineGun : SquadType.Rifle, new(150, 40 + i * 10), MathF.PI));
        // One after the other, as a player sends them: each to the same spot in the house.
        foreach (var squad in own) simulation.Submit(1, new MoveCommand([squad.Id], new Order(new(120 + width / 2f, 50), MathF.PI)));
        return (simulation, house, own);
    }

    private static void Run(Simulation simulation, float seconds)
    {
        for (var tick = 0; tick < seconds * Simulation.TicksPerSecond; tick++) simulation.Step();
    }

    private static int WindowsManned(Simulation simulation, Building house) => house.Openings
        .Count(opening => opening is { Kind: OpeningKind.Window, Storey: 0 } && simulation.Soldiers.Any(man => man.Condition.IsConscious && man.Storey == 0
            && (int)man.Position.X == opening.X && (int)man.Position.Y == opening.Z));

    [Fact]
    public void A_second_squad_is_given_the_places_the_first_one_left_free()
    {
        var (simulation, house, squads) = Sent(3);
        simulation.Step();

        var places = squads.SelectMany(squad => squad.Members).Select(man => (simulation.Map.CellOf(man.OrderedPlace!.Value), man.OrderedStorey)).ToList();
        Assert.Equal(places.Count, places.Distinct().Count());
        Assert.All(squads.SelectMany(squad => squad.Members), man => Assert.Equal(house, simulation.Map.HouseAt(man.OrderedPlace!.Value)));
    }

    [Fact]
    public void Three_squads_in_one_house_man_its_windows_all_round_and_nobody_stands_in_anybody()
    {
        var (simulation, house, squads) = Sent(3);
        Run(simulation, 70);

        var men = squads.SelectMany(squad => squad.Members).ToList();
        Assert.All(men, man => Assert.Equal(house, simulation.Map.HouseAt(man.Position)));
        var windows = house.Openings.Count(opening => opening is { Kind: OpeningKind.Window, Storey: 0 });
        Assert.True(WindowsManned(simulation, house) >= windows - 3, $"Only {WindowsManned(simulation, house)} of {windows} windows are manned.");
        for (var i = 0; i < men.Count; i++)
            for (var j = i + 1; j < men.Count; j++)
                Assert.True(Vector2.Distance(men[i].Position, men[j].Position) >= 0.4f, $"{men[i].Id} and {men[j].Id} stand in each other at {men[i].Position}.");
        // Nobody shares a square metre with anybody either.
        Assert.Equal(men.Count, men.Select(man => simulation.Map.CellOf(man.Position)).Distinct().Count());
    }

    [Fact]
    public void With_an_upper_floor_nobody_is_left_standing_outside()
    {
        var (simulation, house, squads) = Sent(3, width: 9, height: 7);
        Run(simulation, 90);

        Assert.All(squads.SelectMany(squad => squad.Members), man => Assert.Equal(house, simulation.Map.HouseAt(man.Position)));
    }

    [Fact]
    public void Whoever_takes_over_a_window_drags_the_man_who_fell_there_aside()
    {
        var (simulation, house, squads) = Sent(1);
        Run(simulation, 60);
        var squad = squads[0];
        var fallen = squad.Members.First(man => man != squad.Leader && simulation.Map.IsPost((int)man.Position.X, (int)man.Position.Y)
            && house.Outward((int)man.Position.X, (int)man.Position.Y).X < 0);
        var window = fallen.Position;
        simulation.World.Combat.Strike(fallen, Wound.Critical);
        fallen.Condition.Bandage();
        // An enemy in front, so that the window is worth a man.
        simulation.AddSquad(0, SquadType.Rifle, new(60, 50), 0);
        var isTakenOver = false;
        for (var tick = 0; tick < 60 * Simulation.TicksPerSecond && !isTakenOver; tick++)
        {
            simulation.Step();
            isTakenOver = squad.Members.Any(man => man != fallen && man.Condition.IsConscious && Vector2.Distance(man.Position, window) < 0.3f);
        }
        Assert.True(isTakenOver, "Nobody took the window over.");
        Run(simulation, 3);

        var holder = squad.Members.Where(man => man != fallen && man.Condition.IsConscious).MinBy(man => Vector2.Distance(man.Position, window))!;
        Assert.True(Vector2.Distance(holder.Position, fallen.Position) >= 0.4f, $"The man at the window stands in the one who fell there: {holder.Position} and {fallen.Position}.");
        Assert.Equal(house, simulation.Map.HouseAt(fallen.Position));
    }
}
