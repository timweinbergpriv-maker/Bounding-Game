using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>Fighting on the way and at a few steps: nobody walks past an enemy or stands beside him doing nothing.</summary>
public class CloseQuartersTests
{
    private const int Runs = 60;

    private static void Run(Simulation simulation, float seconds, Action? afterEachStep = null)
    {
        for (var i = 0; i < seconds * Simulation.TicksPerSecond; i++)
        {
            simulation.Step();
            afterEachStep?.Invoke();
        }
    }

    private static bool CanFight(Soldier soldier) => soldier.Condition is { IsConscious: true, Wound: < Wound.Severe };

    private static int ShotsOf(Simulation simulation, int player, Func<Soldier, bool>? when = null) =>
        simulation.Events.OfType<ShotEvent>().Select(shot => simulation.Soldiers[shot.SoldierId])
            .Count(shooter => shooter.Squad.Player == player && (when is null || when(shooter)));

    /// <summary>
    /// Seconds in which two enemies who can fight have been within four metres of each other for
    /// two seconds with nothing but air or smoke between them, and neither of them has fired for three.
    /// </summary>
    private static int IdleSecondsSideBySide(Simulation simulation, float seconds, Action? beforeEachStep = null)
    {
        var idle = 0;
        var closeSince = new Dictionary<(int, int), int>();
        for (var tick = 0; tick < seconds * Simulation.TicksPerSecond; tick++)
        {
            beforeEachStep?.Invoke();
            simulation.Step();
            if (tick % Simulation.TicksPerSecond != 0) continue;
            foreach (var man in simulation.Soldiers.Where(s => s.Squad.Player == 0 && CanFight(s)))
            {
                foreach (var enemy in simulation.Soldiers.Where(s => s.Squad.Player == 1 && CanFight(s)))
                {
                    var pair = (man.Id, enemy.Id);
                    // Round the corner of a house they may well lie two steps apart and not know it.
                    if (Vector2.Distance(man.Position, enemy.Position) > 4
                        || Trace.Visibility(simulation.Map, man.Eyes, enemy.Top) < 0.5f)
                    {
                        closeSince.Remove(pair);
                        continue;
                    }
                    if (!closeSince.TryAdd(pair, tick) && tick - closeSince[pair] >= 2 * Simulation.TicksPerSecond
                        && simulation.Tick - Math.Max(man.LastShotTick, enemy.LastShotTick) >= 3 * Simulation.TicksPerSecond)
                        idle++;
                }
            }
        }
        return idle;
    }

    [Theory]
    [InlineData(Approach.Careful)]
    [InlineData(Approach.Fast)]
    [InlineData(Approach.Stealthy)]
    public void A_squad_on_its_way_shoots_back_within_moments(Approach approach)
    {
        var delays = new List<float>();
        Parallel.For(1, Runs + 1, seed =>
        {
            var simulation = new Simulation(new GameMap(220, 80), (uint)seed);
            simulation.AddSquad(0, SquadType.Rifle, new(20, 40), 0);
            simulation.AddSquad(1, SquadType.Rifle, new(170, 40), MathF.PI);
            simulation.Submit(0, new MoveCommand([0], new Order(new(150, 40), 0, Formation.Line, approach)));
            int firstIncoming = -1, firstOwn = -1;
            Run(simulation, 60, () =>
            {
                if (firstIncoming < 0 && ShotsOf(simulation, 1) > 0) firstIncoming = simulation.Tick;
                if (firstOwn < 0 && ShotsOf(simulation, 0) > 0) firstOwn = simulation.Tick;
            });
            lock (delays) delays.Add(firstOwn < 0 ? 60 : (firstOwn - firstIncoming) * Simulation.TickSeconds);
        });
        delays.Sort();
        Assert.True(delays[Runs * 9 / 10] <= 4, $"In one of ten battles the first own shot came {delays[Runs * 9 / 10]:F1} s after the enemy's.");
    }

    [Fact]
    public void Told_to_run_on_whatever_happens_the_men_stop_for_a_shot_now_and_then()
    {
        int fromTheMove = 0, arrived = 0;
        Parallel.For(1, Runs + 1, seed =>
        {
            var simulation = new Simulation(new GameMap(220, 80), (uint)seed);
            var squad = simulation.AddSquad(0, SquadType.Rifle, new(20, 40), 0);
            simulation.AddSquad(1, SquadType.Medic, new(120, 70), -MathF.PI / 2);
            simulation.Submit(0, new MoveCommand([0], new Order(new(110, 20), 0, Formation.Line, Approach.Fast, Freedom.Tight)));
            var shots = 0;
            Run(simulation, 40, () => shots += ShotsOf(simulation, 0, shooter => shooter.Action is MoveAction));
            Interlocked.Add(ref fromTheMove, shots);
            if (squad.Fit.Any(m => m.OrderedPlace is null)) Interlocked.Increment(ref arrived);
        });
        Assert.True(fromTheMove >= 5 * Runs, $"{fromTheMove / (float)Runs:F1} shots were fired from the move per battle.");
        Assert.True(arrived >= 0.7 * Runs, $"The squad got through in {arrived} of {Runs} battles.");
    }

