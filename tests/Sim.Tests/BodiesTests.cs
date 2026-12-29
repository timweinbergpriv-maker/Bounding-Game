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

    /// <summary>How far men who stand so far beside it are thrown, over many matches, by those who fall.</summary>
    private static List<Vector2> Thrown(Explosive explosive, Vector2 beside, Action<GameMap>? build = null, Stance stance = Stance.Standing)
    {
        List<Vector2> ways = [];
        for (var seed = 1u; seed <= 40; seed++)
        {
            var map = new GameMap(60, 60);
            build?.Invoke(map);
            var simulation = new Simulation(map, seed);
            var man = simulation.AddSquad(0, SquadType.MachineGun, new(10, 10), 0).Members[0];
            var place = new Vector2(30.5f, 30.5f);
            (man.Position, man.Stance) = (place + beside, stance);
            simulation.World.Grenades.Burst(place, explosive, 1);
            if (man.Condition.IsConscious) continue;
            Assert.True(map.IsPassable(man.Position), man.Position.ToString());
            ways.Add(man.Position - place - beside);
        }
        Assert.NotEmpty(ways);
        return ways;
    }

    [Theory]
    [InlineData(Explosive.HandGrenade, 0.8f, 1.2f)]
    [InlineData(Explosive.DroneCharge, 0.8f, 1.2f)]
    [InlineData(Explosive.MortarBomb, 1.6f, 2.3f)]
    [InlineData(Explosive.Shell, 3, 4)]
    public void Whoever_falls_to_an_explosion_is_thrown_away_from_it(Explosive explosive, float least, float most)
    {
        Assert.All(Thrown(explosive, new(1, 0)), way =>
        {
            Assert.InRange(way.X, least, most);
            Assert.Equal(0, way.Y, 2);
        });
    }

    [Fact]
    public void Farther_off_or_lying_flat_nobody_flies_as_far()
    {
        var near = Thrown(Explosive.Shell, new(1, 0))[0].X;
        Assert.InRange(Thrown(Explosive.Shell, new(15, 0))[0].X, 1, near - 1);
        Assert.InRange(Thrown(Explosive.Shell, new(1, 0), stance: Stance.Prone)[0].X, 1, near - 1);
    }

    [Theory]
    [InlineData(Terrain.Building)]
    [InlineData(Terrain.LowWall)]
    [InlineData(Terrain.Water)]
    public void A_wall_or_water_stops_whoever_is_thrown_at_it(Terrain terrain)
    {
        // The wall is far enough from the shell to be still there, and on its far side for the man.
        Assert.All(Thrown(Explosive.MortarBomb, new(1.5f, 0), map => map.Fill(33, 20, 2, 20, terrain)), way => Assert.InRange(way.X, 0, 1.01f));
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
