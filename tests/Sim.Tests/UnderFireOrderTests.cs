using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>
/// Fire holds a squad down, but it does not make it deaf: on an order something has to happen
/// that the player can see, a way back has to work nearly always, and the squad says what it is
/// doing about the fire or what would get it out.
/// </summary>
public class UnderFireOrderTests
{
    private const int Battles = 12;
    private static readonly Vector2 Behind = new(170, 50);

    private sealed record Outcome(int AbleAtOrder, int Able, int AtGoal, int FarBack, int OutOfHouse, int StillAtPlace, float FirstMoved, int Smoke, HashSet<string> Lines, List<string> Said);

    /// <summary>A rifle squad behind a wall or in a house, a rifle squad and a machine gun coming at it over open ground.</summary>
    private static (Simulation Simulation, Squad Squad) Battle(uint seed, bool inHouse)
    {
        var map = new GameMap(220, 100);
        map.Fill(46, 30, 1, 40, Terrain.LowWall);
        // Something to fall back behind.
        map.Fill(167, 30, 1, 40, Terrain.LowWall);
        if (inHouse) map.AddBuilding(Houses.Plan(128, 46, 9, 8, 4, -1, 0));
        else map.Fill(128, 40, 1, 20, Terrain.LowWall);
        var simulation = new Simulation(map, seed);
        var squad = simulation.AddSquad(1, SquadType.Rifle, new(inHouse ? 124 : 132, 50), MathF.PI);
        simulation.Submit(1, new MoveCommand([squad.Id], new Order(new(inHouse ? 132 : 130, 50), MathF.PI, Formation.Line, Approach.Fast)));
        for (var tick = 0; tick < 25 * Simulation.TicksPerSecond; tick++) simulation.Step();
        simulation.AddSquad(0, SquadType.Rifle, new(44, 40), 0);
        simulation.AddSquad(0, SquadType.MachineGun, new(44, 60), 0);
        for (var tick = 0; tick < 30 * Simulation.TicksPerSecond; tick++) simulation.Step();
        return (simulation, squad);
    }

    private static bool IsAble(Soldier man) => man.Condition is { IsConscious: true, Wound: < Wound.Severe };

    private static Outcome After(Simulation simulation, Squad squad, Command? command, Vector2? goal = null, int seconds = 90)
    {
        var start = squad.Members.ToDictionary(man => man.Id, man => man.Position);
        var ableAtOrder = squad.Members.Count(IsAble);
        if (command is not null) simulation.Submit(1, command);
        var (first, smoke) = (float.MaxValue, 0);
        var (lines, said) = (new HashSet<string>(), new List<string>());
        for (var tick = 1; tick <= seconds * Simulation.TicksPerSecond; tick++)
        {
            simulation.Step();
            foreach (var happened in simulation.Events)
            {
                if (happened is RadioEvent radio && squad.Members.Any(man => man.Id == radio.SoldierId)) said.Add(radio.Text);
                if (happened is CallEvent call && squad.Members.Any(man => man.Id == call.SoldierId)) said.Add(call.Text);
            }
            if (tick % Simulation.TicksPerSecond != 0) continue;
            var state = simulation.TakeSnapshot(1);
            smoke = Math.Max(smoke, state.Smoke.Length);
            if (state.Squads.First(one => one.Id == squad.Id).Trouble is { } line) lines.Add(line);
            if (first == float.MaxValue && squad.Members.Any(man => IsAble(man) && Vector2.Distance(man.Position, start[man.Id]) > 3))
                first = tick / (float)Simulation.TicksPerSecond;
        }
        var able = squad.Members.Where(IsAble).ToList();
        return new(ableAtOrder, able.Count,
            goal is { } place ? able.Count(man => Vector2.Distance(man.Position, place) < 10) : 0,
            able.Count(man => man.Position.X - start[man.Id].X > 20),
            able.Count(man => simulation.Map.HouseAt(man.Position) is null),
            able.Count(man => Vector2.Distance(man.Position, start[man.Id]) < 6),
            first, smoke, lines, said);
    }

    private static List<Outcome> Fought(bool inHouse, Func<Squad, Command?> order, Vector2? goal = null) =>
        [.. Enumerable.Range(1, Battles).AsParallel().AsOrdered().Select(seed =>
        {
            var (simulation, squad) = Battle((uint)seed, inHouse);
            return After(simulation, squad, order(squad), goal);
        })];