    [Fact]
    public void A_squad_in_a_hurry_fights_its_way_forward_once_it_is_shot_at()
    {
        var fought = 0;
        Parallel.For(1, Runs + 1, seed =>
        {
            var simulation = new Simulation(new GameMap(220, 80), (uint)seed);
            var squad = simulation.AddSquad(0, SquadType.Rifle, new(20, 40), 0);
            simulation.AddSquad(1, SquadType.Rifle, new(170, 40), MathF.PI);
            simulation.Submit(0, new MoveCommand([0], new Order(new(150, 40), 0, Formation.Line, Approach.Fast)));
            var underFireSince = -1;
            for (var tick = 0; tick < 60 * Simulation.TicksPerSecond; tick++)
            {
                simulation.Step();
                if (underFireSince < 0 && squad.IsUnderFire(1)) underFireSince = tick;
                if (underFireSince < 0 || tick - underFireSince > 5 * Simulation.TicksPerSecond) continue;
                if (squad.Tactics.Drill == Drill.March) continue;
                Interlocked.Increment(ref fought);
                break;
            }
        });
        Assert.True(fought >= 0.9 * Runs, $"The squad took up the fight within five seconds in {fought} of {Runs} battles.");
    }

    [Fact]
    public void Squads_that_run_into_each_other_never_stand_side_by_side_without_fighting()
    {
        var idle = 0;
        Parallel.For(1, Runs + 1, seed =>
        {
            // Where they start, how they move and what stands in between is different every time.
            var dice = new Random(seed);
            var map = new GameMap(120, 80);
            for (var i = 0; i < 60; i++)
                map.Set(dice.Next(30, 90), dice.Next(5, 75), dice.Next(3) == 0 ? Terrain.Hedge : Terrain.Tree);
            var simulation = new Simulation(map, (uint)seed);
            var types = new[] { SquadType.Rifle, SquadType.Rifle, SquadType.Engineer, SquadType.MachineGun };
            var west = new Vector2(dice.Next(12, 28), dice.Next(15, 65));
            var east = new Vector2(dice.Next(92, 108), dice.Next(15, 65));
            simulation.AddSquad(0, types[dice.Next(types.Length)], west, 0);
            simulation.AddSquad(1, types[dice.Next(types.Length)], east, MathF.PI);
            var place = new Vector2(dice.Next(50, 70), dice.Next(25, 55));
            var approaches = Enum.GetValues<Approach>();
            var formations = Enum.GetValues<Formation>();
            simulation.Submit(0, new MoveCommand([0], new Order(place, null,
                formations[dice.Next(formations.Length)], approaches[dice.Next(approaches.Length)])));
            simulation.Submit(1, new MoveCommand([1], new Order(place, null,
                formations[dice.Next(formations.Length)], approaches[dice.Next(approaches.Length)])));
            Interlocked.Add(ref idle, IdleSecondsSideBySide(simulation, 150));
        });
        Assert.True(idle <= Runs / 10, $"Enemies stood side by side without a shot for {idle} seconds in {Runs} battles.");
    }

    [Fact]
    public void In_the_village_enemies_do_not_stand_side_by_side_without_fighting()
    {
        const int matches = 8;
        var idle = 0;
        Parallel.For(1, matches + 1, seed =>
        {
            var simulation = VillageMatch.Create((uint)seed);
            var bot = new GarrisonBot(1, simulation.Map);
            var points = simulation.Map.CapturePoints;
            var number = 0;
            foreach (var squad in simulation.Squads.Where(s => s.Player == 0))
            {
                var place = points[number % points.Count] + new Vector2(8, (number % 3 - 1) * 6);
                var approach = number++ % 2 == 0 ? Approach.Fast : Approach.Careful;
                simulation.Submit(0, new MoveCommand([squad.Id], new Order(place, 0, Formation.Line, approach)));
            }
            var seconds = IdleSecondsSideBySide(simulation, 240, () =>
            {
                foreach (var command in bot.Think(simulation.TakeSnapshot(1))) simulation.Submit(1, command);
            });
            Interlocked.Add(ref idle, seconds);
        });
        Assert.True(idle <= matches, $"Enemies stood side by side without a shot for {idle} seconds in {matches} matches.");
    }

