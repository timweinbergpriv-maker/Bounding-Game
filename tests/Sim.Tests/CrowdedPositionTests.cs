using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>
/// More men than a position has places for, and two squads at one position: one man to a place,
/// nobody in the back of another man or beside the trench, and the rest wait a few steps behind.
/// </summary>
public class CrowdedPositionTests
{
    private const int LineX = 150;
    private const int Cells = 9;

    /// <summary>
    /// Four engineers put up nine cells that look east. After 70 seconds a rifle squad is sent
    /// there as well, without being told where to look, so twelve men come to nine places.
    /// </summary>
    private static (Simulation Simulation, List<Soldier> Men) Built(WorkKind kind, uint seed = 1, float seconds = 130, float enemyAfter = 0)
    {
        var map = new GameMap(300, 200);
        var simulation = new Simulation(map, seed);
        var rifles = simulation.AddSquad(0, SquadType.Rifle, new Vector2(149, 112), 0);
        var engineers = simulation.AddSquad(0, SquadType.Engineer, new Vector2(146, 108), 0);
        simulation.Submit(0, new FortifyCommand([engineers.Id], kind, new Vector2(LineX + 0.5f, 96.5f), new Vector2(LineX + 0.5f, 104.5f)));
        for (var tick = 0; tick < seconds * Simulation.TicksPerSecond; tick++)
        {
            if (tick == 70 * Simulation.TicksPerSecond)
                simulation.Submit(0, new MoveCommand([rifles.Id], new Order(new Vector2(kind == WorkKind.Trench ? LineX + 0.5f : LineX - 0.5f, 100.5f))));
            if (enemyAfter > 0 && tick == (int)(enemyAfter * Simulation.TicksPerSecond))
            {
                var enemy = simulation.AddSquad(1, SquadType.Rifle, new Vector2(240, 100), MathF.PI);
                simulation.Submit(1, new MoveCommand([enemy.Id], new Order(new Vector2(200, 100))));
            }
            simulation.Step();
        }
        return (simulation, [.. rifles.Members.Concat(engineers.Members).Where(man => man.Condition.IsConscious)]);
    }

    private static bool IsAtIt(Simulation simulation, WorkKind kind, Soldier man) => kind == WorkKind.Trench
        ? simulation.Map.DugAt((int)man.Position.X, (int)man.Position.Y) > 1
        : simulation.World.IsBreastwork(man.Position, Vector2.UnitX);

    /// <summary>Right behind a man who has a place: from there a rifle points at the back of his head.</summary>
    private static bool IsInSecondRow(Simulation simulation, WorkKind kind, Soldier man, List<Soldier> men) => !IsAtIt(simulation, kind, man)
        && men.Exists(other => other != man && IsAtIt(simulation, kind, other) && MathF.Abs(other.Position.Y - man.Position.Y) < 0.8f
            && other.Position.X > man.Position.X && other.Position.X - man.Position.X < 2.2f);

    [Theory]
    [InlineData(WorkKind.Sandbags)]
    [InlineData(WorkKind.Trench)]
    public void Twelve_men_at_nine_places_fill_them_and_the_rest_wait_behind(WorkKind kind)
    {
        var (simulation, men) = Built(kind);
        var atIt = men.Where(man => IsAtIt(simulation, kind, man)).ToList();
        Assert.Equal(Cells, atIt.Count);
        Assert.Equal(Cells, atIt.Select(man => simulation.Map.CellOf(man.Position)).Distinct().Count());
        // Every one of them has his rifle on the sandbags or on the rim.
        Assert.All(atIt, man => Assert.NotNull(man.Rest));
        // The squad that was not told where to look looks over the sandbags like the men who built them.
        if (kind == WorkKind.Sandbags)
            Assert.All(atIt, man => Assert.True(MathF.Abs(MathF.IEEERemainder(man.Facing, MathF.Tau)) < 0.8f, $"Mann {man.Id} schaut nach {man.Facing}"));
        var others = men.Except(atIt).ToList();
        Assert.Equal(3, others.Count);
        Assert.All(others, man => Assert.True(LineX - man.Position.X >= 3, $"Mann {man.Id} steht bei {man.Position}"));
    }

    [Fact]
    public void A_squad_sent_behind_sandbags_without_a_facing_looks_over_them()
    {
        var map = new GameMap(300, 200);
        map.Fill(LineX, 96, 1, 8, Terrain.Sandbags);
        var simulation = new Simulation(map, 1);
        // It comes from the far side, so the way it marched points away from the sandbags.
        var squad = simulation.AddSquad(0, SquadType.Rifle, new Vector2(149, 120), 0);
        simulation.Submit(0, new MoveCommand([squad.Id], new Order(new Vector2(LineX - 0.5f, 100))));
        for (var tick = 0; tick < 60 * Simulation.TicksPerSecond; tick++) simulation.Step();
        Assert.Equal(8, squad.Fit.Count());
        Assert.All(squad.Fit, man =>
        {
            Assert.True(simulation.World.IsBreastwork(man.Position, Vector2.UnitX), $"Mann {man.Id} steht bei {man.Position}");
            Assert.True(MathF.Abs(MathF.IEEERemainder(man.Facing, MathF.Tau)) < 0.8f, $"Mann {man.Id} schaut nach {man.Facing}");
            Assert.NotNull(man.Rest);
        });
    }

    [Theory]
    [InlineData(WorkKind.Sandbags, 60)]
    [InlineData(WorkKind.Sandbags, 125)]
    [InlineData(WorkKind.Trench, 125)]
    public void In_a_fight_nobody_settles_in_the_back_of_a_man_at_the_position(WorkKind kind, float enemyAfter)
    {
        const int runs = 8;
        int behind = 0, atIt = 0;
        Parallel.For(1, runs + 1, seed =>
        {
            var (simulation, men) = Built(kind, (uint)seed, seconds: 170, enemyAfter);
            Interlocked.Add(ref behind, men.Count(man => IsInSecondRow(simulation, kind, man, men)));
            Interlocked.Add(ref atIt, men.Count(man => IsAtIt(simulation, kind, man)));
        });
        // Before, more than one man in every fight knelt right behind another.
        Assert.True(behind <= 2, $"{behind} Mann in {runs} Gefechten in zweiter Reihe");
        Assert.True(atIt >= 7 * runs, $"nur {atIt} Mann in {runs} Gefechten an der Stellung");
    }
}
