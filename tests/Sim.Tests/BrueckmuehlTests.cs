using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>Plays the third mission: the charges need time, the First Platoon is late, and somebody has to decide.</summary>
public class BrueckmuehlTests
{
    private static readonly Scenario Brueckmuehl = Campaign.Missions[2];

    /// <summary>Holds the east bank, takes everybody back when the First Platoon is over and blows up the bridge.</summary>
    internal sealed class Commander(uint seed, bool commands = true, float patience = 1500)
    {
        private float _since;

        public LocalSession Session { get; } = ScenarioRun.Start(Brueckmuehl, seed);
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
                Send("Golf", BrueckmuehlGround.Bridge.Centre);
                Send("Alfa", new(262, 194));
                Send("Bravo", new(254, 222));
                Send("Charlie", new(240, 204));
                Send("Echo", new(232, 230));
                Send("Foxtrot", new(238, 172));
            }
            if (Run.Actions.Count == 0) return;
            if (clock % 60 == 0) Send("Golf", BrueckmuehlGround.Market);
            var isTime = Stage.HasSaid("passed") || Stage.HasSaid("first_lost") || clock > patience;
            if (!isTime) return;
            if (_since == 0) _since = clock;
            if ((int)(clock - _since) % 40 == 0)
                foreach (var name in new[] { "Alfa", "Bravo", "Charlie", "Delta", "Echo", "Foxtrot" }) Send(name, BrueckmuehlGround.Market, Freedom.Tight, Approach.Fast);
            var action = Run.Actions[0];
            if (Run.DoubtAbout(action) is null || clock > _since + 100) Run.Do(action);
        }

        private void Send(string name, Vector2 place, Freedom freedom = Freedom.Normal, Approach approach = Approach.Careful)
        {
            if (Stage.Has(name)) Session.Send(new MoveCommand([Stage[name].Id], new Order(place, Approach: approach, Freedom: freedom)));
        }
    }

    private static List<Commander> PlayMany(int runs, bool commands = true, float patience = 1500)
    {
        var played = new System.Collections.Concurrent.ConcurrentBag<Commander>();
        Parallel.For(1, runs + 1, seed =>
        {
            var commander = new Commander((uint)seed, commands, patience);
            commander.Play(1500);
            played.Add(commander);
        });
        foreach (var each in played)
        {
            var own = each.Stage.Squads.SelectMany(squad => squad.Members).ToList();
            Console.WriteLine($"{each.Run.Outcome} {each.Run.Ending?.Success} nach {each.Stage.Clock:0} s, Erster {each.Run.Ending?.Platoon?.FirstPlatoon}, gesprengt {each.Stage.Note("Brücke gesprengt")}, verloren {each.Stage.Note("Brücke verloren")}, "
                + $"gefallen {own.Count(man => !man.Condition.IsAlive)} von {own.Count}, {string.Join(" ", each.Run.Lines.Select(line => $"{line.Id}@{line.Tick / 20}"))}");
        }
        return [.. played];
    }

    [Fact]
    public void Whoever_holds_the_other_bank_long_enough_brings_everybody_over()
    {
        var played = PlayMany(6);
        Assert.True(played.Count(commander => commander.Run.Ending?.Success == Success.Full) >= 3);
    }

    [Fact]
    public void Without_orders_the_bridge_stays_up()
    {
        var played = PlayMany(3, commands: false);
        Assert.All(played, commander => Assert.Equal(0, commander.Stage.Note("Brücke gesprengt")));
    }

    [Fact]
    public void Blown_early_it_leaves_the_first_platoon_behind_and_the_river_closed()
    {
        var commander = new Commander(5, patience: 0);
        commander.Play(1000);
        var ending = commander.Run.Ending!;
        Assert.Equal(Outcome.Won, commander.Run.Outcome);
        Assert.Equal(Success.Partial, ending.Success);
        Assert.Equal(0, ending.Platoon!.FirstPlatoon);
        Assert.True(ending.Platoon.HasBlownBridge);
        var map = commander.Session.Map;
        Assert.True(map.IsDown(BrueckmuehlGround.Bridge));
        Assert.False(map.AreConnected(map.CellOf(BrueckmuehlGround.EastEnd), map.CellOf(BrueckmuehlGround.WestEnd)));
    }

    [Fact]
    public void Every_way_is_open_and_only_the_bridge_leads_across()
    {
        var map = BrueckmuehlGround.Create();
        Vector2[] places = [.. BrueckmuehlGround.Road.Skip(1).SkipLast(1), .. BrueckmuehlGround.BankRoad.Skip(1), .. BrueckmuehlGround.MillTrack.Skip(1), .. BrueckmuehlGround.Street,
            BrueckmuehlGround.EastEnd, BrueckmuehlGround.WestEnd, BrueckmuehlGround.QuarryRoad, BrueckmuehlGround.Market];
        Assert.All(places, place => Assert.True(map.IsPassable(place) && map.AreConnected(map.CellOf(places[0]), map.CellOf(place)), place.ToString()));
        Assert.All(map.Buildings, house => Assert.True(house.IsEnterable));
        Assert.False(map.AreOnOneSide(map.CellOf(BrueckmuehlGround.EastEnd), map.CellOf(BrueckmuehlGround.WestEnd)));
    }
}