    [Fact]
    public void A_man_notices_an_enemy_who_stands_right_behind_him()
    {
        var simulation = new Simulation(new GameMap(100, 60), 3);
        var front = simulation.AddSquad(0, SquadType.Medic, new(50, 30), 0);
        var behind = simulation.AddSquad(1, SquadType.Medic, new(46, 30), 0);
        // Those behind may not shoot first, so it is up to the others to notice them.
        simulation.Submit(1, new MoveCommand([behind.Id], new Order(new(46, 30), 0, Formation.Line, FireRule: FireRule.Hold)));

        var shots = 0;
        Run(simulation, 3, () => shots += ShotsOf(simulation, 0));

        Assert.True(shots > 0, "Nobody turned round and fired.");
    }

    [Fact]
    public void Far_behind_his_back_a_man_notices_nothing()
    {
        var simulation = new Simulation(new GameMap(120, 60), 3);
        var front = simulation.AddSquad(0, SquadType.Medic, new(80, 30), 0);
        var behind = simulation.AddSquad(1, SquadType.Medic, new(50, 30), 0);

        // Asked of the eyes of each man: at a halt one of the squad turns round to watch the rear.
        Assert.All(front.Members, man => Assert.All(behind.Members, enemy => Assert.Equal(0,
            simulation.World.Perception.NoticeRate(man, enemy, Vector2.Distance(man.Position, enemy.Position)))));
    }

    [Fact]
    public void In_thick_smoke_enemies_a_few_steps_apart_still_see_and_fight_each_other()
    {
        var simulation = new Simulation(new GameMap(100, 60), 5);
        simulation.AddSquad(0, SquadType.Medic, new(48, 30), 0);
        for (var i = 0; i < 3; i++) simulation.World.Smoke.Add(new Vector2(50, 29 + i));
        Run(simulation, 6);
        simulation.AddSquad(1, SquadType.Medic, new(51, 30), MathF.PI);

        int own = 0, theirs = 0;
        Run(simulation, 3, () =>
        {
            own += ShotsOf(simulation, 0);
            theirs += ShotsOf(simulation, 1);
        });

        Assert.True(own > 0 && theirs > 0, $"Shots in the smoke: {own} and {theirs}.");
    }

    [Fact]
    public void Smoke_still_hides_whoever_is_further_away()
    {
        var simulation = new Simulation(new GameMap(100, 60), 5);
        var squad = simulation.AddSquad(0, SquadType.Medic, new(40, 30), 0);
        for (var i = 0; i < 3; i++) simulation.World.Smoke.Add(new Vector2(50, 29 + i));
        Run(simulation, 6);
        simulation.AddSquad(1, SquadType.Medic, new(60, 30), MathF.PI);

        Run(simulation, 10);

        Assert.All(squad.Members, man => Assert.DoesNotContain(man.Knowledge.Contacts, contact => contact.IsVisible));
    }

    [Fact]
    public void Under_a_fire_ban_nobody_shoots_first_even_at_a_few_steps()
    {
        var simulation = new Simulation(new GameMap(100, 60), 9);
        var first = simulation.AddSquad(0, SquadType.Medic, new(48, 30), 0);
        var second = simulation.AddSquad(1, SquadType.Medic, new(53, 30), MathF.PI);
        simulation.Submit(0, new MoveCommand([first.Id], new Order(new(48, 30), 0, Formation.Line, FireRule: FireRule.Hold)));
        simulation.Submit(1, new MoveCommand([second.Id], new Order(new(53, 30), MathF.PI, Formation.Line, FireRule: FireRule.Hold)));

        var shots = 0;
        Run(simulation, 10, () => shots += simulation.Events.OfType<ShotEvent>().Count());

        Assert.Equal(0, shots);
    }

    [Fact]
    public void A_broken_man_runs_from_an_enemy_who_comes_close()
    {
        var simulation = new Simulation(new GameMap(120, 60), 4);
        var squad = simulation.AddSquad(0, SquadType.Medic, new(50, 30), 0);
        foreach (var man in squad.Members) man.Condition.ChangeMorale(-100);
        var enemies = simulation.AddSquad(1, SquadType.Medic, new(62, 30), MathF.PI);
        simulation.Submit(1, new MoveCommand([enemies.Id], new Order(new(62, 30), MathF.PI, Formation.Line, FireRule: FireRule.Hold)));
        var start = squad.Centre;

        Run(simulation, 8);

        Assert.All(squad.Members.Where(m => m.Condition.Spirit == Spirit.Broken),
            man => Assert.True(Vector2.Distance(man.Position, enemies.Centre) > Vector2.Distance(start, enemies.Centre) + 5,
                $"{man.Id} stayed at {man.Position}."));
    }
}
