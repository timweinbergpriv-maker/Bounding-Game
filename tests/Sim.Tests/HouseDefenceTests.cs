using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>
/// What a house is worth to the squad that holds it: its walls take the sting out of fire that
/// strikes them, the men go to the side where the enemy is, and nobody shows himself without need.
/// </summary>
public class HouseDefenceTests
{
    private static Building House() => Houses.Plan(90, 30, 9, 8, 4, -1, 0);

    private static void Run(Simulation simulation, float seconds, Action? afterEachStep = null)
    {
        for (var i = 0; i < seconds * Simulation.TicksPerSecond; i++)
        {
            simulation.Step();
            afterEachStep?.Invoke();
        }
    }

    /// <summary>Eight rifles that have settled in the house, looking west, and a squad out in the open to the west of it.</summary>
    private static (Simulation Simulation, Squad Defenders, Squad Enemy, Building House) Held(uint seed, bool enemyFires)
    {
        var map = new GameMap(140, 70);
        var house = House();
        map.AddBuilding(house);
        var simulation = new Simulation(map, seed);
        var defenders = simulation.AddSquad(1, SquadType.Rifle, new(86, 34), MathF.PI);
        simulation.Submit(1, new MoveCommand([defenders.Id], new Order(new(94, 34), MathF.PI, Formation.Line, Approach.Fast)));
        Run(simulation, 30);
        var enemy = simulation.AddSquad(0, SquadType.Rifle, new(30, 34), 0);
        if (!enemyFires) simulation.Submit(0, new ConductCommand([enemy.Id], FireRule: FireRule.Hold));
        return (simulation, defenders, enemy, house);
    }

    [Fact]
    public void A_round_into_the_wall_beside_his_window_presses_a_man_less_than_one_past_him_in_the_open()
    {
        float Pressed(bool hasHouse, float aside)
        {
            var map = new GameMap(140, 70);
            var house = House();
            if (hasHouse) map.AddBuilding(house);
            var simulation = new Simulation(map, 1);
            var window = house.Openings.First(opening => opening is { Kind: OpeningKind.Window, Storey: 0 } && opening.X == house.X);
            var man = simulation.AddSquad(1, SquadType.Rifle, new(110, 50), MathF.PI).Members[1];
            man.Position = new(window.X + 0.5f, window.Z + 0.5f);
            var shooter = simulation.AddSquad(0, SquadType.Rifle, new(40, window.Z + 0.5f), 0).Members[1];
            for (var round = 0; round < 4; round++)
                simulation.World.Combat.Fire(shooter, new Vector3(window.X + 0.5f, 1.2f, window.Z + 0.5f - aside), 0);
            return man.Condition.Suppression;
        }

        var (open, behindWall) = (Pressed(hasHouse: false, aside: 1.6f), Pressed(hasHouse: true, aside: 1.6f));
        Assert.True(behindWall > 0, "Was neben dem Fenster einschlägt, ist am Fenster zu spüren.");
        Assert.True(behindWall < 0.6f * open, $"Am Fenster {behindWall}, im Freien {open}.");
        // What comes at his own window counts for clearly more.
        var atHisWindow = Pressed(hasHouse: true, aside: 0);
        Assert.True(atHisWindow > 1.3f * behindWall, $"Auf sein Fenster {atHisWindow}, daneben {behindWall}.");
    }

    [Fact]
    public void Men_at_windows_on_the_wrong_side_go_over_to_where_they_can_fire_and_back_when_it_is_over()
    {
        var (simulation, defenders, enemy, house) = Held(1, enemyFires: false);
        var map = simulation.Map;
        int AtOtherWindows() => defenders.Fit.Count(man => map.TerrainAt(man.Position) == Terrain.Window && (int)man.Position.X != house.X);
        Assert.True(AtOtherWindows() >= 3, "Vor dem Gefecht sind alle Seiten besetzt.");

        var firing = new HashSet<int>();
        var seen = 0;
        Run(simulation, 40, () =>
        {
            foreach (var shot in simulation.Events.Skip(seen).OfType<ShotEvent>()) firing.Add(shot.SoldierId);
            seen = simulation.Events.Count;
        });
        // Two windows look west. Before, only the two men at them and the two behind them fired.
        Assert.True(defenders.Members.Count(man => firing.Contains(man.Id)) >= 6, $"{firing.Count} Mann haben geschossen.");
        Assert.All(defenders.Members, man => Assert.Same(house, map.HouseAt(man.Position)));

        foreach (var man in enemy.Members) simulation.World.Combat.Strike(man, Wound.Dead);
        Run(simulation, 90);
        Assert.True(AtOtherWindows() >= 3, $"Nach dem Gefecht stehen {AtOtherWindows()} Mann an den Fenstern der anderen Seiten.");
    }

    [Fact]
    public void In_a_room_under_fire_nobody_shows_his_head_above_the_sill_unless_he_fires_or_moves()
    {
        int watched = 0, shown = 0;
        Parallel.For(1, 9, seed =>
        {
            var (simulation, defenders, _, _) = Held((uint)seed, enemyFires: true);
            var map = simulation.Map;
            var sill = Balance.Default.Postures.CrouchEyeHeight + Balance.Default.Postures.Headroom;
            for (var second = 0; second < 40; second++)
            {
                Run(simulation, 1);
                if (second < 10) continue;
                foreach (var man in defenders.Fit.Where(man => map.IsIndoors((int)man.Position.X, (int)man.Position.Y) && man.Action?.Kind == ActionKind.Guard))
                {
                    Interlocked.Increment(ref watched);
                    if (man.TopHeight > sill + 0.01f) Interlocked.Increment(ref shown);
                }
            }
        });
        Assert.True(watched > 50, $"Nur {watched} Mannsekunden im Raum.");
        Assert.True(shown <= watched / 20, $"{shown} von {watched} Mannsekunden mit dem Kopf über der Fensterbank.");
    }
}
