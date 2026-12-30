using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>The guns off the map: what a call costs, how the fire is brought onto the target, and when it stops.</summary>
public class ArtilleryTests
{
    private static readonly ArtilleryValues Rules = Balance.Default.Artillery;
    private static readonly FireCallValues Shells = Rules.Calls[FireKind.Explosive];

    /// <summary>Open ground far from both bases, with nobody on it.</summary>
    private static readonly Vector2 Field = new(100, 30);

    /// <summary>An operation in which nobody acts by himself, with guns that are ready and one squad of the first player as spotters.</summary>
    private static (Simulation Simulation, Squad Spotters) Ready(uint seed = 1, float distance = 90, Daylight daylight = Daylight.Day)
    {
        var simulation = new Simulation(new GameMap(200, 200) { Conditions = new(daylight) }, seed);
        simulation.BeginOperation();
        var spotters = simulation.AddSquad(0, SquadType.Rifle, Field + new Vector2(0, distance), -MathF.PI / 2);
        foreach (var squad in simulation.Squads)
            simulation.Submit(squad.Player, new MoveCommand([squad.Id], new Order(squad.Centre, Freedom: Freedom.Tight, FireRule: FireRule.Hold)));
        for (var i = 0; i < Rules.FirstReadySeconds * Simulation.TicksPerSecond + 2; i++) simulation.Step();
        simulation.World.Operation!.Sides[0].Supply = 500;
        return (simulation, spotters);
    }

    private static ArtilleryState StateOf(Simulation simulation, int player = 0) => simulation.TakeSnapshot(player).Operation!.Artillery;

    private static float SupplyOf(Simulation simulation) => simulation.World.Operation!.Sides[0].Supply;

    /// <summary>Steps until the guns are done with the call, and says when and where something came down.</summary>
    private static (List<(float Seconds, Vector2 Place)> Blasts, List<News> News) Watch(Simulation simulation, float most = 120)
    {
        var (blasts, news) = (new List<(float, Vector2)>(), new List<News>());
        for (var i = 0; i < most * Simulation.TicksPerSecond && StateOf(simulation).Mission is not null; i++)
        {
            simulation.Step();
            blasts.AddRange(simulation.Events.OfType<BlastEvent>().Where(blast => blast.Explosive == Explosive.Shell)
                .Select(blast => (i * Simulation.TickSeconds, new Vector2(blast.Position.X, blast.Position.Z))));
            news.AddRange(simulation.Events.OfType<NewsEvent>().Where(told => told.Player == 0).Select(told => told.News));
        }
        return (blasts, news);
    }

    private static void Call(Simulation simulation, Vector2 target, FireKind kind = FireKind.Explosive, int player = 0)
    {
        simulation.Submit(player, new FireSupportCommand(kind, target));
        simulation.Step();
    }

    [Fact]
    public void The_guns_are_not_there_from_the_start_and_say_when_they_are()
    {
        var simulation = new Simulation(new GameMap(200, 200), 1);
        simulation.BeginOperation();
        simulation.Step();
        Assert.InRange(StateOf(simulation).ReadyIn, Rules.FirstReadySeconds - 1, Rules.FirstReadySeconds);
        Assert.Equal(FireProblem.NotReady, FireRules.Check(simulation.Map, simulation.TakeSnapshot(0), 0, FireKind.Explosive, Field));
        Call(simulation, Field);
        Assert.Null(StateOf(simulation).Mission);
        Assert.True(SupplyOf(simulation) >= Balance.Default.Operation.StartSupply);

        var isTold = false;
        for (var i = 0; i < Rules.FirstReadySeconds * Simulation.TicksPerSecond + 5; i++)
        {
            simulation.Step();
            isTold |= simulation.Events.OfType<NewsEvent>().Any(told => told is { Player: 0, News: News.ArtilleryReady });
        }
        Assert.True(isTold);
        Assert.Equal(FireProblem.None, FireRules.Check(simulation.Map, simulation.TakeSnapshot(0), 0, FireKind.Explosive, Field));
    }

    [Fact]
    public void A_call_costs_supply_and_only_its_owner_knows_of_it()
    {
        var (simulation, _) = Ready();
        var before = SupplyOf(simulation);
        Call(simulation, Field);
        Assert.InRange(SupplyOf(simulation), before - Shells.Cost - 0.1f, before - Shells.Cost + 20);
        var mission = Assert.NotNull(StateOf(simulation).Mission);
        Assert.Equal((Field, FirePhase.Preparing, Shells.Shells, true), (mission.Target, mission.Phase, mission.Left, mission.IsWatched));
        Assert.Null(StateOf(simulation, 1).Mission);

        // One call at a time, and nothing without supply.
        before = SupplyOf(simulation);
        Call(simulation, Field + new Vector2(20, 0));
        Assert.Equal(Field, StateOf(simulation).Mission!.Value.Target);
        Assert.True(SupplyOf(simulation) >= before);
        var (poor, _) = Ready();
        poor.World.Operation!.Sides[0].Supply = Shells.Cost - 1;
        Call(poor, Field);
        Assert.Null(StateOf(poor).Mission);
    }

