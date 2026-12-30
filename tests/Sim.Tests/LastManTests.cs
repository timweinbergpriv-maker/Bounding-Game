using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>The last man of a squad who can still fight goes over to a squad nearby and belongs to it from then on.</summary>
public class LastManTests
{
    private const string Gone = "Aufgelöst, der letzte Mann ist beim Nachbartrupp";
    private const string Farewell = "Trupp aufgerieben. Schließe mich an.";

    /// <summary>Two rifle squads of one side on open ground. Of the first only one man is left, the second has lost one.</summary>
    private static Simulation TwoSquads(out Soldier last, out Squad old, out Squad others, float apart = 25, int lostByOthers = 1)
    {
        var simulation = new Simulation(new GameMap(160, 60), 3);
        old = simulation.AddSquad(0, SquadType.Rifle, new(30, 30), 0);
        others = simulation.AddSquad(0, SquadType.Rifle, new(30 + apart, 30), 0);
        var only = last = old.Members[^1];
        Kill(old.Members.Where(man => man != only));
        Kill(others.Members.Take(lostByOthers));
        return simulation;
    }

    private static void Kill(IEnumerable<Soldier> men)
    {
        var random = new RandomStream(1, 0);
        foreach (var man in men.ToList())
        {
            man.Condition.Suffer(Wound.Dead, random);
            man.Squad.LosesLeader(man);
        }
    }

    private static bool Run(Simulation simulation, float seconds, Func<bool>? until = null)
    {
        for (var i = 0; i < seconds * Simulation.TicksPerSecond; i++)
        {
            if (until?.Invoke() == true) return true;
            simulation.Step();
        }
        return until?.Invoke() == true;
    }

    [Fact]
    public void With_nothing_going_on_he_joins_a_weakened_squad_close_by_and_walks_over()
    {
        var simulation = TwoSquads(out var last, out var old, out var others);

        Assert.False(Run(simulation, 12, () => last.Squad != old), "He left before he had waited to see whether anybody gets up again.");
        Assert.True(Run(simulation, 15, () => last.Squad == others), "He stayed alone.");
        Assert.True(last.IsAway, "He counts for his new squad before he is with it.");
        Assert.DoesNotContain(last, old.Members);
        Assert.Equal(Gone, simulation.TakeSnapshot(0).Squads.First(squad => squad.Id == old.Id).Trouble);

        Assert.True(Run(simulation, 90, () => !last.IsAway), "He never arrived.");
        Assert.Contains(last, others.Fit);
        Assert.True(Vector2.Distance(last.Position, others.Centre) < 15, "He is not with his new squad.");
        // The new squad stays as large as a squad is.
        Assert.Equal(Balance.Default.Squads[SquadType.Rifle].Size, others.Members.Count(man => man.Condition.IsAlive));
    }

    [Fact]
    public void He_says_so_on_the_radio_while_he_still_belongs_to_his_old_squad()
    {
        var simulation = TwoSquads(out var last, out var old, out var others);
        var heard = new List<int>();
        for (var i = 0; i < 30 * Simulation.TicksPerSecond && last.Squad == old; i++)
        {
            simulation.Step();
            var snapshot = simulation.TakeSnapshot(0);
            heard.AddRange(snapshot.Events.OfType<RadioEvent>().Where(message => message.Text == Farewell)
                .Select(message => snapshot.Soldiers.First(soldier => soldier.Id == message.SoldierId).SquadId));
        }

        Assert.Same(others, last.Squad);
        Assert.Equal([old.Id], heard);
    }

    [Fact]
    public void He_obeys_the_orders_of_his_new_squad()
    {
        var simulation = TwoSquads(out var last, out _, out var others);
        Assert.True(Run(simulation, 120, () => last.Squad == others && !last.IsAway));
        var target = new Vector2(120, 30);

        simulation.Submit(0, new MoveCommand([others.Id], new Order(target)));

        Assert.True(Run(simulation, 120, () => Vector2.Distance(last.Position, target) < 15), "He did not come along.");
    }

    [Fact]
    public void A_squad_at_full_strength_has_no_room_for_him()
    {
        var simulation = TwoSquads(out var last, out var old, out _, lostByOthers: 0);

        Run(simulation, 40);

        Assert.Same(old, last.Squad);
    }

    [Fact]
    public void He_stays_where_he_is_told_to_do_exactly_as_ordered()
    {
        var simulation = TwoSquads(out var last, out var old, out _);
        simulation.Submit(0, new ConductCommand([old.Id], Freedom: Freedom.Tight));

        Run(simulation, 40);

        Assert.Same(old, last.Squad);
    }