    private static Command Back(Squad squad) => new MoveCommand([squad.Id], new Order(Behind));

    private static Command Retreat(Squad squad) => new ActCommand([squad.Id], Deed.BreakAway, default);

    [Fact]
    public void Ordered_back_from_a_wall_under_fire_a_squad_sets_off_at_once_and_most_arrive()
    {
        var battles = Fought(inHouse: false, Back, Behind);

        Assert.All(battles, battle => Assert.True(battle.FirstMoved <= 30, $"Nobody moved for {battle.FirstMoved} s."));
        var (able, there) = (battles.Sum(battle => battle.AbleAtOrder), battles.Sum(battle => battle.AtGoal));
        Assert.True(there >= 0.4f * able, $"Only {there} of {able} men are behind the wall they were sent to.");
    }

    [Fact]
    public void Told_to_fall_back_a_squad_behind_a_wall_is_away_within_the_minute()
    {
        var battles = Fought(inHouse: false, Retreat);

        Assert.All(battles, battle => Assert.True(battle.FirstMoved <= 15, $"Nobody moved for {battle.FirstMoved} s."));
        var (able, back) = (battles.Sum(battle => battle.AbleAtOrder), battles.Sum(battle => battle.FarBack));
        Assert.True(back >= 0.7f * able, $"Only {back} of {able} men got away.");
    }

    [Fact]
    public void Falling_back_under_fire_costs_a_squad_behind_a_wall_hardly_anybody()
    {
        var stayed = Fought(inHouse: false, _ => null).Sum(battle => battle.Able);
        var left = Fought(inHouse: false, Retreat).Sum(battle => battle.Able);

        Assert.True(left >= 0.85f * stayed, $"{left} men are left after falling back, {stayed} after staying.");
    }

    [Fact]
    public void Ordered_forward_into_the_fire_a_squad_held_down_stays_in_cover_and_says_what_would_help()
    {
        var stayed = Fought(inHouse: false, _ => null).Sum(battle => battle.Able);
        var battles = Fought(inHouse: false, squad => new MoveCommand([squad.Id], new Order(new(100, 50))));

        Assert.True(battles.Sum(battle => battle.Able) >= 0.85f * stayed, "The order forward cost men who were held down.");
        var told = battles.Count(battle => battle.Lines.Any(line => line.EndsWith("Feuerschutz, Rauch oder „Zurückziehen“ hilft")));
        Assert.True(told >= Battles * 2 / 3, $"Only {told} of {Battles} squads said what would help.");
    }

    [Fact]
    public void A_few_steps_back_out_of_cover_into_the_open_are_refused_with_a_reason()
    {
        var battles = Fought(inHouse: false, squad => new MoveCommand([squad.Id], new Order(new(139, 59))));

        var told = battles.Count(battle => battle.Lines.Contains("Bleibt in Deckung, der befohlene Platz liegt im Feuer"));
        Assert.True(told >= Battles * 2 / 3, $"Only {told} of {Battles} squads said why they stay.");
        var (able, there) = (battles.Sum(battle => battle.Able), battles.Sum(battle => battle.StillAtPlace));
        Assert.True(there >= 0.8f * able, $"Only {there} of {able} men stayed behind the wall.");
    }

    [Fact]
    public void Out_of_a_house_under_fire_a_squad_lays_smoke_and_most_who_are_left_reach_the_wall_behind()
    {
        var battles = Fought(inHouse: true, Back, Behind);

        Assert.All(battles, battle => Assert.True(battle.FirstMoved <= 30, $"Nobody moved for {battle.FirstMoved} s."));
        Assert.True(battles.Sum(battle => battle.Smoke) >= 2 * Battles, $"Only {battles.Sum(battle => battle.Smoke)} clouds of smoke in {Battles} battles.");
        var (able, there) = (battles.Sum(battle => battle.Able), battles.Sum(battle => battle.AtGoal));
        Assert.True(there >= 0.6f * able, $"Only {there} of the {able} men left are behind the wall.");
    }

    [Fact]
    public void Told_to_fall_back_out_of_a_house_a_squad_goes_behind_it_and_does_not_come_back_in()
    {
        var battles = Fought(inHouse: true, Retreat);

        Assert.All(battles, battle => Assert.True(battle.FirstMoved <= 20, $"Nobody moved for {battle.FirstMoved} s."));
        var outside = battles.Sum(battle => battle.OutOfHouse);
        Assert.True(outside >= 1.5f * Battles, $"Only {outside} men are out of the house after a minute and a half.");
    }

