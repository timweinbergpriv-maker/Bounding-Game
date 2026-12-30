using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>Getting a prisoner back: who can, what a guard does about it, and what becomes of the man.</summary>
public class FreedCaptiveTests
{
    private const string ToFree = "Ein Mann ist gefangen: Eigene Leute bei ihm befreien ihn";
    private static readonly Vector2 Place = new(130, 60);

    /// <summary>A man of a squad that stands 70 m further back is a prisoner of the other side, alone in a meadow.</summary>
    private static (Simulation Simulation, Squad Own, Soldier Captive) Taken(uint seed, Wound wound = Wound.None, Action<GameMap>? build = null)
    {
        var map = new GameMap(240, 120);
        build?.Invoke(map);
        var simulation = new Simulation(map, seed);
        var own = simulation.AddSquad(0, SquadType.Rifle, new(60, 60), 0);
        simulation.Submit(0, new ConductCommand([own.Id], FireRule: FireRule.Hold));
        var man = own.Members.Last(member => member != own.Leader);
        man.Position = man.Destination = Place;
        if (wound != Wound.None) simulation.World.Combat.Strike(man, wound);
        man.GiveUp(1);
        own.LosesLeader(man);
        return (simulation, own, man);
    }

    private static Squad Squad(Simulation simulation, int player, Vector2 place)
    {
        var squad = simulation.AddSquad(player, SquadType.Rifle, place, player == 0 ? 0 : MathF.PI);
        simulation.Submit(player, new ConductCommand([squad.Id], FireRule: FireRule.Hold));
        simulation.Submit(player, new MoveCommand([squad.Id], new Order(squad.Centre, Freedom: Freedom.Tight, FireRule: FireRule.Hold)));
        return squad;
    }

    private static List<SimEvent> Run(Simulation simulation, float seconds, Func<bool>? until = null)
    {
        var events = new List<SimEvent>();
        for (var i = 0; i < seconds * Simulation.TicksPerSecond && until?.Invoke() != true; i++)
        {
            simulation.Step();
            events.AddRange(simulation.Events);
        }
        return events;
    }

    [Fact]
    public void A_steady_man_of_his_own_who_gets_to_him_frees_him()
    {
        var (simulation, own, man) = Taken(4);
        Run(simulation, 3);
        Assert.True(man.Condition.IsCaptive, "nobody is near: he stays a prisoner");

        var helpers = Squad(simulation, 0, man.Position + new Vector2(-6, 0));
        var events = Run(simulation, 3, () => !man.Condition.IsCaptive);
        Assert.False(man.Condition.IsCaptive);
        Assert.Equal(-1, man.Captor);
        Assert.True(man.Condition.IsConscious);
        Assert.Equal(0, Captives.TakenBy(simulation.World, 1));
        Assert.NotEqual(Gesture.GivenUp, simulation.TakeSnapshot(0).Soldiers.Single(soldier => soldier.Id == man.Id).Gesture);
        // The squad that got to him says so, and both sides are told.
        var radio = Assert.Single(events.OfType<RadioEvent>(), radio => radio.Text == "Eigenen Mann befreit.");
        Assert.Contains(helpers.Members, member => member.Id == radio.SoldierId);
        Assert.Contains(events.OfType<NewsEvent>(), news => news is { Player: 0, News: News.Freed });
        Assert.Contains(events.OfType<NewsEvent>(), news => news is { Player: 1, News: News.CaptiveLost });
    }

    [Fact]
    public void He_walks_back_to_his_squad_and_is_one_of_them_again()
    {
        var (simulation, own, man) = Taken(4);
        Squad(simulation, 0, man.Position + new Vector2(-6, 0));
        Run(simulation, 3, () => !man.Condition.IsCaptive);
        Assert.True(man.IsAway, "he is not back with his squad yet");
        Assert.DoesNotContain(man, own.Fit.Where(member => !member.IsAway));

        Run(simulation, 240, () => !man.IsAway);
        Assert.False(man.IsAway);
        Assert.InRange(Vector2.Distance(man.Position, own.Gathering), 0, 20);
        Assert.Contains(man, own.Fit);
    }

    [Fact]
    public void A_man_who_had_lost_his_nerve_has_enough_of_it_back_to_walk()
    {
        var (simulation, _, man) = Taken(4);
        man.Condition.ChangeMorale(-1000);
        Assert.Equal(Spirit.Broken, man.Condition.Spirit);
        Squad(simulation, 0, man.Position + new Vector2(-6, 0));
        Run(simulation, 3, () => !man.Condition.IsCaptive);
        Assert.False(man.Condition.IsCaptive);
        Assert.Equal(Spirit.Wavering, man.Condition.Spirit);
    }

