using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>A man who knows where the enemy is but cannot fire there changes his position.</summary>
public class PositionTests
{
    private const int Runs = 40;

    /// <summary>A squad in line, the southern half of it behind a house that blocks the view of the enemy.</summary>
    private static (Simulation Simulation, Squad Squad) HalfBehindAHouse(int seed, Freedom freedom)
    {
        var map = new GameMap(160, 60);
        map.AddBuilding(new Building(40, 31, 5, 16, 5));
        map.Fill(116, 18, 1, 24, Terrain.LowWall);
        var simulation = new Simulation(map, (uint)seed);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(36, 30), 0);
        simulation.Submit(0, new MoveCommand([squad.Id], new Order(new(36, 30), 0, Formation.Line, Approach.Careful, freedom)));
        simulation.AddSquad(1, SquadType.Rifle, new(119, 30), MathF.PI);
        return (simulation, squad);
    }

    private static float ShareWhoFired(Freedom freedom)
    {
        int able = 0, fired = 0;
        Parallel.For(1, Runs + 1, seed =>
        {
            var (simulation, squad) = HalfBehindAHouse(seed, freedom);
            var shooters = new HashSet<int>();
            for (var tick = 0; tick < 45 * Simulation.TicksPerSecond; tick++)
            {
                simulation.Step();
                foreach (var simEvent in simulation.Events)
                    if (simEvent is ShotEvent shot) shooters.Add(shot.SoldierId);
            }
            // Only the men whom the house hid at the start are in question.
            var hidden = squad.Members.Where(m => m.Id >= 4 && m.Condition.IsConscious).ToList();
            Interlocked.Add(ref able, hidden.Count);
            Interlocked.Add(ref fired, hidden.Count(m => shooters.Contains(m.Id)));
        });
        return (float)fired / able;
    }

    [Fact]
    public void Men_behind_a_house_move_to_where_they_can_fire()
    {
        var share = ShareWhoFired(Freedom.Normal);
        Assert.True(share > 0.7f, $"Of the men behind the house, {share:P0} got to fire.");
    }

    [Fact]
    public void Ordered_to_keep_to_their_places_they_stay_behind_the_house()
    {
        var share = ShareWhoFired(Freedom.Tight);
        Assert.True(share < 0.3f, $"Of the men behind the house, {share:P0} fired although they were to stay.");
    }
}
