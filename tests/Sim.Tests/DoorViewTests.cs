using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>
/// An open door that looks at the enemy lets him see into the house down to the floor. The wall beside
/// it covers nobody in that view, so no man picks a place there and none changes his place across it.
/// </summary>
public class DoorViewTests
{
    /// <summary>
    /// What the men of a squad in a house do in a fight of a minute and a half against a squad that looks in
    /// through the door from the south-west: how often one changes his place, how often to a place the enemy
    /// sees down to the floor, and how often on a way that leads through that view.
    /// </summary>
    private static (int Shifts, int IntoView, int AcrossView) Fight(uint seed)
    {
        var map = new GameMap(140, 90);
        var house = Houses.Plan(90, 30, 9, 8, 4, -1, 0);
        map.AddBuilding(house);
        var simulation = new Simulation(map, seed);
        var defenders = simulation.AddSquad(1, SquadType.Rifle, new(86, 34), MathF.PI);
        simulation.Submit(1, new MoveCommand([defenders.Id], new Order(new(94, 34), MathF.PI, Formation.Line, Approach.Fast)));
        for (var i = 0; i < 30 * Simulation.TicksPerSecond; i++) simulation.Step();
        var enemy = simulation.AddSquad(0, SquadType.Rifle, new(35, 62), 0);

        var (shifts, intoView, acrossView) = (0, 0, 0);
        var underWay = new Dictionary<int, Vector2>();
        for (var i = 0; i < 90 * Simulation.TicksPerSecond; i++)
        {
            simulation.Step();
            foreach (var man in defenders.Fit)
            {
                var isShifting = man.Action is MoveAction { Kind: ActionKind.TakeCover } && man.Storey == 0 && map.HouseAt(man.Position) == house;
                if (!isShifting)
                {
                    underWay.Remove(man.Id);
                    continue;
                }
                if (underWay.TryGetValue(man.Id, out var known) && known == man.Destination) continue;
                underWay[man.Id] = man.Destination;
                shifts++;
                if (IsSeen(man.Destination)) intoView++;
                // Who is in that view already may take any way out of it.
                var way = man.Destination - man.Position;
                for (var step = 1f; step < way.Length() - 0.5f && !IsSeen(man.Position); step++)
                {
                    if (!IsSeen(man.Position + way * (step / way.Length()))) continue;
                    acrossView++;
                    break;
                }
            }
        }
        return (shifts, intoView, acrossView);

        // Whether one of the enemies outside sees a man who lies at this place in the house.
        bool IsSeen(Vector2 place)
        {
            var lying = new Vector3(place.X, map.HeightAt(place) + 0.3f, place.Y);
            return enemy.Fit.Any(other => map.HouseAt(other.Position) is null
                && Trace.Reach(map, lying, new Vector3(other.Position.X, map.HeightAt(other.Position) + 1, other.Position.Y), () => true) > 0.97f);
        }
    }

    [Fact]
    public void In_a_house_nobody_picks_a_place_the_enemy_sees_through_the_open_door()
    {
        var fights = new uint[] { 1, 2, 4 }.Select(Fight).ToList();

        Assert.True(fights.Sum(fight => fight.Shifts) >= 6, "Die Leute wechseln im Haus weiter ihre Plätze.");
        Assert.Equal(0, fights.Sum(fight => fight.IntoView));
    }

    [Fact]
    public void In_a_house_nobody_changes_his_place_across_the_enemys_view_through_the_open_door()
    {
        var fights = new uint[] { 1, 2, 4 }.Select(Fight).ToList();

        Assert.Equal(0, fights.Sum(fight => fight.AcrossView));
    }
}
