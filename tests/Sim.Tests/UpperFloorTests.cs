using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>Upper floors: the stairs, the way over them, what one sees and hits from there, holding them and taking them.</summary>
public class UpperFloorTests
{
    private const int Runs = 40;

    private static void Run(Simulation simulation, float seconds, Action? afterEachStep = null)
    {
        for (var i = 0; i < seconds * Simulation.TicksPerSecond; i++)
        {
            simulation.Step();
            afterEachStep?.Invoke();
        }
    }

    private static int Fit(Simulation simulation, int player) =>
        simulation.Soldiers.Count(soldier => soldier.Squad.Player == player && soldier.Condition.IsConscious);

    /// <summary>The house of the other tests with a floor on top of it.</summary>
    private static Building House(int x = 60, float height = 6) => Houses.Plan(x, 30, 9, 8, height, -1, 0);

    private static (Simulation Simulation, Squad Squad, Building House) Occupied(uint seed, SquadType type = SquadType.Rifle, float seconds = 60)
    {
        var map = new GameMap(200, 70);
        var house = House();
        map.AddBuilding(house);
        var simulation = new Simulation(map, seed);
        var squad = simulation.AddSquad(0, type, new(40, 34), 0);
        simulation.Submit(0, new MoveCommand([squad.Id], new Order(new(64, 34), MathF.PI, Formation.Line, Approach.Fast)));
        Run(simulation, seconds);
        return (simulation, squad, house);
    }

    [Fact]
    public void Every_house_with_two_storeys_has_stairs_that_cut_nothing_off()
    {
        for (var width = 7; width <= 16; width++)
        {
            for (var depth = 7; depth <= 16; depth++)
            {
                foreach (var (frontX, frontZ) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    var map = new GameMap(60, 60);
                    var plan = Houses.Plan(10, 10, width, depth, 6, frontX, frontZ);
                    map.AddBuilding(plan);
                    var name = $"{width} x {depth}, front {frontX}, {frontZ}";
                    var stairs = plan.Stairs;
                    Assert.True(stairs is not null, name);
                    // Every room on both floors can be walked into, and nobody has to pass below the stairs.
                    foreach (var cell in plan.Rooms.SelectMany(room => room))
                        Assert.True(map.AreConnected(map.Index(1, 1), map.Index(cell.X, cell.Z)), name);
                    var navigation = new Navigation(map);
                    foreach (var cell in plan.UpperRooms().SelectMany(room => room))
                        Assert.True(navigation.WayFromHead(new(cell.X + 0.5f, cell.Z + 0.5f)) is not null, name);
                    Assert.True(map.IsRoom(stairs.FootX, stairs.FootZ), name);
                    Assert.Equal(Terrain.Floor, plan.UpstairsAt(stairs.HeadX, stairs.HeadZ));
                    Assert.Equal(Building.StoreyHeight, stairs.HeightAt(stairs.Length));
                    Assert.Equal(0, stairs.HeightAt(0));
                    // Most windows can still be manned.
                    var windows = plan.Openings.Where(opening => opening is { Kind: OpeningKind.Window, Storey: 1 }).ToList();
                    Assert.True(windows.Count(window => plan.UpstairsAt(window.X, window.Z) == Terrain.Window) * 2 > windows.Count, name);

                    var turned = Houses.Turned(plan, 60, 60);
                    foreach (var way in new[] { 0, 1.3f, 2.5f, stairs.Length })
                        Assert.True(Vector2.Distance(new Vector2(60, 60) - stairs.PointAt(way), turned.Stairs!.PointAt(way)) < 0.001f, name);
                }
            }
        }
        Assert.Null(House(height: 4).Stairs);
    }

