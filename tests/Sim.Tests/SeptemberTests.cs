using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>Plays the sixth mission: the ruined village, part by part, with the guns before every assault.</summary>
public class SeptemberTests
{
    private static readonly Scenario September = Campaign.Missions[5];

    /// <summary>Waits for the guns, holds a house down, storms it, and digs its heels in at the end.</summary>
    internal sealed class Commander(uint seed, Platoon platoon, int goal = 3, bool commands = true)
    {
        public LocalSession Session { get; } = ScenarioRun.Start(September, seed, platoon: platoon);
        public ScenarioRun Run => Session.Script!;
        public Stage Stage => Run.Stage;
        public int Taken => Stage.Note("Abschnitte genommen");

        /// <summary>The houses of each part in which the enemy sits, from west to east.</summary>
        private static readonly Vector2[][] Parts =
        [
            [new(172, 228), new(173, 261)],
            [new(218, 226), new(265, 257), new(263, 224)],
            [new(311, 254), new(329, 222), new(339, 263)],
        ];

        private int _part = -1;
        private int _since;

        public void Play(float seconds, Func<bool>? until = null)
        {
            for (var tick = 0; tick < seconds * Simulation.TicksPerSecond && Run.Outcome == Outcome.Open && until?.Invoke() != true; tick++)
            {
                if (tick % Simulation.TicksPerSecond == 0 && commands) Act((int)Stage.Clock);
                Session.Advance(Simulation.TickSeconds);
                Run.Update(new PlayerView(), Simulation.TickSeconds);
            }
        }

        public MissionAction? Action(string start) => Run.Actions.FirstOrDefault(action => action.Text.StartsWith(start));

        private void Act(int clock)
        {
            if (clock < 80 || Run.Step.Id is "back" or "after") return;
            if (Taken >= goal && goal < 3)
            {
                if (Action("Angriff") is { } breakOff) Run.Do(breakOff);
                GoTo(_part == 0 ? 90 : 170);
                return;
            }
            if (_part != Taken) (_part, _since) = (Taken, clock);
            var seconds = clock - _since;
            if (_part == 3)
            {
                if (seconds == 1) Hold();
                return;
            }
            // Together behind the last houses, then the guns, and with their smoke over the last open ground.
            var round = _part == 0 ? seconds + 97 : seconds;
            var phase = round % 200;
            if (phase == 1) Gather();
            if (phase == 45 && Action("Artillerie") is { } fire) Run.Do(fire);
            // One house after the other, the nearest first, and all at once.
            var houses = Parts[_part].Where(house => Stage.Enemies.SelectMany(squad => squad.Fit).Any(man => Vector2.Distance(man.Position, house) < 14)).ToList();
            if (houses.Count == 0) houses = [Parts[_part][0]];
            if (phase == 60) Session.Send(new ActCommand([Id("Charlie")], Deed.Suppress, houses[0]));
            if (phase is not (100 or 150)) return;
            Session.Send(new ActCommand([Id("Charlie")], Deed.Suppress, houses[^1]));
            Storm(["Alfa", "Bravo"], houses[0]);
            Storm(["Echo", "Foxtrot"], houses.Count > 1 && _part != 1 ? houses[1] : houses[0]);
        }

        private void Gather()
        {
            Vector2[] places = _part switch
            {
                0 => [new(92, 222), new(97, 278), new(94, 236), new(97, 304), new(92, 194), new(66, 246), new(76, 264)],
                1 => [new(172, 229), new(173, 261), new(160, 236), new(156, 268), new(152, 226), new(136, 246), new(140, 262)],
                _ => [new(263, 224), new(265, 257), new(246, 230), new(244, 262), new(240, 214), new(216, 246), new(218, 226)],
            };
            string[] names = ["Alfa", "Bravo", "Charlie", "Echo", "Foxtrot", "Delta", "Golf"];
            for (var i = 0; i < names.Length; i++) Send(names[i], places[i]);
        }

        private int Id(string name) => Stage.Has(name) ? Stage[name].Id : -1;

        private void Storm(string[] names, Vector2 place)
        {
            foreach (var name in names.Where(Stage.Has)) Session.Send(new ActCommand([Stage[name].Id], Deed.Storm, place));
        }

        private void Hold()
        {
            Send("Alfa", new(329, 222));
            Send("Foxtrot", new(322, 206));
            Send("Bravo", new(339, 263));
            Send("Echo", new(334, 282));
            Send("Charlie", new(311, 254));
            Send("Golf", new(312, 238));
            Send("Delta", new(290, 246));
        }

        private void GoTo(float x)
        {
            if (!Stage.IsFirst("Test geht zurück")) return;
            foreach (var squad in Stage.Squads) Session.Send(new MoveCommand([squad.Id], new Order(new(x, 215 + squad.Id * 8), 0, Approach: Approach.Fast, Freedom: Freedom.Tight, FireRule: null)));
        }

        private void Send(string name, Vector2 place)
        {
            if (Stage.Has(name)) Session.Send(new MoveCommand([Stage[name].Id], new Order(place, 0, FireRule: null)));
        }
    }