    [Fact]
    public void Watched_fire_takes_its_time_and_then_lies_on_the_target()
    {
        for (uint seed = 1; seed <= 12; seed++)
        {
            var (simulation, _) = Ready(seed);
            Call(simulation, Field);
            var (blasts, news) = Watch(simulation);

            Assert.InRange(blasts.Count, Shells.Shells + 1, Shells.Shells + Rules.MostRangingShells);
            Assert.True(blasts[0].Seconds >= Rules.PrepareSeconds + Rules.FlightSeconds - 0.2f, "The first shell came too soon.");
            var effect = blasts[^Shells.Shells..];
            // From the call to the first shell for effect: enough time to get away.
            Assert.InRange(effect[0].Seconds, 30, 60);
            Assert.All(effect, blast => Assert.InRange(Vector2.Distance(blast.Place, Field), 0, Shells.Scatter + Rules.FirstError * Rules.Correction));
            Assert.DoesNotContain(News.ArtilleryBlind, news);
            Assert.InRange(StateOf(simulation).ReadyIn, Rules.ReadySeconds - 1, Rules.ReadySeconds);
        }
    }

    [Fact]
    public void Without_anybody_who_sees_it_the_fire_is_not_corrected()
    {
        float watched = 0, blind = 0;
        const int seeds = 16;
        for (uint seed = 1; seed <= seeds; seed++)
        {
            watched += Miss(seed, isWatched: true) / seeds;
            blind += Miss(seed, isWatched: false) / seeds;
        }
        Assert.True(blind > watched * 1.8f, $"Watched {watched:0.0} m, blind {blind:0.0} m beside the target.");

        static float Miss(uint seed, bool isWatched)
        {
            var (simulation, spotters) = Ready(seed);
            if (!isWatched)
                foreach (var man in simulation.Soldiers.Where(man => man.Squad.Player == 0)) simulation.World.Combat.Strike(man, Wound.Critical);
            Assert.Equal(isWatched, FireRules.IsWatched(simulation.Map, simulation.TakeSnapshot(0), 0, Field));
            Call(simulation, Field);
            var (blasts, news) = Watch(simulation);
            Assert.Equal(!isWatched, news.Contains(News.ArtilleryBlind));
            var effect = blasts[^Shells.Shells..];
            return Vector2.Distance(effect.Aggregate(Vector2.Zero, (sum, blast) => sum + blast.Place) / effect.Count, Field);
        }
    }

    [Fact]
    public void The_guns_never_fire_beside_own_men()
    {
        var (simulation, spotters) = Ready();
        var near = spotters.Centre + new Vector2(0, -20);
        Assert.Equal(FireProblem.OwnMen, FireRules.Check(simulation.Map, simulation.TakeSnapshot(0), 0, FireKind.Explosive, near));
        Call(simulation, near);
        Assert.Null(StateOf(simulation).Mission);
        // Smoke does no harm.
        Assert.Equal(FireProblem.None, FireRules.Check(simulation.Map, simulation.TakeSnapshot(0), 0, FireKind.Smoke, near));

        // Men who walk into it later make the guns wait, and at last break off.
        Call(simulation, Field);
        foreach (var man in spotters.Members) man.Position = man.Destination = Field + new Vector2(man.Id % 4, man.Id / 4);
        var before = SupplyOf(simulation);
        var (blasts, news) = Watch(simulation);
        Assert.Empty(blasts);
        Assert.Equal(1, news.Count(told => told == News.ArtilleryHeld));
        Assert.Contains(News.ArtilleryStopped, news);
        Assert.True(SupplyOf(simulation) >= before + Shells.Cost, "What was not fired has to be paid back.");
    }

    [Fact]
    public void Even_the_first_shells_keep_away_from_own_men()
    {
        for (uint seed = 1; seed <= 20; seed++)
        {
            var (simulation, spotters) = Ready(seed, Rules.OwnMenClearance + 20);
            Call(simulation, Field);
            var (blasts, _) = Watch(simulation);
            Assert.NotEmpty(blasts);
            Assert.All(spotters.Members, man => Assert.Equal(Wound.None, man.Condition.Wound));
        }
    }