    [Fact]
    public void A_squad_sent_into_a_house_mans_both_floors_over_the_stairs()
    {
        var map = new GameMap(200, 70);
        var house = House();
        map.AddBuilding(house);
        var simulation = new Simulation(map, 3);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(40, 34), 0);
        simulation.Submit(0, new MoveCommand([squad.Id], new Order(new(64, 34), MathF.PI, Formation.Line, Approach.Fast)));
        var before = squad.Members.Select(man => (man.Position, man.Lift)).ToList();
        Run(simulation, 60, () =>
        {
            for (var i = 0; i < before.Count; i++)
            {
                var man = squad.Members[i];
                // Nobody jumps, neither across the ground nor from one floor to the other.
                Assert.True(Vector2.Distance(man.Position, before[i].Position) < 0.6f, $"{man.Id} jumped from {before[i].Position} to {man.Position}");
                Assert.True(MathF.Abs(man.Lift - before[i].Lift) < 0.6f, $"{man.Id} went from {before[i].Lift} to {man.Lift}");
                if (man.Storey > 0 && man.Climbed is null) Assert.True(house.UpstairsAt((int)man.Position.X, (int)man.Position.Y) is Terrain.Floor or Terrain.Door or Terrain.Window);
                before[i] = (man.Position, man.Lift);
            }
        });
        Assert.All(squad.Members, man => Assert.Same(house, map.HouseAt(man.Position)));
        Assert.All(squad.Members, man => Assert.Null(man.Climbed));
        var upstairs = squad.Members.Where(man => man.Storey > 0).ToList();
        Assert.InRange(upstairs.Count, 2, squad.Members.Count - 2);
        Assert.All(upstairs, man => Assert.Equal(Building.StoreyHeight, man.Lift));
        Assert.Contains(upstairs, man => map.TerrainAt(man.Position) == Terrain.Window && (int)man.Position.X == house.X);

