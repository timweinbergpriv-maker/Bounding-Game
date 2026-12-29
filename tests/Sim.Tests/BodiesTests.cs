using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>The men take up room: nobody stands, kneels or lies in another one.</summary>
public class BodiesTests
{
    private static void Run(Simulation simulation, float seconds)
    {
        for (var i = 0; i < seconds * Simulation.TicksPerSecond; i++) simulation.Step();
    }

    private static (Simulation Simulation, Soldier One, Soldier Other) TwoMen(GameMap? map = null)
    {
        var simulation = new Simulation(map ?? new GameMap(60, 60), 1);
        var squad = simulation.AddSquad(0, SquadType.MachineGun, new(30, 30), 0);
        squad.Members[2].Position = new(50, 50);
        return (simulation, squad.Members[0], squad.Members[1]);
    }

    [Fact]
    public void Two_men_on_the_same_spot_end_up_side_by_side()
    {
        var (simulation, one, other) = TwoMen();
        one.Position = other.Position = new(30.3f, 30.3f);
        Run(simulation, 2);
        Assert.InRange(Vector2.Distance(one.Position, other.Position), 0.45f, 1.5f);
    }

    [Fact]
    public void Nobody_lies_across_the_legs_of_another()
    {
        var (simulation, one, other) = TwoMen();
        foreach (var man in new[] { one, other }) simulation.World.Combat.Strike(man, Wound.Critical);
        (one.Position, one.Facing) = (new(30, 30), 0);
        (other.Position, other.Facing) = (new(30.3f, 30.1f), 0);
        Run(simulation, 2);
        // They lie side by side, facing the same way.
        Assert.True(MathF.Abs(one.Position.Y - other.Position.Y) > 0.4f, $"{one.Position} {other.Position}");
    }

    [Fact]
    public void Nobody_is_pushed_through_a_wall()
    {
        var map = new GameMap(60, 60);
        map.Fill(20, 28, 20, 2, Terrain.Building);
        var (simulation, one, other) = TwoMen(map);
        (one.Position, other.Position) = (new(30.5f, 30.05f), new(30.5f, 30.1f));
        Run(simulation, 2);
        Assert.All(new[] { one, other }, man => Assert.True(map.IsPassable(man.Position), man.Position.ToString()));
        Assert.True(Vector2.Distance(one.Position, other.Position) > 0.45f);
    }

    [Fact]
    public void In_a_whole_battle_hardly_anybody_stands_in_another()
    {
        var simulation = VillageMatch.Create(5);
        int close = 0, all = 0;
        for (var second = 0; second < 240; second++)
        {
            Run(simulation, 1);
            var still = simulation.Soldiers.Where(man => man.Condition.IsConscious && man.Vehicle is null && man.Velocity.Length() < 0.1f && man.Rescuer is null).ToList();
            all += still.Count;
            for (var i = 0; i < still.Count; i++)
                for (var j = i + 1; j < still.Count; j++)
                    if (still[i].Storey == still[j].Storey && Vector2.Distance(still[i].Position, still[j].Position) < 0.35f) close++;
        }
        Assert.True(close * 200 < all, $"{close} pairs among {all} men standing still.");
    }
}
