using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>
/// How men use what they fight from: right at the sandbags, the wall, the rim of the trench or
/// the window, looking over it, up to fire and ducked behind it in between, never flat on the ground.
/// </summary>
public class BreastworkTests
{
    private const int WallX = 150;
    private const int Runs = 12;

    /// <summary>A row of eight cells of sandbags or wall, looking east, and a squad sent right behind it.</summary>
    private static (Simulation Simulation, Squad Squad) Behind(Terrain terrain, uint seed = 1, bool builds = false)
    {
        var map = new GameMap(300, 200);
        if (!builds) map.Fill(WallX, 96, 1, 8, terrain);
        var simulation = new Simulation(map, seed);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new Vector2(140, 100), 0);
        if (builds) simulation.Submit(0, new FortifyCommand([squad.Id], WorkKind.Sandbags, new Vector2(WallX + 0.5f, 96.5f), new Vector2(WallX + 0.5f, 103.5f)));
        else simulation.Submit(0, new MoveCommand([squad.Id], new Order(new Vector2(WallX - 0.5f, 100), 0, Formation.Line)));
        return (simulation, squad);
    }

    private static void Run(Simulation simulation, float seconds)
    {
        for (var tick = 0; tick < seconds * Simulation.TicksPerSecond; tick++) simulation.Step();
    }

    [Theory]
    [InlineData(Terrain.Sandbags, false, Rest.Sandbags)]
    [InlineData(Terrain.Sandbags, true, Rest.Sandbags)]
    [InlineData(Terrain.LowWall, false, Rest.Wall)]
    public void Behind_sandbags_or_a_wall_everybody_stands_right_at_them_and_looks_over(Terrain terrain, bool builds, Rest rest)
    {
        var (simulation, squad) = Behind(terrain, builds: builds);
        Run(simulation, builds ? 170 : 40);
        Assert.Equal(8, squad.Fit.Count());
        Assert.All(squad.Fit, man =>
        {
            Assert.Equal(terrain, simulation.Map[(int)man.Position.X + 1, (int)man.Position.Y]);
            Assert.InRange(WallX - man.Position.X, 0.15f, 0.35f);
            Assert.True(MathF.Abs(MathF.IEEERemainder(man.Facing, MathF.Tau)) < 0.8f, $"Mann {man.Id} schaut nach {man.Facing}");
            Assert.NotEqual(Stance.Prone, man.Stance);
        });
        // The display is told what each rifle lies on, and how high that is.
        Assert.All(simulation.TakeSnapshot(0).Soldiers, man => Assert.Equal((rest, 1f), (man.Rest, man.RestHeight)));
        Assert.Equal(8, squad.Fit.Select(man => simulation.Map.CellOf(man.Position)).Distinct().Count());
    }

    [Fact]
    public void In_a_fight_nobody_who_can_fight_lies_flat_behind_sandbags()
    {
        int there = 0, flat = 0, up = 0;
        Parallel.For(1, Runs + 1, seed =>
        {
            var (simulation, squad) = Behind(Terrain.Sandbags, (uint)seed);
            Run(simulation, 40);
            var enemy = simulation.AddSquad(1, SquadType.Rifle, new Vector2(240, 100), MathF.PI);
            simulation.Submit(1, new AttackCommand([enemy.Id], new Order(new Vector2(WallX, 100), MathF.PI, Formation.Line)));
            for (var tick = 0; tick < 100 * Simulation.TicksPerSecond; tick++)
            {
                simulation.Step();
                if (tick % Simulation.TicksPerSecond != 0) continue;
                // Whoever is badly hit, frozen with fear or busy with a wounded man is no rifle at the sandbags.
                foreach (var man in squad.Fit.Where(man => man.Condition is { Wound: < Wound.Severe, Pressure: < Pressure.Paralysed }
                    && man.Action?.Kind is null or ActionKind.Guard or ActionKind.AimedFire or ActionKind.SuppressiveFire or ActionKind.Reload
                    && simulation.World.IsBreastwork(man.Position, Vector2.UnitX)))
                {
                    Interlocked.Increment(ref there);
                    if (man.Stance == Stance.Prone) Interlocked.Increment(ref flat);
                    if (man.Rest is not null) Interlocked.Increment(ref up);
                }
            }
        });
        Assert.True(there > Runs * 300, $"Nur {there} Mannsekunden an den Sandsäcken");
        Assert.True(flat * 50 <= there, $"{flat} von {there} Mannsekunden flach hinter den Sandsäcken");
        // Most of the time they are up with their rifles on the bags, the rest of it ducked behind them.
        Assert.InRange(up, there / 2, there * 19 / 20);
    }

    [Fact]
    public void Nobody_sees_or_fires_through_what_he_ducks_behind()
    {
        foreach (var terrain in new[] { Terrain.Sandbags, Terrain.LowWall })
        {
            var map = new GameMap(300, 200);
            map.Fill(WallX, 96, 1, 8, terrain);
            var place = map.Snug(new Vector2(WallX - 0.5f, 100.5f), Vector2.UnitX);
            Assert.Equal(new Vector2(WallX - GameMap.SnugMetres, 100.5f), place);
            Assert.True(map.IsSnug(place));
            // Only that spot counts: anywhere else in the cell, or with nothing to stand at, a place is a place like any other.
            Assert.False(map.IsSnug(new Vector2(WallX - 0.5f, 100.5f)));
            Assert.False(map.IsSnug(new Vector2(WallX - 0.3f, 100.7f)));
            Assert.False(map.IsSnug(new Vector2(120.75f, 100.5f)));
            Assert.False(map.IsSnug(new Vector2(-9.9f, 196.4f)));
            var postures = Balance.Default.Postures;
            foreach (var target in new[] { new Vector3(155, 0.3f, 100.5f), new Vector3(200, 1, 100.5f), new Vector3(200, 1.5f, 100.5f) })
            {
                foreach (var eye in new[] { postures.StanceEyeHeights[Stance.Prone], postures.CrouchEyeHeight, postures.StanceEyeHeights[Stance.Kneeling] })
                {
                    var from = new Vector3(place.X, eye, place.Y);
                    Assert.Equal(0, Trace.Visibility(map, from, target));
                    Assert.True(Trace.Reach(map, from, from + Vector3.Normalize(target - from) * 300, () => false) * 300 < 1);
                }
                // Up at the edge he sees, and his bullet flies.
                var up = new Vector3(place.X, postures.EyeHeights[2], place.Y);
                Assert.True(Trace.Visibility(map, up, target) > 0.9f);
                Assert.True(Trace.Reach(map, up, up + Vector3.Normalize(target - up) * 300, () => false) * 300 > 5);
            }
        }
    }

    [Fact]
    public void At_a_window_and_in_a_trench_the_display_learns_of_the_sill_and_the_rim()
    {
        var map = new GameMap(300, 200);
        map.AddBuilding(Houses.Plan(100, 95, 9, 8, 4, 1, 0));
        var simulation = new Simulation(map, 1);
        for (var z = 140; z <= 147; z++) simulation.World.Works.Raise(0, WorkKind.Trench, new(150.5f, z + 0.5f));
        var inHouse = simulation.AddSquad(0, SquadType.Rifle, new Vector2(120, 99), MathF.PI);
        var inTrench = simulation.AddSquad(0, SquadType.Rifle, new Vector2(140, 144), 0);
        simulation.Submit(0, new MoveCommand([inHouse.Id], new Order(new Vector2(104.5f, 99), 0, Formation.Line)));
        simulation.Submit(0, new MoveCommand([inTrench.Id], new Order(new Vector2(150.5f, 144), 0, Formation.Line)));
        Run(simulation, 60);

        var shown = simulation.TakeSnapshot(0).Soldiers;
        var atWindows = shown.Where(man => man.SquadId == inHouse.Id && man.Rest == Rest.Sill).ToList();
        Assert.True(atWindows.Count >= 2, $"{atWindows.Count} Mann am Fenster");
        Assert.All(atWindows, man => Assert.Equal(Building.WindowSill, man.RestHeight));

        var depth = map.DugAt(150, 144);
        var atRim = shown.Where(man => man.SquadId == inTrench.Id && man.Rest == Rest.Rim).ToList();
        Assert.Equal(8, atRim.Count);
        // In the trench a man on watch stands up to the rim: his eyes are over it, not at the bottom.
        Assert.All(atRim, man =>
        {
            Assert.Equal(depth, man.RestHeight, 0.02f);
            Assert.True(man.Height >= man.RestHeight - 0.05f, $"Höhe {man.Height} bei Rand {man.RestHeight}");
        });
    }
}
