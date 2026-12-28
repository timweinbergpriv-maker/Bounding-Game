using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>Men who keep their eyes and their rifles on one thing at a time, and houses that are held properly.</summary>
public class CalmTests
{
    private const int Runs = 24;

    private static Building House() => Houses.Plan(60, 30, 9, 8, 4, -1, 0);

    /// <summary>A squad in the open with one enemy squad to its left front and one to its right rear.</summary>
    private static (Simulation Simulation, Squad Squad) BetweenTwoEnemies(int seed)
    {
        var simulation = new Simulation(new GameMap(200, 160), (uint)seed);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(100, 80), 0);
        simulation.AddSquad(1, SquadType.Rifle, new(160, 60), MathF.PI);
        simulation.AddSquad(1, SquadType.Rifle, new(60, 125), 0);
        return (simulation, squad);
    }

    [Fact]
    public void Between_two_enemies_a_man_fires_at_one_instead_of_looking_from_one_to_the_other()
    {
        int dropped = 0, begun = 0;
        float glances = 0, minutes = 0;
        Parallel.For(1, Runs + 1, seed =>
        {
            var (simulation, squad) = BetweenTwoEnemies(seed);
            var last = squad.Members.ToDictionary(m => m.Id, m => (Action: (SoldierAction?)null, Since: 0, Facing: m.WantedFacing));
            for (var tick = 0; tick < 40 * Simulation.TicksPerSecond; tick++)
            {
                simulation.Step();
                foreach (var man in squad.Members.Where(m => m.Condition.IsConscious))
                {
                    var was = last[man.Id];
                    var isAtRest = man.Activity == Activity.Idle;
                    var turn = MathF.Abs(MathF.IEEERemainder(man.WantedFacing - was.Facing, MathF.Tau));
                    lock (squad)
                    {
                        if (isAtRest) minutes += Simulation.TickSeconds / 60;
                        if (isAtRest && turn > MathF.PI / 4) glances++;
                        if (!ReferenceEquals(was.Action, man.Action) && was.Action is FireAction)
                        {
                            begun++;
                            // Given up within a second and without a shot: he only looked.
                            if (simulation.Tick - was.Since < Simulation.TicksPerSecond && man.LastShotTick < was.Since && man.Action is FireAction) dropped++;
                        }
                    }
                    last[man.Id] = (man.Action, ReferenceEquals(was.Action, man.Action) ? was.Since : simulation.Tick, man.WantedFacing);
                }
            }
        });

        Assert.True(dropped < 0.05 * begun, $"{dropped} of {begun} times a man turned to another enemy before he had fired.");
        Assert.True(glances / minutes < 3, $"{glances / minutes:0.0} times a minute a man at rest looked somewhere else altogether.");
    }

    [Fact]
    public void In_a_house_nobody_lies_down_to_keep_watch()
    {
        float lying = 0, indoors = 0;
        Parallel.For(1, Runs + 1, seed =>
        {
            var map = new GameMap(200, 70);
            var house = House();
            map.AddBuilding(house);
            var simulation = new Simulation(map, (uint)seed);
            var squad = simulation.AddSquad(0, SquadType.Rifle, new(50, 34), 0);
            simulation.AddSquad(1, SquadType.Rifle, new(170, 34), MathF.PI);
            simulation.Submit(0, new MoveCommand([squad.Id], new Order(new(64, 34), 0, Formation.Line)));
            for (var tick = 0; tick < 90 * Simulation.TicksPerSecond; tick++)
            {
                simulation.Step();
                if (tick % Simulation.TicksPerSecond != 0) continue;
                foreach (var man in squad.Members)
                {
                    // Whoever is hit badly or cannot lift his head for the fire has every reason to lie.
                    var isAble = man.Condition is { IsConscious: true, Wound: < Wound.Severe, Pressure: < Pressure.Pinned };
                    if (!isAble || map.HouseAt(man.Position) != house || man.Activity != Activity.Idle) continue;
                    lock (house)
                    {
                        indoors++;
                        if (man.Stance == Stance.Prone) lying++;
                    }
                }
            }
        });

        Assert.True(indoors > 200 * Runs, $"The squad spent only {indoors / Runs:0} man-seconds in the house.");
        Assert.True(lying < 0.05 * indoors, $"{100 * lying / indoors:0} % of the time in the house the men lay flat.");
    }

    [Fact]
    public void Men_who_have_reached_their_windows_are_left_there()
    {
        var map = new GameMap(120, 70);
        var house = House();
        map.AddBuilding(house);
        var simulation = new Simulation(map, 3);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(40, 34), 0);
        simulation.Submit(0, new MoveCommand([squad.Id], new Order(new(64, 34), MathF.PI, Formation.Line)));
        for (var tick = 0; tick < 60 * Simulation.TicksPerSecond; tick++) simulation.Step();
        Assert.All(squad.Members, man => Assert.Same(house, map.HouseAt(man.Position)));

        // From now on nobody has a reason to move, or even to be told his place again.
        var places = squad.Members.ToDictionary(m => m.Id, m => m.Position);
        var orders = 0;
        for (var tick = 0; tick < 30 * Simulation.TicksPerSecond; tick++)
        {
            simulation.Step();
            orders += squad.Members.Count(m => m.OrderedPlace is not null);
        }
        Assert.Equal(0, orders);
        Assert.All(squad.Members, man => Assert.True(Vector2.Distance(places[man.Id], man.Position) < 0.3f));
    }

    [Fact]
    public void Ordered_into_a_house_the_squad_goes_in_to_the_last_man_even_with_an_enemy_in_view()
    {
        int inside = 0, fit = 0;
        Parallel.For(1, 3 * Runs + 1, seed =>
        {
            var map = new GameMap(360, 300);
            var house = Houses.Plan(180, 150, 9, 8, 4, -1, 0);
            map.AddBuilding(house);
            var simulation = new Simulation(map, (uint)seed);
            var centre = new Vector2(184.5f, 154);
            var squad = simulation.AddSquad(0, SquadType.Rifle, centre + Formations.Direction(seed * 1.3f) * 45, 0);
            // The enemy stands in the open well over a hundred metres off, somewhere else each time.
            simulation.AddSquad(1, SquadType.Rifle, centre + Formations.Direction(seed * 1.3f + 2.2f) * 140, 0);
            simulation.Submit(0, new MoveCommand([squad.Id], new Order(centre, seed * 0.9f, Formation.Line)));
            for (var tick = 0; tick < 120 * Simulation.TicksPerSecond; tick++) simulation.Step();

            // Whoever is down or has lost his nerve is excused.
            var able = squad.Members.Where(m => m.Condition is { IsConscious: true, Wound: < Wound.Severe, Spirit: not Spirit.Broken, Pressure: < Pressure.Pinned }).ToList();
            Interlocked.Add(ref fit, able.Count);
            Interlocked.Add(ref inside, able.Count(m => map.HouseAt(m.Position) == house));
        });

        Assert.True(inside >= 0.9 * fit, $"Only {inside} of {fit} men who could walk were in the house after two minutes.");
    }

    [Fact]
    public void The_last_man_of_a_squad_gathers_himself_once_it_is_quiet()
    {
        var condition = new Condition(new RandomStream(5, 0));
        condition.ChangeMorale(-100);
        Assert.Equal(Spirit.Broken, condition.Spirit);

        // Under fire and alone he does not get up again.
        for (var tick = 0; tick < 60 * Simulation.TicksPerSecond; tick++)
        {
            if (tick % 40 == 0) condition.Suppress(1, fromFlank: false);
            condition.Pass(Simulation.TickSeconds, 0, isCrawling: false, isAlone: true, squadFiresBack: false);
        }
        Assert.Equal(Spirit.Broken, condition.Spirit);

        // Two quiet minutes later he is himself again, although nobody has come to him.
        for (var tick = 0; tick < 120 * Simulation.TicksPerSecond; tick++)
            condition.Pass(Simulation.TickSeconds, 0, isCrawling: false, isAlone: true, squadFiresBack: false);
        Assert.NotEqual(Spirit.Broken, condition.Spirit);
    }
}
