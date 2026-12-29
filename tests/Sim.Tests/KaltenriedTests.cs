using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>Plays the second mission: the First Platoon goes by itself, and what the player does decides how it fares.</summary>
public class KaltenriedTests
{
    private static readonly Scenario Kaltenried = Campaign.Missions[1];

    /// <summary>Holds the village around the crossing and leaves with the last group.</summary>
    internal sealed class Commander(uint seed, bool commands = true, bool fetches = true)
    {
        private const float LongestWait = 240;
        private float _since;

        public LocalSession Session { get; } = ScenarioRun.Start(Kaltenried, seed);
        public ScenarioRun Run => Session.Script!;
        public Stage Stage => Run.Stage;

        public void Play(float seconds)
        {
            for (var tick = 0; tick < seconds * Simulation.TicksPerSecond && Run.Outcome == Outcome.Open; tick++)
            {
                if (tick % Simulation.TicksPerSecond == 0 && commands) Act((int)Stage.Clock);
                Session.Advance(Simulation.TickSeconds);
                Run.Update(new PlayerView(), Simulation.TickSeconds);
            }
        }

        private void Act(int clock)
        {
            if (clock == 1)
            {
                Send("Alfa", new(308, 222));
                Send("Bravo", fetches ? KaltenriedGround.Chapel : new(312, 254));
                Send("Charlie", new(286, 221));
                Send("Echo", new(276, 256));
                Send("Foxtrot", new(212, 332));
            }
            if (clock == 150) Send("Bravo", new(312, 254));
            var isTime = Stage.Note("Gruppen fertig") == 3;
            if (!isTime) return;
            if (_since == 0) _since = clock;
            var walkers = Stage.Squads.SelectMany(squad => squad.Fit).Where(man => man.Condition is { Wound: < Wound.Severe, Spirit: not Spirit.Broken }).ToList();
            var areThere = walkers.All(man => Vector2.Distance(man.Position, KaltenriedGround.RoadOut) < 34);
            if (Run.CanLeave && clock > _since + 20 && (areThere || clock > _since + LongestWait)) Run.GoOn();
            if ((int)(clock - _since) % 60 != 0) return;
            foreach (var name in new[] { "Alfa", "Bravo", "Charlie", "Delta", "Echo", "Foxtrot" }) Send(name, KaltenriedGround.RoadOut, Freedom.Tight, Approach.Fast);
        }

        private void Send(string name, Vector2 place, Freedom freedom = Freedom.Normal, Approach approach = Approach.Careful)
        {
            if (Stage.Has(name)) Session.Send(new MoveCommand([Stage[name].Id], new Order(place, Approach: approach, Freedom: freedom)));
        }
    }

    private static List<Commander> PlayMany(int runs, bool commands = true, bool fetches = true)
    {
        var played = new System.Collections.Concurrent.ConcurrentBag<Commander>();
        Parallel.For(1, runs + 1, seed =>
        {
            var commander = new Commander((uint)seed, commands, fetches);
            commander.Play(1500);
            played.Add(commander);
        });
        foreach (var each in played)
        {
            var own = each.Stage.Squads.SelectMany(squad => squad.Members).ToList();
            Console.WriteLine($"{each.Run.Outcome} nach {each.Stage.Clock:0} s, Gruppen {each.Stage.Note("Gruppen durch")} von {each.Stage.Note("Gruppen fertig")}, gerettet {each.Stage.Note("Gerettet")}, "
                + $"gefallen {own.Count(man => !man.Condition.IsAlive)} von {own.Count}, {string.Join(" ", each.Run.Lines.Select(line => $"{line.Id}@{line.Tick / 20}"))}");
        }
        return [.. played];
    }

    [Fact]
    public void Whoever_holds_the_crossing_brings_the_first_platoon_through()
    {
        var played = PlayMany(8);
        Assert.True(played.Count(commander => commander.Run.Outcome == Outcome.Won) >= 5);
    }

    [Fact]
    public void Without_orders_hardly_anything_goes_well()
    {
        var played = PlayMany(4, commands: false);
        Assert.DoesNotContain(played, commander => commander.Run.Outcome == Outcome.Won);
        Assert.True(played.Count(commander => commander.Stage.Note("Gerettet") == 0) >= 2);
    }

    [Fact]
    public void Every_way_is_open()
    {
        var map = KaltenriedGround.Create();
        Vector2[] places = [.. KaltenriedGround.Road.Skip(1).SkipLast(1), .. KaltenriedGround.Lane.Skip(1), .. KaltenriedGround.FarmTrack.Skip(1), .. KaltenriedGround.Ditch,
            KaltenriedGround.NorthEdge, KaltenriedGround.LaneIn, KaltenriedGround.RoadOut, KaltenriedGround.Chapel, KaltenriedGround.Farm, KaltenriedGround.Knoll];
        Assert.All(places, place => Assert.True(map.IsPassable(place) && map.AreConnected(map.CellOf(places[0]), map.CellOf(place)), place.ToString()));
        Assert.All(map.Buildings, house => Assert.True(house.IsEnterable));
    }
}