    [Fact]
    public void Told_to_stop_they_pay_back_what_they_have_not_fired()
    {
        var (simulation, _) = Ready();
        Call(simulation, Field);
        for (var i = 0; i < 20; i++) simulation.Step();
        var before = SupplyOf(simulation);
        simulation.Submit(0, new CeaseFireCommand());
        simulation.Step();
        Assert.Null(StateOf(simulation).Mission);
        Assert.True(SupplyOf(simulation) >= before + Shells.Cost);
        Assert.True(StateOf(simulation).ReadyIn > Rules.ReadySeconds - 1);
        // Nothing to stop any more, so nothing to be had a second time.
        before = SupplyOf(simulation);
        simulation.Submit(0, new CeaseFireCommand());
        simulation.Step();
        Assert.True(SupplyOf(simulation) < before + 20);
    }

    [Fact]
    public void Smoke_shells_hide_the_place_and_hurt_nobody()
    {
        var (simulation, spotters) = Ready();
        var place = spotters.Centre + new Vector2(0, -25);
        Call(simulation, place, FireKind.Smoke);
        var (blasts, _) = Watch(simulation);
        Assert.Empty(blasts);
        var clouds = simulation.TakeSnapshot(0).Smoke;
        Assert.True(clouds.Count(cloud => Vector2.Distance(new(cloud.Centre.X, cloud.Centre.Z), place) < 35) >= Rules.Calls[FireKind.Smoke].Shells);
        Assert.All(spotters.Members, man => Assert.Equal(Wound.None, man.Condition.Wound));
    }

    [Fact]
    public void Flares_light_up_the_night_for_a_while_and_hurt_nobody()
    {
        var (simulation, spotters) = Ready(daylight: Daylight.Night);
        // Own men below do not stop them.
        Call(simulation, spotters.Centre, FireKind.Flare);
        Assert.Equal(500 - Rules.Calls[FireKind.Flare].Cost, SupplyOf(simulation), 3f);
        var (blasts, _) = Watch(simulation);
        Assert.Empty(blasts);
        // Both sides see them.
        for (var player = 0; player < 2; player++) Assert.Equal(Rules.Calls[FireKind.Flare].Shells, simulation.TakeSnapshot(player).Flares.Length);
        Assert.True(StateOf(simulation).ReadyIn <= Rules.Calls[FireKind.Flare].ReadySeconds);
        Assert.All(spotters.Members, man => Assert.Equal(Wound.None, man.Condition.Wound));

        for (var i = 0; i < Rules.Flare.Seconds * Simulation.TicksPerSecond; i++) simulation.Step();
        Assert.Empty(simulation.TakeSnapshot(0).Flares);
    }

    [Theory]
    [InlineData(Daylight.Day, false)]
    [InlineData(Daylight.Dusk, true)]
    public void Nobody_fires_flares_by_day(Daylight daylight, bool isFired)
    {
        var (simulation, _) = Ready(daylight: daylight);
        Assert.Equal(isFired ? FireProblem.None : FireProblem.Daylight, FireRules.Check(simulation.Map, simulation.TakeSnapshot(0), 0, FireKind.Flare, Field));
        Call(simulation, Field, FireKind.Flare);
        Assert.Equal(isFired, StateOf(simulation).Mission is not null);
    }

    [Fact]
    public void Nonsense_from_the_network_does_nothing()
    {
        var (simulation, _) = Ready();
        foreach (var place in new[] { new Vector2(float.NaN, 5), new Vector2(-1, 5), new Vector2(5, 200) }) Call(simulation, place);
        Call(simulation, Field, (FireKind)9);
        Assert.Null(StateOf(simulation).Mission);

        var plain = new Simulation(new GameMap(200, 200), 1);
        Call(plain, Field);
        simulation.Submit(1, new CeaseFireCommand());
        simulation.Step();
    }

    [Theory]
    [InlineData(Daylight.Night, Weather.Clear, true)]
    [InlineData(Daylight.Day, Weather.Fog, false)]
    public void The_flash_of_a_shell_is_seen_at_night_but_not_through_fog(Daylight daylight, Weather weather, bool isSeen)
    {
        var map = new GameMap(200, 200) { Conditions = new Conditions(daylight, weather) };
        var simulation = new Simulation(map, 1);
        simulation.BeginOperation();
        simulation.AddSquad(0, SquadType.Rifle, Field + new Vector2(0, 100), -MathF.PI / 2);
        Assert.Equal(isSeen, FireRules.IsWatched(map, simulation.TakeSnapshot(0), 0, Field));
    }
}
