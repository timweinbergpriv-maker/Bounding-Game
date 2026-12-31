using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>Plays the seventh mission: two nights of carrying crates to the outpost, a third to relieve it.</summary>
public class AussenpostenTests
{
    private static readonly Scenario November = Campaign.Missions[6];

    private static readonly Vector2[][] Ways =
    [
        AussenpostenGround.WoodTrack,
        [new(100, 210), new(150, 202), new(200, 197), new(250, 194), new(282, 196)],
        AussenpostenGround.Ditch,
    ];

    /// <summary>Goes with two squads and the jammer, on the given way each night, and fetches the third crate afterwards.</summary>
    internal sealed class Commander(uint seed, Platoon platoon, int[] ways, bool commands = true)
    {
        public LocalSession Session { get; } = ScenarioRun.Start(November, seed, platoon: platoon);
        public ScenarioRun Run => Session.Script!;
        public Stage Stage => Run.Stage;
        public int Crates => Stage.Note("Kisten gesamt");
        public int Night => Stage.Note("Nacht");

        /// <summary>For each squad under way: how far it has come on the way, and whether it goes back.</summary>
        private readonly Dictionary<string, (int Leg, bool IsBack)> _under = [];
        private int _night;

        public void Play(float seconds, Func<bool>? until = null)
        {
            for (var tick = 0; tick < seconds * Simulation.TicksPerSecond && Run.Outcome == Outcome.Open && until?.Invoke() != true; tick++)
            {
                if (tick % (5 * Simulation.TicksPerSecond) == 0 && commands) Act();
                Session.Advance(Simulation.TickSeconds);
                Run.Update(new PlayerView(), Simulation.TickSeconds);
            }
        }

        public MissionAction? Action(string start) => Run.Actions.FirstOrDefault(action => action.Text.StartsWith(start));

        private void Act()
        {
            if (Run.Step.Id == "after") return;
            if (_night != Night)
            {
                _night = Night;
                _under.Clear();
                foreach (var name in Night == 3 ? new[] { "Bravo", "Alfa", "Hotel" } : ["Alfa", "Charlie", "Golf", "Hotel"]) _under[name] = (0, false);
                foreach (var name in _under.Keys) Send(name, AussenpostenGround.Depot + new Vector2(0, _under.Keys.ToList().IndexOf(name) * 4 - 6));
                return;
            }
            if (Stage.Clock - Stage.Note("Nacht seit") < 25) return;
            if (Action("Bis zur nächsten") is { } wait) { Run.Do(wait); return; }
            if (Action("Posten ablösen") is { } relieve) { Run.Do(relieve); Send("Alfa", new(300, 196)); Send("Bravo", new(292, 204)); return; }
            if (Night == 3 && Stage.Note("Abgelöst seit") != 0) return;
            var way = Ways[ways[Night - 1]];
            foreach (var (name, (leg, isBack)) in _under.ToList())
            {
                if (!Stage.Has(name) || !Stage[name].Fit.Any()) continue;
                var goal = isBack ? leg < 0 ? AussenpostenGround.Depot : way[leg] : leg >= way.Length ? AussenpostenGround.Outpost : way[leg];
                if (Vector2.Distance(Stage[name].Centre, goal) < 14)
                {
                    if (!isBack && leg >= way.Length)
                    {
                        if (Night == 3) continue;
                        _under[name] = (way.Length - 1, true);
                    }
                    else if (isBack && leg < 0)
                    {
                        if (Left() == 0 || Stage.Clock - Stage.Note("Nacht seit") > 350) continue;
                        _under[name] = (0, false);
                    }
                    else _under[name] = (leg + (isBack ? -1 : 1), isBack);
                }
                else if (Stage[name].Fit.Any(man => man.OrderedPlace is not null)) continue;
                var (at, goesBack) = _under[name];
                Send(name, goesBack ? at < 0 ? AussenpostenGround.Depot : way[at] : at >= way.Length ? AussenpostenGround.Outpost : way[at]);
            }
        }

        private int Left() => Enumerable.Range(0, 3).Count(crate => Stage.Note($"Kiste {crate} da") == 0 && Stage.Note($"Kiste {crate} Träger") == 0);

        private void Send(string name, Vector2 place)
        {
            if (Stage.Has(name)) Session.Send(new MoveCommand([Stage[name].Id], new Order(place, 0, Formation.Column, Approach.Careful, FireRule: null)));
        }
    }

    internal static Platoon With(int village) => Platoon.Create().Join(1, Cast.Harms, 5) with { VillageTaken = village };