    [Fact]
    public void A_leader_flat_on_the_ground_still_passes_on_the_way_back()
    {
        var (simulation, squad) = Battle(1, inHouse: false);
        var leader = squad.Leader!;
        simulation.Submit(1, Back(squad));
        var isFallingBack = false;
        for (var tick = 0; tick < 5 * Simulation.TicksPerSecond && !isFallingBack; tick++)
        {
            leader.Condition.Suppress(100, fromFlank: false);
            simulation.Step();
            Assert.Equal(Pressure.Paralysed, leader.Condition.Pressure);
            isFallingBack = squad.Tactics.Drill == Drill.BreakAway;
        }

        Assert.True(isFallingBack, $"The squad is still in {squad.Tactics.Drill}.");
    }

    [Fact]
    public void A_squad_of_badly_wounded_men_says_so_and_does_not_claim_to_set_off()
    {
        var simulation = new Simulation(new GameMap(200, 80), 3);
        var squad = simulation.AddSquad(1, SquadType.Rifle, new(60, 40), 0);
        simulation.Step();
        foreach (var man in squad.Members)
        {
            simulation.World.Combat.Strike(man, Wound.Severe);
            man.Condition.Bandage();
        }

        var outcome = After(simulation, squad, new MoveCommand([squad.Id], new Order(new(120, 40))), seconds: 5);

        Assert.DoesNotContain("Verstanden. Rücken vor.", outcome.Said);
        Assert.Equal(["Nur noch Schwerverwundete, brauchen einen Sanitäter"], outcome.Lines);
    }

    private static (Simulation Simulation, Squad Squad) Field()
    {
        var simulation = new Simulation(new GameMap(200, 80), 3);
        var squad = simulation.AddSquad(1, SquadType.Rifle, new(60, 40), 0);
        simulation.Step();
        return (simulation, squad);
    }

    private static string? LineOf(Simulation simulation) => simulation.TakeSnapshot(1).Squads.First(squad => squad.Player == 1).Trouble;

    private static void Break(Squad squad)
    {
        foreach (var man in squad.Members) man.Condition.ChangeMorale(-1000);
    }

    [Fact]
    public void Broken_men_who_lie_there_are_not_said_to_flee()
    {
        var (simulation, squad) = Field();
        Break(squad);
        simulation.Step();

        Assert.Equal("In Panik, fängt sich in Ruhe wieder: ein Trupp daneben hilft", LineOf(simulation));
    }

    [Fact]
    public void Only_broken_men_who_run_are_said_to_flee()
    {
        var (simulation, squad) = Field();
        simulation.AddSquad(0, SquadType.Rifle, new(90, 40), MathF.PI);
        var (isSeenFleeing, isSeenLying) = (false, false);
        for (var tick = 0; tick < 30 * Simulation.TicksPerSecond; tick++)
        {
            Break(squad);
            simulation.Step();
            if (LineOf(simulation) is not { } line) continue;
            var fit = squad.Fit.ToList();
            var moving = fit.Count(man => man.Velocity.LengthSquared() > 0.05f);
            if (line == "Flieht")
            {
                isSeenFleeing = true;
                Assert.True(moving * 2 >= fit.Count, "Said to flee, but most of them stay where they are.");
            }
            else if (line.StartsWith("In Panik,"))
            {
                isSeenLying = true;
                Assert.True(moving * 2 < fit.Count, "Most of them run, but nothing says so.");
                Assert.EndsWith(squad.IsUnderFire(10) ? "Feuerschutz oder Rauch hilft" : "ein Trupp daneben hilft", line);
            }
        }

        Assert.True(isSeenFleeing);
        Assert.True(isSeenLying);
    }

    [Theory]
    [InlineData(Stance.Prone, "Liegt unter Feuer fest: Feuerschutz, Rauch oder „Zurückziehen“ hilft")]
    [InlineData(Stance.Kneeling, "Wird niedergehalten: Feuerschutz, Rauch oder „Zurückziehen“ hilft")]
    public void Only_men_who_lie_there_are_said_to_lie(Stance stance, string expected)
    {
        var (simulation, squad) = Field();
        foreach (var man in squad.Members)
        {
            man.Condition.Suppress(70, fromFlank: false);
            man.Stance = stance;
        }

        Assert.Equal(expected, LineOf(simulation));
    }
}