        // Sent away again, everyone comes down and out.
        simulation.Submit(0, new MoveCommand([squad.Id], new Order(new(30, 34), MathF.PI, Formation.Line, Approach.Fast)));
        Run(simulation, 60);
        Assert.All(squad.Members, man => Assert.Equal(0, man.Lift));
        Assert.All(squad.Members, man => Assert.True(Vector2.Distance(man.Position, new(30, 34)) < 20, $"{man.Id} is at {man.Position}"));
    }

    [Fact]
    public void The_machine_gun_goes_upstairs()
    {
        var (_, squad, _) = Occupied(5, SquadType.MachineGun);
        var gunner = squad.Members.First(man => man.Weapon.Type == WeaponType.MachineGun);
        Assert.Equal(1, gunner.Storey);
        Assert.Equal(Terrain.Window, gunner.World.Map.TerrainAt(gunner.Position));
    }

    [Fact]
    public void The_floor_between_the_storeys_stops_eyes_and_bullets_but_not_over_the_stairs()
    {
        var map = new GameMap(120, 70);
        var house = House();
        map.AddBuilding(house);
        var stairs = house.Stairs!;
        var room = house.Rooms.First(cells => cells.Contains((stairs.FootX, stairs.FootZ)));
        var far = room.MaxBy(cell => Vector2.Distance(new(cell.X, cell.Z), new(stairs.X, stairs.Z)));
        Vector3 At((int X, int Z) cell, float height) => new(cell.X + 0.5f, house.Floor + height, cell.Z + 0.5f);

        Assert.Equal(0, Trace.Visibility(map, At(far, 1.5f), At(far, 4.5f) + new Vector3(0.1f, 0, 0)));
        Assert.True(Trace.Reach(map, At(far, 4.5f), At(far, 1) + new Vector3(0.1f, 0, 0), () => true) < 0.5f);
        // On one floor nothing is in the way.
        Assert.Equal(1, Trace.Visibility(map, At(far, 4.5f), At((stairs.HeadX, stairs.HeadZ), 4.5f)));
        // Up through the hole.
        var low = stairs.PointAt(stairs.Length / 2);
        Assert.Equal(1, Trace.Visibility(map, new(low.X, house.Floor + 1.5f, low.Y), new(low.X + 0.05f, house.Floor + 4.5f, low.Y)));
    }

    [Fact]
    public void From_upstairs_one_sees_over_what_hides_the_enemy_from_the_ground_floor()
    {
        var map = new GameMap(200, 70);
        var house = House();
        map.AddBuilding(house);
        map.Fill(50, 0, 1, 70, Terrain.LowWall);
        map.Fill(45, 0, 1, 70, Terrain.Hedge);
        var window = house.Openings.First(opening => opening is { Kind: OpeningKind.Window, Storey: 1 } && opening.X == house.X);
        var target = new Vector3(20, 1, window.Z + 0.5f);
        Assert.True(Trace.Visibility(map, new(window.X + 0.5f, house.Floor + 1.5f, window.Z + 0.5f), target) < 0.1f);
        Assert.True(Trace.Visibility(map, new(window.X + 0.5f, house.Floor + 4.5f, window.Z + 0.5f), target) > 0.9f);
    }

    /// <summary>However slowly a man walks, he gets off the stairs at their end and does not stand there for good.</summary>
    [Fact]
    public void Nobody_stays_on_the_stairs()
    {
        for (var seed = 1u; seed <= 12; seed++)
        {
            var (simulation, squad, house) = Occupied(seed, seconds: 0);
            var since = new Dictionary<int, int>();
            var longest = 0;
            for (var i = 0; i < 6; i++)
            {
                simulation.Submit(0, i % 2 == 0
                    ? new MoveCommand([squad.Id], new Order(new(house.X + 4.5f, house.Z + 4), i, Formation.Line, i % 4 == 0 ? Approach.Stealthy : Approach.Careful))
                    : new StopCommand([squad.Id]));
                Run(simulation, i % 2 == 0 ? 25 + seed * 1.3f : 25, () =>
                {
                    foreach (var man in squad.Members)
                    {
                        since[man.Id] = man.Climbed is null ? 0 : since.GetValueOrDefault(man.Id) + 1;
                        longest = Math.Max(longest, since[man.Id]);
                    }
                });
            }
            Assert.True(longest < 20 * Simulation.TicksPerSecond, $"With seed {seed} a man was on the stairs for {longest} steps.");
        }
    }

    [Fact]
    public void Who_is_badly_hurt_on_the_stairs_is_reached_by_the_others()
    {
        var reached = 0;
        for (var seed = 1u; seed <= 10; seed++)
        {
            var (simulation, squad, _) = Occupied(seed, seconds: 0);
            for (var i = 0; i < 2000 && !squad.Members.Any(man => man != squad.Leader && man.Climbed is > 1 and < 3); i++) simulation.Step();
            var victim = squad.Members.First(man => man != squad.Leader && man.Climbed is > 1 and < 3);
            victim.World.Combat.Strike(victim, Wound.Severe);
            Run(simulation, 60);
            Assert.True(victim.Climbed is null, $"With seed {seed} he still lies on the stairs.");
            if (victim.Condition.IsTended || !victim.Condition.IsBleeding) reached++;
        }
        Assert.InRange(reached, 9, 10);
    }

    [Fact]
    public void A_match_saved_while_men_are_on_the_stairs_goes_on_the_same()
    {
        var map = new GameMap(200, 70);
        map.AddBuilding(House());
        var simulation = new Simulation(map, 3);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(50, 34), 0);
        simulation.Submit(0, new MoveCommand([squad.Id], new Order(new(64, 34), MathF.PI, Formation.Line, Approach.Fast)));
        for (var i = 0; i < 2000 && !squad.Members.Any(man => man.Climbed is not null); i++) simulation.Step();
        Assert.Contains(squad.Members, man => man.Climbed is not null);
        var original = new LocalSession(simulation, 0);
        using var file = new MemoryStream();
        original.Save(file, "Test", new DateTime(2026, 12, 29, 15, 0, 0), "");
        file.Position = 0;
        var loaded = LocalSession.Load(file).Session;
        for (var i = 0; i < 600; i++)
        {
            original.Advance(Simulation.TickSeconds);
            loaded.Advance(Simulation.TickSeconds);
            Assert.Equal(original.Current.Soldiers.Select(man => (man.Position, man.Lift)), loaded.Current.Soldiers.Select(man => (man.Position, man.Lift)));
        }
    }

    [Fact]
    public void A_grenade_goes_up_the_stairs_and_hurts_only_those_on_its_floor()
    {
        var (simulation, squad, house) = Occupied(4);
        var stairs = house.Stairs!;
        var world = squad.Members[0].World;
        var thrower = squad.Members.First(man => man.Storey == 0);
        (thrower.Position, thrower.Destination) = (new(stairs.FootX + 0.5f, stairs.FootZ + 0.5f), thrower.Destination);
        var head = new Vector2(stairs.HeadX + 0.5f, stairs.HeadZ + 0.5f);
        Assert.True(world.Grenades.CanReach(thrower, head, 1));
        // From outside nobody throws through the ceiling. Up there it only goes through a window, and the stairs end at none.
        thrower.Position = new(50, 34);
        Assert.False(world.Grenades.CanReach(thrower, head, 1));
        thrower.Position = new(stairs.FootX + 0.5f, stairs.FootZ + 0.5f);

        var below = squad.Members.Where(man => man.Storey == 0).ToList();
        var place = squad.Members.First(man => man.Storey > 0).Position;
        for (var i = 0; i < 20; i++) world.Grenades.Burst(place, Explosive.HandGrenade, 1, storey: 1);
        Assert.All(below.Where(man => man != thrower), man => Assert.Equal(Wound.None, man.Condition.Wound));
        Assert.Contains(squad.Members, man => man.Storey > 0 && man.Condition.Wound > Wound.None);
    }

    [Fact]
    public void Whoever_was_upstairs_when_the_house_falls_in_lies_on_the_ground()
    {
        var (simulation, squad, house) = Occupied(6);
        Assert.Contains(squad.Members, man => man.Storey > 0);
        simulation.AllowsTrials = true;
        for (var i = 0; i < 40 && house.Condition != HouseCondition.Ruin; i++)
        {
            simulation.Submit(0, new TrialShellCommand(new(house.X + 4.5f, house.Z + 4)));
            Run(simulation, 1);
        }
        Assert.Equal(HouseCondition.Ruin, house.Condition);
        Assert.All(squad.Members, man => Assert.Equal(0, man.Lift));
        Run(simulation, 20);
    }

    [Fact]
    public void A_wounded_man_upstairs_is_looked_after()
    {
        var tended = 0;
        Parallel.For(0, Runs, seed =>
        {
            var (simulation, squad, _) = Occupied((uint)seed + 1);
            var victim = squad.Members.First(man => man.Storey > 0 && man != squad.Leader);
            victim.World.Combat.Strike(victim, Wound.Critical);
            Run(simulation, 60);
            Assert.False(victim.Storey == 0 && victim.Condition.IsAlive && !victim.IsCarried);
            if (victim.Condition.IsTended || !victim.Condition.IsBleeding || !victim.Condition.IsAlive) Interlocked.Increment(ref tended);
        });
        Assert.True(tended >= Runs * 9 / 10, $"Looked after in {tended} of {Runs}.");
    }

    /// <summary>The squad has the upper floor when it hears the enemy below. Nobody gives it an order.</summary>
    [Fact]
    public void Whoever_has_the_upper_floor_comes_down_on_the_enemy_below()
    {
        var (down, taken) = (0, 0);
        Parallel.For(0, Runs, seed =>
        {
            var (simulation, squad, house) = Occupied((uint)seed + 1);
            var enemy = simulation.AddSquad(1, SquadType.Engineer, new(150, 34), MathF.PI);
            simulation.Submit(1, new MoveCommand([enemy.Id], new Order(new(64, 34), MathF.PI, Formation.Line, Approach.Fast)));
            var below = house.Rooms.SelectMany(room => room).ToList();
            var above = house.UpperRooms().SelectMany(room => room).ToList();
            for (var i = 0; i < squad.Members.Count; i++) Put(squad.Members[i], above[i * 2], 1);
            for (var i = 0; i < enemy.Members.Count; i++) Put(enemy.Members[i], below[^(i * 2 + 1)], 0);
            var wentDown = false;
            Run(simulation, 60, () => wentDown |= squad.Members.Any(man => man.Storey == 0));
            if (wentDown) Interlocked.Increment(ref down);
            if (Fit(simulation, 1) == 0) Interlocked.Increment(ref taken);
        });
        Assert.True(down >= Runs * 9 / 10, $"Down the stairs in {down} of {Runs}.");
        Assert.True(taken >= Runs / 2, $"Taken in {taken} of {Runs}.");

        static void Put(Soldier man, (int X, int Z) cell, int storey)
        {
            var place = new Vector2(cell.X + 0.5f, cell.Z + 0.5f);
            (man.Position, man.Destination, man.Storey, man.DestinationStorey) = (place, place, storey, storey);
        }
    }

    [Fact]
    public void A_squad_storms_a_house_up_to_the_upper_floor()
    {
        var (taken, upstairs, given) = (0, 0, 0);
        Parallel.For(0, Runs, seed =>
        {
            var map = new GameMap(120, 70);
            var house = House();
            map.AddBuilding(house);
            var simulation = new Simulation(map, (uint)seed + 1);
            var defenders = simulation.AddSquad(1, SquadType.MachineGun, new(56, 34), MathF.PI);
            simulation.Submit(1, new MoveCommand([defenders.Id], new Order(new(64, 34), MathF.PI, Formation.Line, Approach.Fast)));
            Run(simulation, 30);
            if (defenders.Members.Any(man => man.Storey > 0)) Interlocked.Increment(ref upstairs);
            var attackers = simulation.AddSquad(0, SquadType.Rifle, new(92, 30), MathF.PI);
            simulation.Submit(0, new ActCommand([attackers.Id], Deed.Storm, new(64, 34)));
            var hasGivenUp = false;
            Run(simulation, 240, () => hasGivenUp |= attackers.Tactics.HasGivenUp);
            if (hasGivenUp) Interlocked.Increment(ref given);
            var inside = simulation.Soldiers.Count(man => man.Squad.Player == 0 && man.Condition.IsConscious && simulation.Map.HouseAt(man.Position) == house);
            if (Fit(simulation, 1) == 0 && inside >= 2) Interlocked.Increment(ref taken);
        });
        Assert.Equal(Runs, upstairs);
        Assert.True(taken >= Runs / 2, $"The house was taken in {taken} of {Runs} attacks, {given} were given up.");
    }

    [Fact]
    public void An_empty_house_is_searched_on_both_floors()
    {
        // In about one match in five a man stays behind or the squad stops half way, hence several matches.
        const int matches = 12;
        var searched = 0;
        Parallel.For(1, matches + 1, seed =>
        {
            var map = new GameMap(200, 70);
            var house = House();
            map.AddBuilding(house);
            var simulation = new Simulation(map, (uint)seed);
            var squad = simulation.AddSquad(0, SquadType.Rifle, new(100, 34), MathF.PI);
            simulation.Submit(0, new ActCommand([squad.Id], Deed.Storm, new(64, 34)));
            var blasts = new List<float>();
            var said = new List<string>();
            Run(simulation, 200, () =>
            {
                blasts.AddRange(simulation.Events.OfType<BlastEvent>().Select(blast => blast.Position.Y - house.Floor));
                said.AddRange(simulation.Events.OfType<CallEvent>().Select(call => call.Text));
            });
            if (blasts.Any(height => height < 1) && blasts.Any(height => height > Building.StoreyHeight) && said.Contains("Haus sauber!")
                && squad.Members.All(man => map.HouseAt(man.Position) == house) && squad.Members.Any(man => man.Storey > 0)) Interlocked.Increment(ref searched);
        });
        Assert.True(searched >= 7, $"Only {searched} of {matches} squads searched the whole house.");
    }
}