    [Fact]
    public void Without_a_fight_he_does_not_walk_far_and_first_goes_where_he_was_sent()
    {
        // The other squad is too far for a walk across quiet ground.
        var simulation = TwoSquads(out var last, out var old, out _, apart: 70);
        Run(simulation, 40);
        Assert.Same(old, last.Squad);

        // And while he is on his way to where the player sent him he does not turn off, however near they are.
        simulation = TwoSquads(out last, out old, out _);
        simulation.Step();
        simulation.Submit(0, new MoveCommand([old.Id], new Order(new(150, 34), Approach: Approach.Careful)));
        Run(simulation, 30);
        Assert.NotNull(last.OrderedPlace);
        Assert.Same(old, last.Squad);
    }

    [Fact]
    public void In_a_fight_he_goes_farther_to_find_a_squad()
    {
        var simulation = TwoSquads(out var last, out var old, out var others, apart: 70);
        old.LastUnderFireTick = simulation.Tick;

        Assert.True(Run(simulation, 25, () => last.Squad == others), "He stayed alone in the fight.");
    }

    [Fact]
    public void He_does_not_leave_a_comrade_who_bleeds_next_to_him()
    {
        var simulation = new Simulation(new GameMap(160, 60), 3);
        var old = simulation.AddSquad(0, SquadType.Rifle, new(30, 30), 0);
        var others = simulation.AddSquad(0, SquadType.Rifle, new(55, 30), 0);
        var (last, down) = (old.Members[^1], old.Members[^2]);
        Kill(old.Members.Where(man => man != last && man != down));
        Kill(others.Members.Take(1));
        simulation.World.Combat.Strike(down, Wound.Critical);
        Assert.True(down.Condition is { IsConscious: false, IsBleeding: true });

        var seconds = 0f;
        for (; seconds < 40 && down.Condition.IsBleeding; seconds += Simulation.TickSeconds)
        {
            simulation.Step();
            Assert.Same(old, last.Squad);
        }
        Assert.True(seconds > 20, "The bleeding stopped before he could have left.");
    }

    [Fact]
    public void He_stays_at_the_base_where_new_men_come_for_his_squad()
    {
        var simulation = new Simulation(VillageMatch.CreateMap(), 1);
        simulation.BeginOperation();
        var rifles = simulation.Squads.First(squad => squad is { Player: 0, Type: SquadType.Rifle });
        var last = rifles.Members[^1];
        Kill(rifles.Members.Where(man => man != last));
        foreach (var squad in simulation.Squads.Where(squad => squad.Player == 0 && squad != rifles)) Kill(squad.Members.Take(1));
        Assert.Contains(simulation.Squads, squad => squad.Player == 0 && squad != rifles && squad.Type.IsFighting() && squad.Room > 0
            && squad.Fit.Any(man => Vector2.Distance(man.Position, last.Position) < 40));

        Run(simulation, 40);

        Assert.Same(rifles, last.Squad);
    }

    [Fact]
    public void Squads_that_a_mission_calls_by_name_keep_their_men()
    {
        var simulation = new Simulation(new GameMap(160, 60), 3);
        var stage = new Stage(simulation, 0, null);
        var alfa = stage.Add("Alfa", 0, SquadType.Rifle, new(30, 30), 0);
        var bravo = stage.Add("Bravo", 0, SquadType.Rifle, new(55, 30), 0);
        var last = alfa.Members[^1];
        Kill(alfa.Members.Where(man => man != last));
        Kill(bravo.Members.Take(1));

        Run(simulation, 40);

        Assert.Same(alfa, stage["Alfa"]);
        Assert.Same(alfa, last.Squad);
    }

    [Fact]
    public void A_match_with_a_man_on_his_way_to_his_new_squad_is_saved()
    {
        var simulation = TwoSquads(out var last, out _, out var others, apart: 35);
        var original = new LocalSession(simulation, 0);
        for (var tick = 0; tick < 40 * Simulation.TicksPerSecond && last.Squad != others; tick++) original.Advance(Simulation.TickSeconds);
        for (var tick = 0; tick < 3 * Simulation.TicksPerSecond; tick++) original.Advance(Simulation.TickSeconds);
        Assert.True(last.Squad == others && last.IsAway, "He is not on his way.");

        using var file = new MemoryStream();
        original.Save(file, "Letzter Mann", new DateTime(2026, 12, 30, 12, 0, 0));
        file.Position = 0;
        var loaded = LocalSession.Load(file).Session;
        for (var tick = 0; tick < 60 * Simulation.TicksPerSecond; tick++)
        {
            original.Advance(Simulation.TickSeconds);
            loaded.Advance(Simulation.TickSeconds);
        }

        Assert.False(last.IsAway, "He never arrived.");
        var (now, then) = (original.Current, loaded.Current);
        Assert.Equal(now.Soldiers.Select(man => (man.Id, man.SquadId, man.Position)), then.Soldiers.Select(man => (man.Id, man.SquadId, man.Position)));
        Assert.Equal(now.Squads.Select(squad => squad.Trouble), then.Squads.Select(squad => squad.Trouble));
    }
}