    internal static Platoon With(bool isGood) => Platoon.Create().Join(1, Cast.Harms, 5) with { HoldsHill = isGood, FirstPlatoon = isGood ? 2 : 0, KeptTruce = isGood };

    private static List<Commander> PlayMany(int runs, Func<uint, Commander> create)
    {
        var played = new System.Collections.Concurrent.ConcurrentBag<Commander>();
        Parallel.For(1, runs + 1, seed =>
        {
            var commander = create((uint)seed);
            commander.Play(2200);
            played.Add(commander);
        });
        foreach (var each in played)
        {
            var own = each.Stage.Squads.SelectMany(squad => squad.Members).ToList();
            Console.WriteLine($"{each.Run.Ending?.Success} nach {each.Stage.Clock:0} s, genommen {each.Taken}, einsatzfähig {each.Stage.Squads.Sum(squad => squad.Fit.Count())}, gefallen {own.Count(man => !man.Condition.IsAlive)} von {own.Count}, "
                + $"Gegner {each.Stage.Enemies.Sum(squad => squad.Fit.Count())} von {each.Stage.Enemies.Sum(squad => squad.Members.Count)}, {string.Join(" ", each.Run.Lines.Select(line => $"{line.Id}@{line.Tick / 20}"))}");
        }
        return [.. played];
    }

    private static int Successes(List<Commander> played) => played.Count(commander => commander.Run.Ending?.Success == Success.Full);

    [Fact]
    public void With_sensible_orders_the_whole_village_is_mostly_ours() =>
        Assert.True(Successes(PlayMany(6, seed => new Commander(seed, With(isGood: true)))) >= 4);

    [Fact]
    public void Without_the_hill_and_the_neighbours_it_is_hard_but_can_be_done()
    {
        var played = PlayMany(6, seed => new Commander(seed, With(isGood: false)));
        Assert.True(Successes(played) >= 1);
        Assert.All(played, commander => Assert.True(commander.Taken >= 1));
    }

    [Fact]
    public void Without_orders_nothing_is_taken()
    {
        var idle = new Commander(1, With(isGood: true), commands: false);
        idle.Play(2200);
        Assert.Equal(Success.Partial, idle.Run.Ending!.Success);
        Assert.Equal(0, idle.Run.Ending.Platoon!.VillageTaken);
        Assert.Contains(idle.Run.Lines, line => line.Id == "stopped");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Whoever_breaks_off_keeps_what_he_has(bool keptTruce)
    {
        var commander = new Commander(1, With(isGood: true) with { KeptTruce = keptTruce }, goal: 1);
        commander.Play(2200);
        var ending = commander.Run.Ending!;
        Assert.Equal((Success.Partial, 1), (ending.Success, ending.Platoon!.VillageTaken));
        Assert.Contains(commander.Run.Lines, line => line.Id == "back_done");
        Assert.True(commander.Stage.Clock < 600);
        // Whom Pohl met on the hill he lets go here as well.
        Assert.Equal(keptTruce, commander.Run.Lines.Any(line => line.Id == "back_pohl"));
        Assert.Equal(keptTruce, commander.Stage.Enemies.Where(squad => squad.Fit.Any()).All(squad => squad.Conduct.FireRule == FireRule.Hold));
        Assert.Equal(keptTruce, ending.Text.Contains("Verwundeten"));
    }

    [Theory]
    [InlineData(true, 4)]
    [InlineData(false, 2)]
    public void The_guns_fire_more_often_with_an_observer_on_the_hill(bool holdsHill, int calls)
    {
        var commander = new Commander(1, With(isGood: false) with { HoldsHill = holdsHill }, commands: false);
        Assert.Null(commander.Action("Artillerie"));
        var fired = 0;
        for (; fired < 6; fired++)
        {
            commander.Play(150, () => commander.Action("Artillerie") is not null);
            if (commander.Action("Artillerie") is not { } fire) break;
            commander.Run.Do(fire);
            commander.Play(2);
            // Not while they still fire.
            Assert.Null(commander.Action("Artillerie"));
        }
        Assert.Equal(calls, fired);
    }

    [Fact]
    public void Most_houses_have_fallen_in_before_the_attack()
    {
        var stage = new Commander(1, With(isGood: true)).Stage;
        Assert.InRange(stage.Map.Buildings.Count(house => house.Condition != HouseCondition.Ruin), 8, 14);
        Assert.Contains(stage.Map.Buildings, house => house.Condition == HouseCondition.Ruin);
    }

    [Fact]
    public void The_briefing_tells_what_the_earlier_missions_have_changed()
    {
        var good = string.Join(" ", September.Mission!.BriefingFor(With(isGood: true)));
        var bad = string.Join(" ", September.Mission!.BriefingFor(With(isGood: false)));
        Assert.Contains("vier Feuerschläge", good);
        Assert.Contains("Der Erste Zug greift", good);
        Assert.Contains("zwei Feuerschläge", bad);
        Assert.Contains("niemand greift ihn an", bad);
    }
}
