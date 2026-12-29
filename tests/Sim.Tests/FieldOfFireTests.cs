using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>What the player is shown about ranges and lines of fire is what his squads can really do.</summary>
public class FieldOfFireTests
{
    private static readonly float[] Eyes = Balance.Default.Postures.EyeHeights;
    private static readonly Vector2 Start = new(30, 50);

    [Fact]
    public void Every_weapon_is_known_with_its_range()
    {
        Assert.Equal([300], Ranges(SquadType.Rifle));
        Assert.Equal([400], Ranges(SquadType.MachineGun).Where(range => range > 300));
        Assert.Contains(450, Ranges(SquadType.Mortar));
        Assert.Contains(220, Ranges(SquadType.AntiTank));
        Assert.Contains(450, Ranges(SquadType.Tank));

        static List<float> Ranges(SquadType type)
        {
            var simulation = new Simulation(new GameMap(100, 100), 1);
            simulation.AddSquad(0, type, Start, 0);
            simulation.Step();
            return [.. FieldOfFire.ArmsOf(simulation.TakeSnapshot(0).Soldiers).Select(arm => arm.Range)];
        }
    }

    [Theory]
    [InlineData(100, FireLine.Free)]
    [InlineData(301, FireLine.TooFar)]
    public void Range_counts(int metres, FireLine expected) =>
        Assert.Equal(expected, FieldOfFire.Check(new GameMap(460, 100), Rifle, [Start], Eyes, Start + new Vector2(metres, 0)));

    [Fact]
    public void A_house_is_in_the_way_of_a_rifle_but_not_of_a_mortar()
    {
        var map = new GameMap(460, 100);
        map.AddBuilding(new Building(60, 35, 8, 30, 6));
        Vector2 target = new(130, 50);
        Assert.Equal(FireLine.Blocked, FieldOfFire.Check(map, Rifle, [Start], Eyes, target));
        Assert.Equal(FireLine.Free, FieldOfFire.Check(map, Rifle, [Start, new(100, 50)], Eyes, target));
        Assert.Equal(FireLine.Free, FieldOfFire.Check(map, Mortar, [Start], Eyes, target));
        Assert.Equal(FireLine.TooNear, FieldOfFire.Check(map, Mortar, [Start], Eyes, new(50, 50)));
    }

    [Fact]
    public void The_outline_stops_at_the_house_and_at_the_edge_of_the_land()
    {
        var map = new GameMap(460, 100);
        map.AddBuilding(new Building(60, 35, 8, 30, 6));
        var ends = FieldOfFire.Outline(map, Start, Eyes, 300, 4);
        Assert.InRange(ends[0].X, 50, 62);
        Assert.InRange(ends[1].Y, 90, 100);
        Assert.InRange(ends[2].X, 0, 6);
    }

    /// <summary>What is shown as free has to be accepted as an order, and what is not has to be refused.</summary>
    [Fact]
    public void It_agrees_with_what_a_squad_told_to_fire_does()
    {
        var map = VillageMatch.CreateMap();
        var random = new Random(4);
        int asked = 0, free = 0;
        while (asked < 150)
        {
            Vector2 place = new(random.Next(5, map.Width - 5) + 0.5f, random.Next(5, map.Depth - 5) + 0.5f), target = new(random.Next(5, map.Width - 5) + 0.5f, random.Next(5, map.Depth - 5) + 0.5f);
            if (!map.IsPassable(place) || map.HouseAt(place) is not null || !map.IsPassable(target)) continue;
            asked++;
            var simulation = new Simulation(map, 1);
            var squad = simulation.AddSquad(0, SquadType.Rifle, place, 0);
            simulation.Step();
            var men = simulation.TakeSnapshot(0).Soldiers;
            var line = FieldOfFire.Check(map, Rifle, [.. men.Select(man => man.Position)], Eyes, target);
            simulation.Submit(0, new ActCommand([squad.Id], Deed.Suppress, target));
            simulation.Step();
            var isRefused = simulation.TakeSnapshot(0).Squads[0].Trouble is not null;
            // Now and then a comrade stands in the line, which only the men themselves notice.
            if (line is FireLine.Free or FireLine.Hidden) free++;
            else Assert.True(isRefused, $"{place} -> {target}: {line}");
            if (line == FireLine.Free) Assert.False(isRefused, $"{place} -> {target}: {line}");
        }
        Assert.InRange(free, 15, asked - 15);
    }

    private static readonly Arm Rifle = new(WeaponType.Rifle, GearType.None, 0, 300);
    private static readonly Arm Mortar = new(null, GearType.Mortar, 60, 450);
}
