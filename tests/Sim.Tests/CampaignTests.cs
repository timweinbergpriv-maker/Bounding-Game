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
    public void What_a_man_learns_under_fire_stays_with_him_in_the_campaign()
    {
        var platoon = Platoon.Create();
        var simulation = new Simulation(Meadow(), seed: 1);
        var men = simulation.AddSquad(0, SquadType.Rifle, new(30, 30), 0, platoon.Recruits(0)).Members;
        var (untilSettled, untilSeasoned) = (Balance.Default.Experience[Experience.New].FightSeconds, Balance.Default.Experience[Experience.Settled].FightSeconds);
        // The leader has served before and comes a part of the way to the next step.
        men[0].Fight(100);
        // One new man goes two steps up in this one mission, one a single step, one hardly fights at all.
        men[1].Fight(untilSettled);
        men[1].Fight(untilSeasoned);
        men[1].Fight(50);
        men[2].Fight(untilSettled);
        men[2].Fight(70);
        men[3].Fight(30);

        var after = platoon.After(simulation.Soldiers, _ => true, Place);

        var alfa = after.Squads[0].Members;
        Assert.Equal((Experience.Settled, 100f), (alfa[0].Experience, alfa[0].FightSeconds));
        // After one mission he would only be settled: what he went through in it counts for more.
        Assert.Equal((1, Experience.Seasoned, 50f), (alfa[1].Fights, alfa[1].Experience, alfa[1].FightSeconds));
        Assert.Equal((Experience.Settled, 70f), (alfa[2].Experience, alfa[2].FightSeconds));
        // The mission itself has made him settled, so he starts that step from the beginning.
        Assert.Equal((Experience.Settled, 0f), (alfa[3].Experience, alfa[3].FightSeconds));

        // Into the next mission they go as they came out of this one.
        var next = new Simulation(Meadow(), seed: 2).AddSquad(0, SquadType.Rifle, new(30, 30), 0, after.Recruits(0)).Members;
        Assert.Equal((Experience.Seasoned, 50f), (next[1].Experience, next[1].FightSeconds));
        Assert.True(next[1].Fight(Balance.Default.Experience[Experience.Seasoned].FightSeconds - 50));
        Assert.Equal(Experience.Veteran, next[1].Experience);

        // Sitting a mission out costs nothing of it, and neither does writing the campaign down.
        var later = after.After([], _ => true, Place);
        Assert.Equal(alfa[1], later.Squads[0].Members[1]);
        var read = Campaign.FromJson(new Campaign([platoon, after]).ToJson())!.Stations[1].Squads[0].Members;
        Assert.Equal((Experience.Seasoned, 50f), (read[1].Experience, read[1].FightSeconds));
    }

    [Fact]
    public void A_campaign_written_down_before_men_kept_their_experience_still_reads()
    {
        var json = System.Text.RegularExpressions.Regex.Replace(Campaign.Begin().ToJson(), "\"(Earned|FightSeconds)\":[0-9.]+,?", "");
        Assert.DoesNotContain("Earned", json);
        var read = Campaign.FromJson(json.Replace(",}", "}"))!;
        Assert.Equal(Platoon.Create().Members.Select(member => (member.Name, member.Experience, member.FightSeconds)),
            read.Stations[0].Members.Select(member => (member.Name, member.Experience, member.FightSeconds)));
    }

    [Theory]
    [InlineData(new[] { Experience.Seasoned, Experience.Seasoned, Experience.Seasoned, Experience.Seasoned, Experience.Seasoned, Experience.New, Experience.New, Experience.New }, Experience.Settled)]
    [InlineData(new[] { Experience.Seasoned, Experience.Seasoned, Experience.Seasoned, Experience.Seasoned, Experience.Seasoned, Experience.Seasoned, Experience.New, Experience.New }, Experience.Seasoned)]
    [InlineData(new[] { Experience.Veteran, Experience.Veteran, Experience.Seasoned }, Experience.Veteran)]
    [InlineData(new[] { Experience.New }, Experience.New)]
    public void A_squad_counts_as_the_average_of_its_men(Experience[] men, Experience expected) => Assert.Equal(expected, Seasoning.Of(men));

    [Fact]
    public void A_squad_without_anyone_counts_as_nothing() => Assert.Null(Seasoning.Of([]));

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