    private static List<Commander> PlayMany(int runs, Func<uint, Commander> create)
    {
        var played = new System.Collections.Concurrent.ConcurrentBag<Commander>();
        Parallel.For(1, runs + 1, seed =>
        {
            var commander = create((uint)seed);
            commander.Play(2400);
            played.Add(commander);
        });
        foreach (var each in played)
        {
            var own = each.Stage.Squads.SelectMany(squad => squad.Members).ToList();
            Console.WriteLine($"{each.Run.Ending?.Success} nach {each.Stage.Clock:0} s, Kisten {each.Crates}, zurück {each.Stage.Note("Vom Posten zurück")}, einsatzfähig {each.Stage.Squads.Sum(squad => squad.Fit.Count())}, gefallen {own.Count(man => !man.Condition.IsAlive)} von {own.Count}, "
                + $"{string.Join(" ", each.Run.Lines.Select(line => $"{line.Id}@{line.Tick / 20}"))}");
        }
        return [.. played];
    }

    private static int Successes(List<Commander> played) => played.Count(commander => commander.Run.Ending?.Success == Success.Full);

    [Fact]
    public void With_another_way_every_night_the_outpost_is_mostly_relieved() =>
        Assert.True(Successes(PlayMany(6, seed => new Commander(seed, With(village: 3), [0, 2, 0]))) >= 4);

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void With_the_enemy_near_it_is_harder_but_can_be_done(int village) =>
        Assert.True(Successes(PlayMany(6, seed => new Commander(seed, With(village), [0, 2, 0]))) >= 1);

    [Fact]
    public void Always_the_same_way_mostly_goes_wrong() =>
        Assert.True(Successes(PlayMany(6, seed => new Commander(seed, With(village: 3), [1, 1, 1]))) <= 3);

    [Fact]
    public void Without_orders_nothing_gets_there()
    {
        var idle = new Commander(1, With(village: 3), [], commands: false);
        idle.Play(2400);
        Assert.Equal(0, idle.Crates);
        Assert.Equal(Success.Partial, idle.Run.Ending!.Success);
        Assert.False(idle.Run.Ending.Platoon!.HoldsOutpost);
    }

    [Fact]
    public void The_enemy_waits_where_they_went_the_night_before()
    {
        foreach (var (way, place) in new[] { (0, new Vector2(212, 104)), (2, new Vector2(224, 300)) })
        {
            var commander = new Commander(1, With(village: 3), [way, way, way]);
            commander.Play(900, () => commander.Night == 2);
            Assert.True(Vector2.Distance(commander.Stage["Hinterhalt 2.1"].Centre, place) < 8);
        }
    }

    [Fact]
    public void A_night_that_is_over_brings_everybody_back_to_the_farm()
    {
        var commander = new Commander(1, With(village: 3), [0, 2, 0]);
        commander.Play(900, () => commander.Night == 2);
        Assert.Equal(2, commander.Night);
        Assert.All(commander.Stage.Squads.SelectMany(squad => squad.Fit), man => Assert.True(man.Position.X < AussenpostenGround.OwnLine));
        // Those of the first night are gone, only the new ones lie in wait.
        Assert.All(commander.Stage["Hinterhalt 1.1"].Members, man => Assert.True(!man.Condition.IsAlive || man.Condition.IsEvacuated));
        Assert.True(commander.Stage["Hinterhalt 2.1"].Fit.Any());
        Assert.Equal(0, commander.Stage.Note("Kiste 0 da"));
    }

    [Fact]
    public void Drones_look_for_whoever_is_out_there_and_strike()
    {
        var commander = new Commander(1, With(village: 3), [], commands: false);
        commander.Play(10);
        commander.Session.Send(new MoveCommand([commander.Stage["Alfa"].Id], new Order(new(150, 200), 0, FireRule: null)));
        var kinds = new HashSet<DroneKind>();
        commander.Play(400, () =>
        {
            foreach (var drone in commander.Session.Simulation.World.Drones.Flying.Where(drone => drone.Player != commander.Stage.Player)) kinds.Add(drone.Kind);
            return kinds.Count == 2;
        });
        Assert.Equal(2, kinds.Count);
    }

    [Fact]
    public void Too_many_out_in_the_open_are_heard()
    {
        var commander = new Commander(1, With(village: 3), [], commands: false);
        commander.Play(10);
        foreach (var name in new[] { "Alfa", "Bravo", "Echo" })
            commander.Session.Send(new MoveCommand([commander.Stage[name].Id], new Order(new(150, 200), 0, FireRule: null)));
        var bombs = 0;
        for (var i = 0; i < 100 * Simulation.TicksPerSecond; i++)
        {
            commander.Play(Simulation.TickSeconds);
            bombs += commander.Session.Simulation.World.Events.OfType<BlastEvent>().Count(blast => blast.Explosive == Explosive.MortarBomb);
        }
        Assert.Contains(commander.Run.Lines, line => line.Id == "loud");
        Assert.True(bombs > 0);
    }

    [Fact]
    public void The_briefing_says_how_near_the_enemy_is()
    {
        Assert.Contains("weit weg", string.Join(" ", November.Mission!.BriefingFor(With(village: 3))));
        Assert.Contains("ab der zweiten Nacht", string.Join(" ", November.Mission!.BriefingFor(With(village: 2))));
        Assert.Contains("jede Nacht mit zwei starken Gruppen", string.Join(" ", November.Mission!.BriefingFor(With(village: 0))));
    }
}
