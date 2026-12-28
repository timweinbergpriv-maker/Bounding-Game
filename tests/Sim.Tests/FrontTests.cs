using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>A squad that holds a place turns to an enemy who comes from its side.</summary>
public class FrontTests
{
    private const int Runs = 40;

    /// <summary>A squad in line looking east, and an enemy squad that halts a good way off in the given direction.</summary>
    private static (Simulation Simulation, Squad Squad, Squad Enemy) Held(int seed, Vector2 enemyFrom, Freedom freedom)
    {
        var simulation = new Simulation(new GameMap(200, 200), (uint)seed);
        var place = new Vector2(100, 100);
        var squad = simulation.AddSquad(0, SquadType.Rifle, place, 0);
        simulation.Submit(0, new MoveCommand([squad.Id], new Order(place, 0, Formation.Line, Approach.Careful, freedom)));
        var enemy = simulation.AddSquad(1, SquadType.Rifle, place + enemyFrom, Formations.Facing(-enemyFrom));
        return (simulation, squad, enemy);
    }

    /// <summary>
    /// How wide the places of the men who can still fight lie across the direction to the enemy, and
    /// how deep along it. Under this fire not everyone gets to his place, so it is the places that count.
    /// </summary>
    private static (float Width, float Depth) Extent(Squad squad, Vector2 towardsEnemy)
    {
        var towards = Vector2.Normalize(towardsEnemy);
        var across = new Vector2(-towards.Y, towards.X);
        var places = squad.Fit.Where(m => m.Condition.Wound < Wound.Severe).Select(m => m.OrderedPlace ?? m.Position).ToList();
        if (places.Count < 2) return (1, 0);
        return (places.Max(p => Vector2.Dot(p, across)) - places.Min(p => Vector2.Dot(p, across)),
            places.Max(p => Vector2.Dot(p, towards)) - places.Min(p => Vector2.Dot(p, towards)));
    }

    private static bool HasCalledFront(Simulation simulation) =>
        simulation.Events.Any(e => e is CallEvent call && call.Text.Contains("Front"));

    [Fact]
    public void Attacked_from_the_side_a_squad_forms_a_line_across()
    {
        int turned = 0, across = 0;
        Parallel.For(1, Runs + 1, seed =>
        {
            var (simulation, squad, _) = Held(seed, new Vector2(0, 85), Freedom.Normal);
            for (var tick = 0; tick < 25 * Simulation.TicksPerSecond; tick++)
            {
                simulation.Step();
                if (!HasCalledFront(simulation)) continue;
                Interlocked.Increment(ref turned);
                var (width, depth) = Extent(squad, new Vector2(0, 1));
                if (width > depth) Interlocked.Increment(ref across);
                break;
            }
        });
        Assert.True(turned >= 0.9 * Runs, $"The leader had the squad turn in {turned} of {Runs} battles.");
        Assert.True(across >= 0.9 * Runs, $"The new places lay across in {across} of {Runs} battles.");
    }

    [Fact]
    public void Attacked_from_the_front_a_squad_stays_as_it_is()
    {
        Parallel.For(1, Runs + 1, seed =>
        {
            var (simulation, _, _) = Held(seed, new Vector2(85, 0), Freedom.Normal);
            for (var tick = 0; tick < 25 * Simulation.TicksPerSecond; tick++)
            {
                simulation.Step();
                Assert.False(HasCalledFront(simulation));
            }
        });
    }

    [Fact]
    public void Ordered_to_keep_to_its_places_a_squad_does_not_turn()
    {
        Parallel.For(1, Runs + 1, seed =>
        {
            var (simulation, _, _) = Held(seed, new Vector2(0, 85), Freedom.Tight);
            for (var tick = 0; tick < 25 * Simulation.TicksPerSecond; tick++)
            {
                simulation.Step();
                Assert.False(HasCalledFront(simulation));
            }
        });
    }

    [Fact]
    public void A_squad_on_its_way_does_not_turn_but_attacks_as_before()
    {
        Parallel.For(1, Runs + 1, seed =>
        {
            var simulation = new Simulation(new GameMap(200, 120), (uint)seed);
            var squad = simulation.AddSquad(0, SquadType.Rifle, new(30, 60), 0);
            simulation.AddSquad(1, SquadType.Rifle, new(150, 60), MathF.PI);
            simulation.Submit(0, new MoveCommand([squad.Id], new Order(new(150, 60), 0, Formation.Column)));
            for (var tick = 0; tick < 40 * Simulation.TicksPerSecond; tick++)
            {
                simulation.Step();
                Assert.False(HasCalledFront(simulation));
            }
        });
    }
}
