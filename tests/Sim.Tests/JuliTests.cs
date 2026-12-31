using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>Plays the fifth mission: the same hill in July, once with the top in own hands and once in the enemy's.</summary>
public class JuliTests
{
    private static readonly Scenario Juli = Campaign.Missions[4];

    /// <summary>Goes behind the hill while the bombs fall, throws the enemy out of the trench and answers his offer.</summary>
    internal sealed class Commander(uint seed, Platoon platoon, bool accepts = true, bool commands = true)
    {
        public LocalSession Session { get; } = ScenarioRun.Start(Juli, seed, platoon: platoon);
        public ScenarioRun Run => Session.Script!;
        public Stage Stage => Run.Stage;

        private static readonly string[] Fighters = ["Alfa", "Bravo", "Charlie", "Echo", "Foxtrot", "Golf"];

        public void Play(float seconds, Func<bool>? until = null)
        {
            for (var tick = 0; tick < seconds * Simulation.TicksPerSecond && Run.Outcome == Outcome.Open && until?.Invoke() != true; tick++)
            {
                if (tick % Simulation.TicksPerSecond == 0 && commands) Act((int)Stage.Clock);
                Session.Advance(Simulation.TickSeconds);
                Run.Update(new PlayerView(), Simulation.TickSeconds);
            }
        }

        private void Act(int clock)
        {
            if (platoon.HoldsHill)
            {
                if (Stage.HasSaid("shells") && Stage.IsFirst("Test geht")) GoBack();
                if (Stage.HasSaid("shells_over") && Stage.IsFirst("Test kommt")) Man(Approach.Fast);
            }
            else if (clock == 45)
            {
                Session.Send(new ActCommand([Stage["Charlie"].Id], Deed.Suppress, new(192, 206)));
                Send("Foxtrot", new(176, 172), Approach.Careful);
                Send("Echo", new(176, 240), Approach.Careful);
            }
            else if (clock == 95) Storm();
            if (Run.Actions.Count > 0) Run.Do(Run.Actions[accepts ? 0 : 1]);
            if (Run.Step.Id == "truce" && Stage.IsFirst("Test holt")) Send("Delta", new(251, 206), Approach.Fast, Freedom.Tight);
            if (Stage.HasSaid("truce_ends") && Stage.IsFirst("Test holt zurück"))
            {
                Send("Delta", new(140, 208), Approach.Fast, Freedom.Tight);
                Man();
            }
            if (Stage.HasSaid("last") && Stage.IsFirst("Test geht noch einmal")) GoBack();
            if (Stage.HasSaid("last_shells_over") && Stage.IsFirst("Test kommt noch einmal")) Man(Approach.Fast);
            var (own, enemies) = (Near(Stage.Squads), Near(Stage.Enemies));
            var isQuiet = Run.Step.Id is "offer" or "truce" || Stage.HasSaid("shells") && !Stage.HasSaid("shells_over") || Stage.HasSaid("last") && !Stage.HasSaid("last_shells_over");
            if (clock > 130 && clock % 40 == 0 && !isQuiet && enemies > own) Storm();
        }

        private static int Near(IEnumerable<Squad> squads) => squads.SelectMany(squad => squad.Fit).Count(man => Vector2.Distance(man.Position, new(190, 206)) < 30);

        private void Storm()
        {
            foreach (var name in Fighters.Where(name => name != "Charlie" && Stage.Has(name)))
                Session.Send(new ActCommand([Stage[name].Id], Deed.Storm, new(192, name is "Alfa" or "Foxtrot" ? 196 : name is "Golf" ? 206 : 216)));
        }

        private void GoBack()
        {
            for (var i = 0; i < Fighters.Length; i++) Send(Fighters[i], new(133, 192 + i * 6), Approach.Fast, Freedom.Tight);
        }

        private void Man(Approach approach = Approach.Careful)
        {
            Send("Alfa", new(193, 194), approach);
            Send("Bravo", new(193, 219), approach);
            Send("Charlie", new(192, 206), approach);
            Send("Echo", new(184, 240), approach);
            Send("Foxtrot", new(184, 168), approach);
            Send("Golf", new(178, 206), approach);
        }

        private void Send(string name, Vector2 place, Approach approach, Freedom freedom = Freedom.Normal)
        {
            if (Stage.Has(name)) Session.Send(new MoveCommand([Stage[name].Id], new Order(place, 0, Approach: approach, Freedom: freedom, FireRule: null)));
        }
    }

    internal static Platoon With(bool holdsHill) => Platoon.Create().Join(1, Cast.Harms, 5) with { HoldsHill = holdsHill };

