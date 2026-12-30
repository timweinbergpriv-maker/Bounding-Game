using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>Plays the fourth mission: dig in, sit out the mortars, hold the top.</summary>
public class HoeheTests
{
    private static readonly Scenario Hoehe = Campaign.Missions[3];

    /// <summary>Digs in on the top and behind it, takes everybody back while the bombs fall, and mans the trench again.</summary>
    internal sealed class Commander(uint seed, Platoon? platoon = null, bool commands = true)
    {
        public LocalSession Session { get; } = ScenarioRun.Start(Hoehe, seed, platoon: platoon);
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
                Dig(["Alfa", "Bravo"], WorkKind.Trench, new(193, 188), new(193, 226));
                Dig(["Golf"], WorkKind.GunNest, new(192, 206), new(192, 207));
                Dig(["Echo", "Foxtrot"], WorkKind.Trench, new(132, 196), new(132, 214));
            }
            if ((Run.Step.Id == "hold" || clock > 60 && Stage.Note("Graben") >= 37 && Stage.Note("Hinterer Graben") >= 16) && Stage.IsFirst("Test bezieht")) Man();
            if (Stage.HasSaid("shells") && Stage.IsFirst("Test geht"))
                foreach (var name in new[] { "Alfa", "Bravo", "Charlie", "Echo", "Foxtrot", "Golf" }) Send(name, new(132, 196 + name.Length * 2), Approach.Fast, Freedom.Tight);
            if (Stage.HasSaid("shells_over") && Stage.IsFirst("Test kommt")) Man(Approach.Fast);
        }

        private void Man(Approach approach = Approach.Careful)
        {
            Send("Alfa", new(193, 195), approach);
            Send("Bravo", new(193, 218), approach);
            Send("Charlie", new(192, 206), approach);
            Send("Echo", new(186, 244), approach);
            Send("Foxtrot", new(188, 166), approach);
            Send("Golf", new(176, 206), approach);
        }

        private void Send(string name, Vector2 place, Approach approach, Freedom freedom = Freedom.Normal)
        {
            if (Stage.Has(name)) Session.Send(new MoveCommand([Stage[name].Id], new Order(place, 0, Approach: approach, Freedom: freedom)));
        }

        private void Dig(string[] names, WorkKind kind, Vector2 from, Vector2 to) =>
            Session.Send(new FortifyCommand([.. names.Where(Stage.Has).Select(name => Stage[name].Id)], kind, from, to, Facing: 0));
    }

    private static Platoon With(int first, bool isBlown, int rescued = 0) => Platoon.Create() with { FirstPlatoon = first, HasBlownBridge = isBlown, Rescued = rescued };

    private static List<Commander> PlayMany(int runs, Func<uint, Commander> create)
    {
        var played = new System.Collections.Concurrent.ConcurrentBag<Commander>();
        Parallel.For(1, runs + 1, seed =>
        {
            var commander = create((uint)seed);
            commander.Play(1500);
            played.Add(commander);
        });
        foreach (var each in played)
        {
            var own = each.Stage.Squads.SelectMany(squad => squad.Members).ToList();
            Console.WriteLine($"{each.Run.Ending?.Success} nach {each.Stage.Clock:0} s, Graben {each.Stage.Note("Graben")}/{each.Stage.Note("Hinterer Graben")}, MG {each.Stage.Note("MG-Stellung")}, Erster {each.Stage.Platoon!.FirstPlatoon}->{each.Run.Ending?.Platoon?.FirstPlatoon}, "
                + $"einsatzfähig {each.Stage.Squads.Sum(squad => squad.Fit.Count())}, gefallen {own.Count(man => !man.Condition.IsAlive)} von {own.Count}, Gegner {each.Stage.Enemies.Sum(squad => squad.Fit.Count())} von {each.Stage.Enemies.Sum(squad => squad.Members.Count)}, {string.Join(" ", each.Run.Lines.Select(line => $"{line.Id}@{line.Tick / 20}"))}");
        }
        return [.. played];
    }

    [Fact]
    public void Whoever_digs_in_and_gets_out_of_the_shelling_holds_the_hill()
    {
        var played = PlayMany(6, seed => new Commander(seed, With(2, isBlown: true)));
        Assert.True(played.Count(commander => commander.Run.Ending?.Success == Success.Full) >= 4);
        Assert.All(played, commander => Assert.True(commander.Stage.Note("Graben") >= 25 && commander.Stage.Note("Hinterer Graben") >= 12 && commander.Stage.Note("MG-Stellung") >= 2));
        // What has been dug is there for the next mission on this hill, also after the campaign has been saved.
        var platoon = played.First(commander => commander.Run.Ending?.Success == Success.Full).Run.Ending!.Platoon!;
        Assert.True(platoon.HoldsHill);
        Assert.True(platoon.HillWorks.Count(work => work.Kind == WorkKind.Trench) >= 30);
        Assert.Equal(platoon.HillWorks, Campaign.FromJson(new Campaign([platoon]).ToJson())!.Stations[0].HillWorks);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void Without_orders_the_hill_is_mostly_lost_whoever_lies_beside(int neighbours)
    {
        var played = PlayMany(8, seed => new Commander(seed, With(neighbours, isBlown: false), commands: false));
        Assert.True(played.Count(commander => commander.Run.Ending?.Success == Success.Full) <= 4);
    }

    [Fact]
    public void What_happened_before_decides_who_is_there_and_how_the_enemy_comes()
    {
        var (weak, strong) = (new Commander(1, With(0, isBlown: false)), new Commander(1, With(3, isBlown: true, rescued: 2)));
        Assert.Empty(weak.Run.Allies);
        Assert.Equal(4, strong.Run.Allies.Count);
        weak.Play(300);
        strong.Play(300);
        Assert.NotEmpty(weak.Stage.Enemies);
        Assert.Empty(strong.Stage.Enemies);
        Assert.Contains(weak.Run.Lines, line => line.Id == "mines");
        Assert.DoesNotContain(strong.Run.Lines, line => line.Id == "mines");
        var mission = Hoehe.Mission!;
        Assert.NotEqual(mission.BriefingFor(weak.Stage.Platoon!), mission.BriefingFor(strong.Stage.Platoon!));
        Assert.Contains(mission.NotesFor(strong.Stage.Platoon!), note => note.Name == "Erster Zug");
        Assert.DoesNotContain(mission.NotesFor(weak.Stage.Platoon!), note => note.Name == "Erster Zug");
    }

    [Fact]
    public void Mines_on_the_road_stop_the_carrier()
    {
        var commander = new Commander(2, With(3, isBlown: false));
        for (var i = -4; i <= 4; i++) commander.Stage.Raise(0, WorkKind.TankMine, new Vector2(262, 296 + i));
        commander.Play(900);
        Assert.True(commander.Stage["Transportpanzer"].Vehicle is null or { IsWreck: true });
        Assert.Contains(commander.Run.Lines, line => line.Id == "carrier_out");
    }

    [Fact]
    public void The_back_of_the_hill_is_hidden_and_every_place_can_be_reached()
    {
        var map = HoeheGround.Create();
        Vector2[] places = [.. HoeheGround.Road.Skip(1).SkipLast(1), HoeheGround.Top, HoeheGround.BackSlope, HoeheGround.WoodEdge];
        Assert.All(places, place => Assert.True(map.IsPassable(place) && map.AreConnected(map.CellOf(places[0]), map.CellOf(place)), place.ToString()));
        Assert.All(map.Buildings, house => Assert.True(house.IsEnterable));
        for (var x = 230; x < 390; x += 20)
            for (var z = 150; z < 290; z += 20)
            {
                var from = new Vector2(x, z);
                Assert.True(Trace.Visibility(map, At(from, 1.6f), At(HoeheGround.BackSlope, 1.6f)) < 0.05f, from.ToString());
            }

        Vector3 At(Vector2 place, float height) => new(place.X, map.HeightAt(place) + height, place.Y);
    }
}