    [Fact]
    public void Under_the_eyes_of_a_steady_enemy_nobody_is_freed()
    {
        var (simulation, _, man) = Taken(4, Wound.Severe);
        var guards = Squad(simulation, 1, man.Position + new Vector2(18, 0));
        Squad(simulation, 0, man.Position + new Vector2(-6, 0));
        Run(simulation, 5);
        Assert.True(man.Condition.IsCaptive, "the guards watch him");
        Assert.Equal(1, man.Captor);

        // The guards lose their nerve: nobody who only thinks of himself keeps a prisoner.
        foreach (var guard in guards.Members) guard.Condition.ChangeMorale(-1000);
        Run(simulation, 3, () => !man.Condition.IsCaptive);
        Assert.False(man.Condition.IsCaptive);
    }

    [Fact]
    public void A_guard_who_cannot_see_him_guards_nobody()
    {
        // A house stands between the prisoner and the guards.
        var (simulation, _, man) = Taken(4, Wound.Severe, map => map.AddBuilding(new Building(136, 40, 6, 40, 6)));
        Squad(simulation, 1, man.Position + new Vector2(18, 0));
        Squad(simulation, 0, man.Position + new Vector2(-6, 0));
        Run(simulation, 3, () => !man.Condition.IsCaptive);
        Assert.False(man.Condition.IsCaptive);
    }

    [Fact]
    public void Men_without_nerve_and_men_far_off_free_nobody()
    {
        var (simulation, _, man) = Taken(4, Wound.Severe);
        var far = Squad(simulation, 0, man.Position + new Vector2(-30, 0));
        Run(simulation, 3);
        Assert.True(man.Condition.IsCaptive, "thirty metres off is not with him");
        foreach (var member in far.Members) simulation.World.Combat.Strike(member, Wound.Dead);

        var broken = Squad(simulation, 0, man.Position + new Vector2(-6, 0));
        foreach (var member in broken.Members) member.Condition.ChangeMorale(-1000);
        simulation.Step();
        Assert.All(broken.Members, member => Assert.Equal(Spirit.Broken, member.Condition.Spirit));
        Run(simulation, 1);
        Assert.True(man.Condition.IsCaptive, "whoever has lost his nerve frees nobody");
    }

    [Fact]
    public void Badly_wounded_he_stays_where_he_lies_and_his_own_medics_see_to_him_again()
    {
        var (simulation, _, man) = Taken(4, Wound.Severe);
        var from = man.Position;
        Run(simulation, 10);
        Assert.Equal(from, man.Position);
        Assert.False(Medical.NeedsCare(man), "a prisoner is not theirs to care for");

        Squad(simulation, 0, man.Position + new Vector2(-6, 0));
        Run(simulation, 3, () => !man.Condition.IsCaptive);
        Assert.False(man.Condition.IsCaptive);
        Assert.True(Medical.NeedsCare(man));
        Assert.InRange(Vector2.Distance(man.Position, from), 0, 0.5f);
    }

    [Fact]
    public void His_squad_says_that_one_of_them_is_a_prisoner_until_he_is_free_or_led_off()
    {
        var (simulation, own, man) = Taken(4);
        Run(simulation, 2);
        Assert.Equal(ToFree, simulation.TakeSnapshot(0).Squads.First(squad => squad.Id == own.Id).Trouble);
        Assert.DoesNotContain(simulation.TakeSnapshot(1).Squads, squad => squad.Trouble == ToFree);

        Squad(simulation, 0, man.Position + new Vector2(-6, 0));
        Run(simulation, 3, () => !man.Condition.IsCaptive);
        Assert.NotEqual(ToFree, simulation.TakeSnapshot(0).Squads.First(squad => squad.Id == own.Id).Trouble);

        // Another one is led all the way: once he is gone there is nobody left to get back.
        var (other, squad, gone) = Taken(4);
        Run(other, 400, () => gone.Condition.IsEvacuated);
        Assert.True(gone.Condition.IsEvacuated);
        Assert.NotEqual(ToFree, other.TakeSnapshot(0).Squads.First(s => s.Id == squad.Id).Trouble);
    }

    [Fact]
    public void A_man_who_is_free_again_can_give_up_again()
    {
        var (simulation, _, man) = Taken(4);
        var helpers = Squad(simulation, 0, man.Position + new Vector2(-6, 0));
        Run(simulation, 3, () => !man.Condition.IsCaptive);
        Assert.False(man.Condition.IsCaptive);

        foreach (var member in helpers.Members) simulation.World.Combat.Strike(member, Wound.Dead);
        var enemy = Squad(simulation, 1, man.Position + new Vector2(8, 0));
        // Held down he cannot run from them.
        man.Condition.ChangeMorale(-1000);
        man.Condition.Suppress(60, fromFlank: false);
        Run(simulation, 5, () => man.Condition.IsCaptive);
        Assert.True(man.Condition.IsCaptive);
        Assert.Equal(enemy.Player, man.Captor);
    }
}
