using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

public class CampaignTests
{
    private const string Place = "Oberlauve, 14. März";

    private static GameMap Meadow(float sight = float.PositiveInfinity) => new(200, 60) { Sight = sight };

    private static void Run(Simulation simulation, float seconds)
    {
        for (var i = 0; i < seconds * Simulation.TicksPerSecond; i++) simulation.Step();
    }

    /// <summary>Two squads that hold their fire face each other over open ground.</summary>
    private static bool AreSeen(float metres, float sight)
    {
        var simulation = new Simulation(Meadow(sight), seed: 3);
        simulation.AddSquad(0, SquadType.Rifle, new(20, 30), 0);
        simulation.AddSquad(1, SquadType.Rifle, new(20 + metres, 30), MathF.PI);
        for (var player = 0; player < 2; player++)
            simulation.Submit(player, new MoveCommand([player], new Order(simulation.Squads[player].Centre, player * MathF.PI, FireRule: FireRule.Hold)));
        Run(simulation, 20);
        return simulation.TakeSnapshot(0).Soldiers.Any(soldier => soldier.Player == 1);
    }

    [Fact]
    public void Fog_hides_who_is_far_away_and_not_who_is_near()
    {
        Assert.True(AreSeen(150, float.PositiveInfinity));
        Assert.False(AreSeen(150, sight: 100));
        Assert.True(AreSeen(40, sight: 100));
    }

    [Fact]
    public void The_platoon_goes_into_a_match_by_name()
    {
        var platoon = Platoon.Create();
        var simulation = new Simulation(Meadow(), seed: 1);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(30, 30), 0, platoon.Recruits(0));

        Assert.Equal(41, platoon.Strength);
        Assert.Equal(41, platoon.Members.Select(member => member.Name).Distinct().Count());
        Assert.Equal(Cast.Wiebe, squad.Leader!.Name);
        Assert.Equal(Experience.Settled, squad.Leader.Experience);
        Assert.Equal(Experience.New, squad.Members[1].Experience);
    }

    [Fact]
    public void Wounds_and_losses_go_on_the_roll()
    {
        var platoon = Platoon.Create();
        var simulation = new Simulation(Meadow(), seed: 1);
        var men = simulation.AddSquad(0, SquadType.Rifle, new(30, 30), 0, platoon.Recruits(0)).Members;
        var random = new RandomStream(1, 0);
        men[1].Condition.Suffer(Wound.Dead, random);
        men[2].Condition.Suffer(Wound.Critical, random);
        men[3].Condition.Suffer(Wound.Critical, random);
        men[3].Condition.StopBleeding();
        men[4].Condition.Suffer(Wound.Light, random);

        var after = platoon.After(simulation.Soldiers, soldier => soldier != men[5], Place);

        var alfa = after.Squads[0].Members;
        Assert.Equal((Fate.Serving, 0, 2), (alfa[0].Fate, alfa[0].Away, alfa[0].Fights));
        Assert.Equal((Fate.Fallen, Place), (alfa[1].Fate, alfa[1].LastPlace));
        Assert.Equal(Fate.Fallen, alfa[2].Fate);
        Assert.Equal((Fate.Serving, 3), (alfa[3].Fate, alfa[3].Away));
        Assert.Equal((Fate.Serving, 1), (alfa[4].Fate, alfa[4].Away));
        Assert.Equal(Fate.Missing, alfa[5].Fate);
        Assert.Equal(platoon.Squads[1].Members, after.Squads[1].Members);
        Assert.Equal(36, after.Strength);
        Assert.Equal(37, after.After([], _ => true, Place).Strength);
    }

    [Fact]
    public void Replacements_come_only_when_the_platoon_is_too_weak()
    {
        var platoon = Platoon.Create();
        Assert.Equal(platoon.Strength, platoon.Replenish(5).Strength);

        var lost = platoon with
        {
            Squads = [.. platoon.Squads.Select((squad, index) => index is 1 or 4 or 5
                ? squad with { Members = [.. squad.Members.Select(member => member with { Fate = Fate.Fallen })] } : squad)],
        };
        var filled = lost.Replenish(5);

        Assert.Equal(17, lost.Strength);
        Assert.Equal(Platoon.Least, filled.Strength);
        Assert.All(filled.Squads, squad => Assert.NotEmpty(squad.Ready));
        Assert.Equal(filled.Members.Count(), filled.Members.Select(member => member.Name).Distinct().Count());
    }

    /// <summary>Counted over many fights, since single ones are a matter of luck.</summary>
    [Fact]
    public void Experienced_men_win_more_often_but_not_always()
    {
        const int fights = 60;
        var won = 0;
        Parallel.For(0, fights, seed =>
        {
            var simulation = new Simulation(Meadow(), (uint)seed);
            simulation.AddSquad(0, SquadType.Rifle, new(50, 30), 0, Squad(Experience.Seasoned));
            simulation.AddSquad(1, SquadType.Rifle, new(150, 30), MathF.PI, Squad(Experience.New));
            Run(simulation, 90);
            if (simulation.Squads[0].Fit.Count() > simulation.Squads[1].Fit.Count()) Interlocked.Increment(ref won);
        });
        Assert.InRange(won, fights * 0.55, fights * 0.95);

        static Recruit[] Squad(Experience experience) => [.. Enumerable.Range(0, 8).Select(number => new Recruit($"{experience} {number}", experience))];
    }
}