    private static List<Commander> PlayMany(int runs, Func<uint, Commander> create)
    {
        var played = new System.Collections.Concurrent.ConcurrentBag<Commander>();
        Parallel.For(1, runs + 1, seed =>
        {
            var commander = create((uint)seed);
            commander.Play(1600);
            played.Add(commander);
        });
        foreach (var each in played)
        {
            var own = each.Stage.Squads.SelectMany(squad => squad.Members).ToList();
            Console.WriteLine($"{each.Run.Ending?.Success} nach {each.Stage.Clock:0} s, gerettet {each.Stage.Note("Spähtrupp gerettet")}, einsatzfähig {each.Stage.Squads.Sum(squad => squad.Fit.Count())}, gefallen {own.Count(man => !man.Condition.IsAlive)} von {own.Count}, "
                + $"Gegner {each.Stage.Enemies.Sum(squad => squad.Fit.Count())} von {each.Stage.Enemies.Sum(squad => squad.Members.Count)}, {string.Join(" ", each.Run.Lines.Select(line => $"{line.Id}@{line.Tick / 20}"))}");
        }
        return [.. played];
    }

    private static int Successes(List<Commander> played) => played.Count(commander => commander.Run.Ending?.Success == Success.Full);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void With_sensible_orders_the_trench_is_ours_in_the_end(bool holdsHill) =>
        Assert.True(Successes(PlayMany(6, seed => new Commander(seed, With(holdsHill), accepts: seed % 2 == 0))) >= 4);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Without_orders_the_trench_is_mostly_lost(bool holdsHill) =>
        Assert.True(Successes(PlayMany(6, seed => new Commander(seed, With(holdsHill), commands: false))) <= 3);

    [Fact]
    public void A_truce_saves_the_wounded_and_brings_the_enemy_fresh_men()
    {
        var accepted = PlayMany(3, seed => new Commander(seed, With(holdsHill: false)));
        Assert.All(accepted, commander =>
        {
            Assert.Contains(commander.Run.Lines, line => line.Id == "truce_over");
            Assert.True(commander.Run.Ending!.Platoon!.KeptTruce);
            Assert.True(commander.Stage.Has("Verstärkung") || commander.Stage.Clock < 500);
        });
        Assert.True(accepted.Count(commander => commander.Stage.Note("Spähtrupp gerettet") == 3) >= 2);

        var refused = new Commander(1, With(holdsHill: false), accepts: false);
        refused.Play(1600);
        Assert.False(refused.Run.Ending!.Platoon!.KeptTruce);
        Assert.False(refused.Stage.Has("Verstärkung"));
    }

    [Fact]
    public void Whoever_shoots_during_the_truce_ends_it()
    {
        var commander = new Commander(1, With(holdsHill: false));
        commander.Play(1000, () => commander.Run.Step.Id == "truce");
        commander.Play(20);
        Assert.Equal("truce", commander.Run.Step.Id);
        var target = commander.Stage.Enemies.First(squad => squad.Fit.Any());
        commander.Session.Send(new ConductCommand([.. commander.Stage.Squads.Select(squad => squad.Id)], FireRule: FireRule.Free));
        commander.Session.Send(new ActCommand([commander.Stage["Charlie"].Id], Deed.Suppress, target.Centre));
        commander.Play(60);
        Assert.Contains(commander.Run.Lines, line => line.Id == "truce_broken");
        Assert.All(commander.Stage.Enemies, squad => Assert.Equal(FireRule.Free, squad.Conduct.FireRule));
    }

    [Fact]
    public void What_was_dug_in_May_is_still_there()
    {
        WorkState[] dug = [.. Enumerable.Range(170, 50).Select(z => new WorkState(188, z, WorkKind.Trench, 1)), new WorkState(150, 240, WorkKind.Sandbags, 1)];
        var stage = new Commander(1, With(holdsHill: true) with { HillWorks = dug }).Stage;
        var works = stage.WorksOf(0);
        Assert.All(dug, work => Assert.Contains(works, there => (there.X, there.Z, there.Kind) == (work.X, work.Z, work.Kind)));
        // Their own trench is the front then, and no other one is dug beside it.
        Assert.DoesNotContain(works, work => work is { X: 193, Z: 190, Kind: WorkKind.Trench });
        Assert.Contains(new Commander(1, With(holdsHill: true)).Stage.WorksOf(0), work => work is { X: 193, Z: 190, Kind: WorkKind.Trench });
    }

    [Fact]
    public void The_new_people_fill_the_gaps_and_come_only_once()
    {
        var worn = Platoon.Create();
        worn = worn with { Squads = [.. worn.Squads.Select(squad => squad with { Members = [.. squad.Members.Take(3)] })] };
        var joined = worn.Join(3, Cast.Harms, 5);
        Assert.Equal(worn.Strength + 6, joined.Strength);
        Assert.Single(joined.Members, member => member.Name == Cast.Harms);
        Assert.Equal(joined.Strength, joined.Members.Select(member => member.Name).Distinct().Count());
        Assert.Same(joined, joined.Join(3, Cast.Harms, 5));
        Assert.Equal(Platoon.Create().Strength + 1, Platoon.Create().Join(3, Cast.Harms, 5).Strength);
        Assert.Contains(Juli.Mission!.BriefingFor(joined), text => text.Contains("Harms"));
        Assert.DoesNotContain(Juli.Mission!.BriefingFor(worn), text => text.Contains("Harms"));
    }
}
