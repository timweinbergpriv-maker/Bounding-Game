using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>Houses that can be entered: the way in, the windows, a house as a position, hand grenades and clearing rooms.</summary>
public class HouseTests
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

    /// <summary>A house of two rooms with its front door to the west.</summary>
    private static Building House(int x = 60) => Houses.Plan(x, 30, 9, 8, 4, -1, 0);

    [Fact]
    public void A_house_has_walls_all_round_with_doors_and_windows_in_them()
    {
        var map = new GameMap(120, 70);
        var house = House();
        map.AddBuilding(house);

        Assert.True(house.IsEnterable);
        Assert.Equal(2, house.Rooms.Length);
        Assert.Contains(house.Openings, opening => opening.Kind == OpeningKind.Door && opening.X == house.X);
        Assert.Equal(Terrain.Floor, map[house.X + 2, house.Z + 2]);
        // The corners are never open, and a window is no way in.
        Assert.Equal(Terrain.Building, map[house.X, house.Z]);
        var window = house.Openings.First(opening => opening is { Kind: OpeningKind.Window, Storey: 0 });
        var (outX, outZ) = house.Outward(window.X, window.Z);
        Assert.True(map.IsPost(window.X, window.Z));
        Assert.False(map.CanStep(window.X + outX, window.Z + outZ, window.X, window.Z));
        Assert.True(map.CanStep(window.X - outX, window.Z - outZ, window.X, window.Z));
    }

    [Fact]
    public void A_squad_sent_into_a_house_goes_in_through_a_door_and_takes_the_windows()
    {
        var map = new GameMap(120, 70);
        var house = House();
        map.AddBuilding(house);
        var simulation = new Simulation(map, 3);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(40, 34), 0);
        simulation.Submit(0, new MoveCommand([squad.Id], new Order(new(64, 34), MathF.PI, Formation.Line)));

        var throughWalls = 0;
        Run(simulation, 60, () => throughWalls += squad.Members.Count(man => map.TerrainAt(man.Position) == Terrain.Building));

        Assert.Equal(0, throughWalls);
        Assert.All(squad.Members, man => Assert.Same(house, map.HouseAt(man.Position)));
        // Two windows look west, and both are manned.
        var atFrontWindows = squad.Members.Count(man => map.TerrainAt(man.Position) == Terrain.Window && (int)man.Position.X == house.X);
        Assert.Equal(2, atFrontWindows);
    }

    [Fact]
    public void A_wall_stops_eyes_and_bullets_but_a_window_does_not()
    {
        var map = new GameMap(120, 70);
        var house = House();
        map.AddBuilding(house);
        var window = house.Openings.First(opening => opening is { Kind: OpeningKind.Window, Storey: 0 } && opening.X == house.X);
        float Sight(float z, float height) =>
            Trace.Visibility(map, new Vector3(40, map.HeightAt(new(40, z)) + 1.5f, z), new Vector3(house.X + 0.5f, height, z));

        // A man who stands at the window is seen from outside, one who lies below the sill is not.
        Assert.True(Sight(window.Z + 0.5f, 1.5f) > 0.9f);
        Assert.Equal(0, Sight(window.Z + 0.5f, 0.4f));
        // Beside the window there is wall from the ground to the eaves.
        Assert.Equal(0, Sight(window.Z + 1.5f, 1.5f));
    }

    /// <summary>
    /// Eight rifles against two squads with a machine gun that come across open ground. The
    /// defenders have had half a minute to settle, in the house or on the same spot without one.
    /// </summary>
    private static Simulation Defence(uint seed, bool hasHouse)
    {
        var map = new GameMap(140, 70);
        if (hasHouse) map.AddBuilding(House(90));
        var simulation = new Simulation(map, seed);
        var defenders = simulation.AddSquad(1, SquadType.Rifle, new(hasHouse ? 86 : 94, 34), MathF.PI);
        simulation.Submit(1, new MoveCommand([defenders.Id], new Order(new(94, 34), MathF.PI, Formation.Line, Approach.Fast)));
        Run(simulation, 30);
        int[] attackers =
        [
            simulation.AddSquad(0, SquadType.Rifle, new(12, 20), 0).Id,
            simulation.AddSquad(0, SquadType.MachineGun, new(12, 34), 0).Id,
        ];
        simulation.Submit(0, new MoveCommand(attackers, new Order(new(80, 34), 0, Formation.Line, Approach.Careful)));
        return simulation;
    }

    [Fact]
    public void A_house_holds_where_a_line_in_the_open_is_overrun()
    {
        var held = new int[2];
        foreach (var hasHouse in new[] { false, true })
        {
            Parallel.For(0, Runs, seed =>
            {
                var simulation = Defence((uint)seed + 1, hasHouse);
                Run(simulation, 240);
                if (Fit(simulation, 1) > 0 && Fit(simulation, 0) <= 5) Interlocked.Increment(ref held[hasHouse ? 1 : 0]);
            });
        }
        // Over 240 fights the house holds in 61 of 100 and the open line in 20.
        Assert.True(held[1] >= held[0] + Runs / 4, $"Held in the open {held[0]}, in the house {held[1]} of {Runs}.");
    }

    [Fact]
    public void A_hand_grenade_is_thrown_where_it_is_ordered_and_takes_men_out()
    {
        var hurt = 0;
        var blasts = 0;
        Parallel.For(0, Runs, seed =>
        {
            // A hedge hides the two squads from each other, so the grenade is all that happens.
            var map = new GameMap(120, 40);
            map.Fill(50, 0, 1, 40, Terrain.Hedge);
            var simulation = new Simulation(map, (uint)seed + 1);
            var thrower = simulation.AddSquad(0, SquadType.Rifle, new(40, 20), 0);
            var target = simulation.AddSquad(1, SquadType.Rifle, new(60, 20), MathF.PI);
            simulation.Submit(0, new ActCommand([thrower.Id], Deed.Grenade, target.Centre));
            Run(simulation, 12, () =>
            {
                foreach (var blast in simulation.Events.OfType<BlastEvent>())
                {
                    Interlocked.Increment(ref blasts);
                    Assert.True(Vector2.Distance(new(blast.Position.X, blast.Position.Z), target.Centre) < 6);
                }
            });
            if (target.Members.Any(man => man.Condition.Wound > Wound.None)) Interlocked.Increment(ref hurt);
            Assert.Equal(Balance.Default.Grenades.PerMan * thrower.Members.Count - 1, thrower.Members.Sum(man => man.Grenades));
        });
        Assert.Equal(Runs, blasts);
        Assert.True(hurt >= Runs / 4, $"Only {hurt} of {Runs} grenades hurt anyone.");
    }

    [Fact]
    public void Whoever_sees_a_grenade_land_beside_him_jumps_away()
    {
        var simulation = new Simulation(new GameMap(120, 40), 5);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(40, 20), 0);
        var place = squad.Members[^1].Position + new Vector2(2, 0);
        simulation.Submit(0, new ActCommand([squad.Id], Deed.Grenade, place));

        var dodged = new HashSet<int>();
        var nearest = float.MaxValue;
        Run(simulation, 12, () =>
        {
            foreach (var man in squad.Members.Where(man => man.Action is DodgeAction)) dodged.Add(man.Id);
            foreach (var blast in simulation.Events.OfType<BlastEvent>())
                nearest = squad.Members.Min(man => Vector2.Distance(man.Position, new(blast.Position.X, blast.Position.Z)));
        });
        Assert.NotEmpty(dodged);
        // When it went off, nobody stood next to it any more.
        Assert.True(nearest > 3, $"A man was {nearest:0.0} m from the grenade when it went off.");
    }

    /// <summary>A machine gun team has settled in a house, and a rifle squad is told to storm it.</summary>
    private static (Simulation Simulation, Building House) Storming(uint seed)
    {
        var map = new GameMap(120, 70);
        var house = House();
        map.AddBuilding(house);
        var simulation = new Simulation(map, seed);
        var defenders = simulation.AddSquad(1, SquadType.MachineGun, new(56, 34), MathF.PI);
        simulation.Submit(1, new MoveCommand([defenders.Id], new Order(new(64, 34), MathF.PI, Formation.Line, Approach.Fast)));
        Run(simulation, 30);
        var attackers = simulation.AddSquad(0, SquadType.Rifle, new(92, 30), MathF.PI);
        simulation.Submit(0, new ActCommand([attackers.Id], Deed.Storm, new(64, 34)));
        return (simulation, house);
    }

    [Fact]
    public void Told_to_storm_a_house_from_far_away_a_squad_first_walks_to_its_door()
    {
        var brokenOff = 0;
        var inside = 0;
        Parallel.For(0, Runs, seed =>
        {
            var map = new GameMap(200, 70);
            var house = House();
            map.AddBuilding(house);
            var simulation = new Simulation(map, (uint)seed + 1);
            // Nobody is in the house: only the way to it can keep the squad from taking it.
            var attackers = simulation.AddSquad(0, SquadType.Rifle, new(160, 34), MathF.PI);
            simulation.Submit(0, new ActCommand([attackers.Id], Deed.Storm, new(64, 34)));
            var hasBrokenOff = false;
            Run(simulation, 170, () => hasBrokenOff |= attackers.Tactics.HasGivenUp);
            if (hasBrokenOff) Interlocked.Increment(ref brokenOff);
            if (attackers.Fit.Count(man => simulation.Map.HouseAt(man.Position) == house) >= 2) Interlocked.Increment(ref inside);
        });
        Assert.True(brokenOff == 0, $"The storm was broken off on the way in {brokenOff} of {Runs} runs.");
        Assert.True(inside == Runs, $"The squad got into the house in {inside} of {Runs} runs.");
    }

    [Fact]
    public void A_storm_that_never_gets_to_the_door_does_not_speak_of_losses()
    {
        var map = new GameMap(120, 70);
        var house = House();
        map.AddBuilding(house);
        // Water nobody can cross lies between the squad and the house.
        for (var z = 0; z < 70; z++) map.Set(50, z, Terrain.Water);
        var simulation = new Simulation(map, 1);
        var attackers = simulation.AddSquad(0, SquadType.Rifle, new(30, 34), 0);
        simulation.Submit(0, new ActCommand([attackers.Id], Deed.Storm, new(64, 34)));
        var reports = new HashSet<string>();
        Run(simulation, 120, () =>
        {
            if (attackers.Tactics.Report is { } report) reports.Add(report);
        });
        Assert.Equal(8, Fit(simulation, 0));
        Assert.True(reports.Contains("Haus nicht genommen: niemand kam bis an die Tür"), $"The squad reported: {string.Join(" / ", reports)}");
        Assert.DoesNotContain(reports, report => report.Contains("Ausfälle"));
    }

    [Fact]
    public void A_squad_clears_a_house_with_a_grenade_through_the_door_and_room_by_room()
    {
        var taken = 0;
        var grenades = 0;
        Parallel.For(0, Runs, seed =>
        {
            var (simulation, house) = Storming((uint)seed + 1);
            Run(simulation, 180, () => Interlocked.Add(ref grenades, simulation.Events.OfType<BlastEvent>().Count()));
            var inside = simulation.Soldiers.Count(man => man.Squad.Player == 0 && man.Condition.IsConscious && simulation.Map.HouseAt(man.Position) == house);
            if (Fit(simulation, 1) == 0 && inside >= 2) Interlocked.Increment(ref taken);
        });
        Assert.True(taken >= Runs / 2, $"The house was taken in {taken} of {Runs} attacks.");
        Assert.True(grenades >= Runs / 2, $"Only {grenades} grenades in {Runs} attacks.");
    }

    [Fact]
    public void The_grenade_that_goes_in_first_does_not_hit_the_squad_that_threw_it()
    {
        // The squad gathers beside the door and not in front of it, waits for whoever is still on his way,
        // and nobody leaves his piece of wall between the call and the blast.
        var own = 0;
        var grenades = 0;
        Parallel.For(0, Runs, seed =>
        {
            var (simulation, _) = Storming((uint)seed + 1);
            var wounds = simulation.Soldiers.ToDictionary(man => man.Id, man => man.Condition.Wound);
            var thrown = new List<(Vector2 Place, int Player)>();
            Run(simulation, 180, () =>
            {
                foreach (var grenade in simulation.Events.OfType<GrenadeEvent>())
                    thrown.Add((new Vector2(grenade.To.X, grenade.To.Z), simulation.Soldiers.First(man => man.Id == grenade.SoldierId).Squad.Player));
                var blasts = simulation.Events.OfType<BlastEvent>().Where(blast => blast.Explosive == Explosive.HandGrenade)
                    .Select(blast => new Vector2(blast.Position.X, blast.Position.Z)).ToList();
                foreach (var blast in blasts)
                    if (thrown.MinBy(grenade => Vector2.Distance(grenade.Place, blast)).Player == 0) Interlocked.Increment(ref grenades);
                foreach (var man in simulation.Soldiers.Where(man => man.Condition.Wound > wounds[man.Id]))
                {
                    wounds[man.Id] = man.Condition.Wound;
                    if (man.Squad.Player != 0) continue;
                    if (blasts.Any(blast => Vector2.Distance(blast, man.Position) <= Balance.Default.Grenades.Radius
                        && thrown.MinBy(grenade => Vector2.Distance(grenade.Place, blast)).Player == 0)) Interlocked.Increment(ref own);
                }
            });
        });
        Assert.True(grenades >= Runs / 2, $"Only {grenades} grenades of the attackers in {Runs} attacks.");
        Assert.True(own <= Runs / 8, $"{own} attackers were hit by a grenade of their own squad in {Runs} attacks.");
    }

    [Fact]
    public void Beside_the_door_a_man_is_out_of_the_way_of_what_goes_off_in_the_room()
    {
        var map = new GameMap(120, 70);
        var house = House();
        map.AddBuilding(house);
        var simulation = new Simulation(map, 1);
        var grenades = simulation.World.Grenades;
        // The east room, with its door at (68, 32) and a window at (68, 34).
        var room = house.Rooms.Single(cells => cells.Contains((66, 33))).Select(cell => new Vector2(cell.X + 0.5f, cell.Z + 0.5f)).ToList();
        bool IsInView((int X, int Z) cell) => room.Any(place => grenades.GetsAt(place, 0, cell, 0));

        Assert.True(IsInView((69, 32)), "A man in front of the door is in the way.");
        Assert.True(IsInView((70, 32)), "A man two steps in front of the door is in the way.");
        Assert.True(IsInView((69, 34)), "A man in front of the window is in the way.");
        Assert.False(IsInView((69, 31)), "A man beside the door is behind the wall.");
        Assert.False(IsInView((69, 33)), "A man beside the door is behind the wall.");
    }

    [Fact]
    public void Nobody_throws_a_grenade_into_a_room_in_which_his_own_men_are()
    {
        var into = 0;
        Parallel.For(0, Runs, seed =>
        {
            var map = new GameMap(120, 70);
            var house = House();
            map.AddBuilding(house);
            var simulation = new Simulation(map, (uint)seed + 1);
            // Their own men hold the east room already, the enemy sits in the west one.
            var inside = simulation.AddSquad(0, SquadType.Rifle, new(80, 34), MathF.PI);
            var east = house.Rooms.Single(cells => cells.Contains((66, 33)));
            for (var i = 0; i < inside.Members.Count; i++)
            {
                var place = new Vector2(east[i * 2].X + 0.5f, east[i * 2].Z + 0.5f);
                (inside.Members[i].Position, inside.Members[i].Destination) = (place, place);
            }
            simulation.Submit(0, new MoveCommand([inside.Id], new Order(new(66.5f, 33.5f), MathF.PI, Formation.Line, Approach.Fast)));
            var attackers = simulation.AddSquad(0, SquadType.Rifle, new(92, 30), MathF.PI);
            simulation.Submit(0, new ActCommand([attackers.Id], Deed.Storm, new(64, 34)));
            var hasThrown = false;
            Run(simulation, 60, () => hasThrown |= simulation.Events.OfType<GrenadeEvent>()
                .Any(grenade => attackers.Members.Any(man => man.Id == grenade.SoldierId) && east.Contains(((int)MathF.Floor(grenade.To.X), (int)MathF.Floor(grenade.To.Z)))));
            if (hasThrown) Interlocked.Increment(ref into);
        });
        Assert.True(into == 0, $"A grenade went into the room with their own men in {into} of {Runs} attacks.");
    }
}
