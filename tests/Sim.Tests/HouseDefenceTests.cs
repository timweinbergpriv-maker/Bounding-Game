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
    public void In_a_fight_nobody_walks_upright_past_the_windows_and_without_one_they_do()
    {
        // How high the men show while they cross the rooms after being told to look the other way.
        (int Steps, float Highest) Crossing(bool isUnderFire)
        {
            var (simulation, defenders, _, _) = Held(1, enemyFires: false);
            simulation.Submit(1, new MoveCommand([defenders.Id], new Order(new(94, 34), 0, Formation.Line, Approach.Fast)));
            var (steps, highest) = (0, 0f);
            Run(simulation, 20, () =>
            {
                if (isUnderFire) defenders.LastUnderFireTick = simulation.World.Tick;
                foreach (var man in defenders.Fit.Where(man => man.Action is MoveAction && man.Velocity.Length() > 0.5f && simulation.Map.HouseAt(man.Position) is not null))
                    (steps, highest) = (steps + 1, MathF.Max(highest, man.TopHeight));
            });
            return (steps, highest);
        }

        var fight = Crossing(isUnderFire: true);
        Assert.True(fight.Steps > 0, "Im Gefecht wechselt jemand das Fenster.");
        Assert.True(fight.Highest < Building.WindowSill, $"Im Gefecht ragt einer bis {fight.Highest} m auf.");
        var calm = Crossing(isUnderFire: false);
        Assert.True(calm.Steps > 0, "Ohne Gefecht wechselt jemand das Fenster.");
        Assert.True(calm.Highest > 1.5f, $"Ohne Gefecht geht keiner höher als {calm.Highest} m.");
    }

    [Fact]
    public void Whoever_pulls_a_wounded_man_through_a_room_or_works_on_him_there_stays_below_the_sills()
    {
        var map = new GameMap(140, 70);
        var house = House();
        map.AddBuilding(house);
        var simulation = new Simulation(map, 1);
        var squad = simulation.AddSquad(1, SquadType.Rifle, new(110, 50), MathF.PI);
        var (helper, victim) = (squad.Members[1], squad.Members[2]);
        var room = Enumerable.Range(house.X, house.Width).SelectMany(x => Enumerable.Range(house.Z, house.Depth).Select(z => (X: x, Z: z)))
            .First(cell => map[cell.X, cell.Z] == Terrain.Floor && map[cell.X + 1, cell.Z] == Terrain.Floor && map[cell.X + 2, cell.Z] == Terrain.Floor);
        victim.Position = new(room.X + 0.5f, room.Z + 0.5f);
        helper.Position = victim.Position + new Vector2(0.6f, 0);
        simulation.World.Combat.Strike(victim, Wound.Critical);
        var postures = Balance.Default.Postures;

        // He stands still in this test, because nothing but the action runs: what counts is how he holds himself.
        var action = new RescueAction(simulation.World, victim, victim.Position + new Vector2(2, 0), RescueKind.Bandage);
        action.Start(helper);
        action.Step(helper);
        Assert.Equal(Gesture.Dragging, action.Gesture);
        Assert.True(helper.TopHeight < Building.WindowSill, $"Beim Ziehen ragt er bis {helper.TopHeight} m auf.");

        // Fire on him: flat on the floor, and no higher than a man who lies.
        helper.Condition.Suppress(100, fromFlank: false);
        action.Step(helper);
        Assert.Equal((Stance.Prone, postures.StanceEyeHeights[Stance.Prone]), (helper.Stance, helper.EyeHeight));

        // The fire lets up: on his knees again, but still squatting below the sill, not kneeling upright.
        while (helper.Condition.Pressure > Pressure.Calm) helper.Condition.Pass(1, 0, isCrawling: false, isAlone: false, squadFiresBack: false);
        action.Step(helper);
        Assert.Equal((Stance.Kneeling, postures.CrouchEyeHeight), (helper.Stance, helper.EyeHeight));

        // Out in the open the same man kneels as he always did.
        (helper.Position, victim.Position) = (new(40.6f, 20), new(40, 20));
        var outside = new RescueAction(simulation.World, victim, new(43, 20), RescueKind.Bandage);
        outside.Start(helper);
        outside.Step(helper);
        outside.Step(helper);
        Assert.Equal(postures.StanceEyeHeights[Stance.Kneeling], helper.EyeHeight);
    }

    [Fact]
    public void A_man_frozen_at_his_window_keeps_it_and_nobody_is_sent_to_squeeze_in_beside_him()
    {
        var (simulation, defenders, _, house) = Held(1, enemyFires: false);
        var frozen = defenders.Fit.First(man => man != defenders.Leader && simulation.Map.IsPost((int)man.Position.X, (int)man.Position.Y)
            && house.Outward((int)man.Position.X, (int)man.Position.Y).X < 0);
        var window = new Vector2(MathF.Floor(frozen.Position.X) + 0.5f, MathF.Floor(frozen.Position.Y) + 0.5f);
        var sent = 0;
        Run(simulation, 20, () =>
        {
            frozen.Condition.Suppress(100, fromFlank: false);
            sent += defenders.Fit.Count(man => man != frozen && man.OrderedPlace is { } place && Vector2.Distance(place, window) < 0.6f);
        });

        Assert.Equal(Pressure.Paralysed, frozen.Condition.Pressure);
        Assert.True(Vector2.Distance(frozen.Position, window) < 0.6f, "Er sitzt noch an seinem Fenster.");
        Assert.Equal(0, sent);
    }

    [Fact]
    public void An_empty_window_goes_to_the_nearest_man_without_a_place_not_to_one_across_the_house()
    {
        var (simulation, defenders, _, house) = Held(1, enemyFires: false);
        var map = simulation.Map;
        bool IsAt(Soldier man, int outX) => map.IsPost((int)man.Position.X, (int)man.Position.Y) && house.Outward((int)man.Position.X, (int)man.Position.Y).X == outX;
        var fallen = defenders.Fit.First(man => man != defenders.Leader && IsAt(man, -1));
        var window = new Vector2(MathF.Floor(fallen.Position.X) + 0.5f, MathF.Floor(fallen.Position.Y) + 0.5f);
        // Two men who watch other sides have left their windows: one stands two steps behind the empty one, one at the far wall.
        var others = defenders.Fit.Where(man => man != defenders.Leader && man != fallen && !IsAt(man, -1) && map.IsPost((int)man.Position.X, (int)man.Position.Y)).OrderBy(man => man.Id).ToList();
        Assert.True(others.Count >= 2, "Zwei Männer an anderen Fenstern.");
        var (far, near) = (others[0], others[^1]);
        near.Position = window + new Vector2(2, 0);
        far.Position = new(house.X + house.Width - 2.5f, far.Position.Y < window.Y ? house.Z + house.Depth - 2.5f : house.Z + 1.5f);
        Assert.Equal(Terrain.Floor, map.TerrainAt(near.Position));
        Assert.Equal(Terrain.Floor, map.TerrainAt(far.Position));
        simulation.World.Combat.Strike(fallen, Wound.Critical);

        defenders.Reman();

        Assert.Equal(window, near.OrderedPlace);
        Assert.NotEqual(window, far.OrderedPlace);
    }

    [Fact]
    public void Upstairs_a_calm_man_who_fires_from_the_room_goes_down_between_bursts_once_fire_comes_back()
    {
        var map = new GameMap(140, 70);
        var house = Houses.Plan(90, 30, 9, 8, 6.5f, -1, 0);
        map.AddBuilding(house);
        var simulation = new Simulation(map, 1);
        var squad = simulation.AddSquad(1, SquadType.Rifle, new(110, 50), MathF.PI);
        var man = squad.Members[1];
        var place = Enumerable.Range(house.X, house.Width).SelectMany(x => Enumerable.Range(house.Z, house.Depth).Select(z => (X: x, Z: z)))
            .First(cell => house.UpstairsAt(cell.X, cell.Z) == Terrain.Floor && cell.X == house.X + 2);
        (man.Position, man.Storey) = (new(place.X + 0.5f, place.Z + 0.5f), 1);
        var target = new Contact { EnemyId = -1, Kind = ContactKind.Unknown, Position = new(40, place.Z + 0.5f), Uncertainty = 0, Tick = simulation.World.Tick };
        var eye = Balance.Default.Postures.StanceEyeHeights[Stance.Kneeling];

        float LowestBetweenBursts(bool isUnderFire)
        {
            var action = new FireAction(simulation.World, target, eye, ActionKind.SuppressiveFire, "Schießt");
            action.Start(man);
            var lowest = float.MaxValue;
            for (var i = 0; i < 12 * Simulation.TicksPerSecond; i++)
            {
                if (isUnderFire) squad.LastUnderFireTick = simulation.World.Tick;
                simulation.World.Tick++;
                action.Step(man);
                lowest = MathF.Min(lowest, man.EyeHeight);
            }
            return lowest;
        }

        Assert.Equal(Pressure.Calm, man.Condition.Pressure);
        Assert.Equal(eye, LowestBetweenBursts(isUnderFire: false), 0.01f);
        Assert.Equal(Balance.Default.Postures.CrouchEyeHeight, LowestBetweenBursts(isUnderFire: true), 0.01f);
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
        // Few men stand about in the room any more, so it takes more fights to see enough of them.
        Parallel.For(1, 21, seed =>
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
