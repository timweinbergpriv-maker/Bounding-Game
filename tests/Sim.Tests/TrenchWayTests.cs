using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>Trenches as covered ways: who has reason to keep his head down walks in them, as long as that is no great detour.</summary>
public class TrenchWayTests
{
    /// <summary>
    /// Marches a squad 44 metres east past a trench that runs beside the straight line, and says
    /// which share of the middle of the way its men spent down in the trench.
    /// </summary>
    private static float ShareInTrench(int trenchRow, bool isShelled, uint seed = 1)
    {
        var simulation = new Simulation(new GameMap(120, 80), seed);
        for (var x = 40; x <= 80; x++) simulation.World.Works.Raise(0, WorkKind.Trench, new(x + 0.5f, trenchRow + 0.5f));
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(34, 30), MathF.PI / 2);
        simulation.Submit(0, new MoveCommand([squad.Id], new Order(new(86, 30), MathF.PI / 2, Formation.Column)));
        int inTrench = 0, onTheWay = 0;
        for (var tick = 0; tick < 90 * Simulation.TicksPerSecond; tick++)
        {
            // A mortar bomb every ten seconds, out of harm's way but close enough to be a warning.
            if (isShelled && tick % (10 * Simulation.TicksPerSecond) == 0 && squad.Leader is { } leader)
                simulation.World.Grenades.Burst(new(leader.Position.X, 4), Explosive.MortarBomb, 1);
            simulation.Step();
            foreach (var man in squad.Members.Where(man => man.Position.X is > 46 and < 74))
            {
                onTheWay++;
                if (simulation.Map.DugAt((int)man.Position.X, (int)man.Position.Y) > 1) inTrench++;
            }
        }
        Assert.All(squad.Members, man => Assert.True(man.Position.X > 76, $"{man.Position}"));
        return (float)inTrench / onTheWay;
    }

    [Fact]
    public void Shelled_the_men_take_the_trench_beside_their_way()
    {
        var share = ShareInTrench(trenchRow: 35, isShelled: true);
        Assert.True(share > 0.85f, $"{share}");
    }

    [Fact]
    public void Without_a_reason_they_walk_straight()
    {
        var share = ShareInTrench(trenchRow: 35, isShelled: false);
        Assert.True(share < 0.1f, $"{share}");
    }

    [Fact]
    public void A_trench_far_off_the_way_is_not_worth_the_detour()
    {
        var share = ShareInTrench(trenchRow: 58, isShelled: true);
        Assert.True(share < 0.05f, $"{share}");
    }

    [Fact]
    public void A_shell_close_by_is_reason_enough()
    {
        var simulation = new Simulation(new GameMap(120, 80), 2);
        for (var x = 40; x <= 80; x++) simulation.World.Works.Raise(0, WorkKind.Trench, new(x + 0.5f, 35.5f));
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(34, 30), MathF.PI / 2);
        Assert.False(squad.Tactics.WantsCoveredWays);
        simulation.World.Grenades.Burst(new(34, 62), Explosive.MortarBomb, 1);
        Assert.True(squad.Tactics.WantsCoveredWays);
        for (var i = 0; i < 40 * Simulation.TicksPerSecond; i++) simulation.Step();
        Assert.False(squad.Tactics.WantsCoveredWays);
    }
}
