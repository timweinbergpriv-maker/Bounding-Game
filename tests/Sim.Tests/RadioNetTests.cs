using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>What squads settle among themselves over the radio: one asks, another answers and acts on it.</summary>
public class RadioNetTests
{
    private const int Runs = 40;
    private const string Request = "Erbitten Feuerschutz.";

    private sealed record Heard(int Tick, int Squad, int? To, string Text);

    /// <summary>
    /// A rifle squad is to advance on a machine gun and riflemen behind a wall, across open ground.
    /// A machine gun squad of its own side stands back to the right and was told nothing.
    /// </summary>
    private static (Simulation Simulation, Squad Asker, Squad Neighbour) Attack(int seed, Action<GameMap>? build = null)
    {
        var map = new GameMap(220, 100);
        map.Fill(167, 40, 1, 20, Terrain.LowWall);
        build?.Invoke(map);
        var simulation = new Simulation(map, (uint)seed);
        var asker = simulation.AddSquad(0, SquadType.Rifle, new(60, 40), 0);
        var neighbour = simulation.AddSquad(0, SquadType.MachineGun, new(50, 70), 0);
        simulation.AddSquad(1, SquadType.MachineGun, new(170, 50), MathF.PI);
        simulation.AddSquad(1, SquadType.Rifle, new(172, 44), MathF.PI);
        simulation.Submit(0, new MoveCommand([asker.Id], new Order(new(170, 50), 0, Formation.Line)));
        return (simulation, asker, neighbour);
    }

    private static List<Heard> Run(Simulation simulation, float seconds, Action? afterEachStep = null)
    {
        var heard = new List<Heard>();
        for (var i = 0; i < seconds * Simulation.TicksPerSecond; i++)
        {
            simulation.Step();
            heard.AddRange(simulation.TakeSnapshot(0).Events.OfType<RadioEvent>()
                .Select(e => new Heard(simulation.Tick, simulation.Soldiers[e.SoldierId].Squad.Id, e.ToSquad, e.Text)));
            afterEachStep?.Invoke();
        }
        return heard;
    }

    private static int Count(Func<int, bool> isAsExpected)
    {
        var count = 0;
        Parallel.For(1, Runs + 1, seed =>
        {
            if (isAsExpected(seed)) Interlocked.Increment(ref count);
        });
        return count;
    }

    [Fact]
    public void A_squad_that_cannot_get_on_asks_for_cover_and_the_neighbour_gives_it()
    {
        var answered = Count(seed =>
        {
            var (simulation, asker, neighbour) = Attack(seed);
            var shots = 0;
            var heard = Run(simulation, 30, () =>
            {
                if (neighbour.Tactics.Drill == Drill.Support) shots += simulation.Events.OfType<ShotEvent>().Count(shot => neighbour.Members.Any(m => m.Id == shot.SoldierId));
            });
            var request = heard.Find(h => h.Squad == asker.Id && h.Text.EndsWith(Request));
            var answer = heard.Find(h => h.Squad == neighbour.Id && h.To == asker.Id && h.Text == "Feuerschutz steht.");
            return request is not null && answer is not null && answer.Tick > request.Tick && shots >= 10;
        });
        Assert.True(answered >= 0.9 * Runs, $"The neighbour covered the squad in {answered} of {Runs} battles.");
    }

    [Fact]
    public void With_cover_the_squad_goes_on_and_without_it_stays_down()
    {
        float Progress(int seed, bool hasNeighbour)
        {
            var (simulation, asker, neighbour) = Attack(seed);
            if (!hasNeighbour) foreach (var man in neighbour.Members) simulation.World.Combat.Strike(man, Wound.Critical);
            var start = asker.Centre.X;
            Run(simulation, 45);
            return asker.Centre.X - start;
        }

        float with = 0, without = 0;
        var gate = new object();
        Parallel.For(1, Runs + 1, seed =>
        {
            var (a, b) = (Progress(seed, true), Progress(seed, false));
            lock (gate) (with, without) = (with + a, without + b);
        });
        Assert.True(with > without + 5 * Runs, $"With cover the squad got {with / Runs:0} m ahead, without {without / Runs:0} m.");
    }

    [Fact]
    public void A_neighbour_behind_a_house_says_that_it_has_no_field_of_fire()
    {
        var refused = Count(seed =>
        {
            var (simulation, asker, neighbour) = Attack(seed, map => map.AddBuilding(new Building(62, 56, 6, 30, 6)));
            var heard = Run(simulation, 30);
            return heard.Exists(h => h.Squad == neighbour.Id && h.To == asker.Id && h.Text == "Negativ. Kein Schussfeld.")
                && !heard.Exists(h => h.Text == "Feuerschutz steht.") && neighbour.Tactics.Drill != Drill.Support;
        });
        Assert.True(refused >= 0.9 * Runs, $"The neighbour declined in {refused} of {Runs} battles.");
    }

    [Fact]
    public void A_neighbour_that_must_not_fire_says_so_and_stays_quiet()
    {
        var refused = Count(seed =>
        {
            var (simulation, asker, neighbour) = Attack(seed);
            simulation.Submit(0, new MoveCommand([neighbour.Id], new Order(new(50, 70), 0, FireRule: FireRule.Hold)));
            var shots = 0;
            var heard = Run(simulation, 8, () => shots += simulation.Events.OfType<ShotEvent>().Count(shot => neighbour.Members.Any(m => m.Id == shot.SoldierId)));
            return heard.Exists(h => h.Squad == neighbour.Id && h.To == asker.Id && h.Text == "Negativ. Haben Feuerverbot.") && shots == 0;
        });
        Assert.True(refused >= 0.9 * Runs, $"The neighbour declined in {refused} of {Runs} battles.");
    }

    [Fact]
    public void An_order_of_the_player_ends_the_help_at_once_and_the_helper_says_so()
    {
        var ended = Count(seed =>
        {
            var (simulation, asker, neighbour) = Attack(seed);
            var net = simulation.World.Net;
            for (var i = 0; i < 600 && net.HelpedBy(neighbour)?.Standing.Contains(neighbour) != true; i++) simulation.Step();
            if (net.HelpedBy(neighbour) is not { } request || request.Asker != asker || !asker.Tactics.StillNeeds(request)) return false;

            simulation.Submit(0, new MoveCommand([neighbour.Id], new Order(new(20, 90))));
            var heard = Run(simulation, 3);
            return simulation.World.Net.HelpedBy(neighbour) is null
                && heard.Exists(h => h.Squad == neighbour.Id && h.To == asker.Id && h.Text == "Stellen Feuerschutz ein.");
        });
        Assert.True(ended >= 0.8 * Runs, $"The help ended as it should in {ended} of {Runs} battles.");
    }

    [Fact]
    public void Two_squads_that_both_need_cover_do_not_cover_each_other()
    {
        Parallel.For(1, Runs + 1, seed =>
        {
            var (simulation, _, _) = Attack(seed);
            Run(simulation, 120, () =>
            {
                foreach (var squad in simulation.Squads)
                {
                    if (simulation.World.Net.HelpedBy(squad) is not { Need: Need.CoveringFire } request) continue;
                    Assert.NotEqual(squad, simulation.World.Net.HelpedBy(request.Asker)?.Asker);
                }
            });
        });
    }

    [Fact]
    public void Medics_come_when_called_tend_the_wounded_and_go_back()
    {
        var simulation = new Simulation(new GameMap(220, 100), 1);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(150, 50), 0);
        var medics = simulation.AddSquad(0, SquadType.Medic, new(40, 50), 0);
        foreach (var man in squad.Members) man.SmokeGrenades = 0;
        Run(simulation, 2);
        var victims = squad.Members.Skip(3).ToList();
        foreach (var victim in victims) simulation.World.Combat.Strike(victim, Wound.Critical);

        var heard = Run(simulation, 10);
        Assert.Equal(["Erbitten Sanitäter.", "Sanitäter kommt."], heard.Select(h => h.Text));
        Assert.Equal((medics.Id, squad.Id), (heard[1].Squad, heard[1].To!.Value));

        var nearest = float.MaxValue;
        var tended = 0;
        Run(simulation, 150, () =>
        {
            nearest = MathF.Min(nearest, Vector2.Distance(medics.Centre, squad.Centre));
            tended += simulation.Events.OfType<RadioEvent>().Count(e => e.Text == "Verwundeter geborgen." && simulation.Soldiers[e.SoldierId].Squad == medics);
        });
        Assert.True(nearest < 30, $"The medics came as near as {nearest} m.");
        Assert.True(tended >= 1, "The medics tended nobody.");
        Assert.DoesNotContain(victims, victim => victim.Condition.IsBleeding);
        Run(simulation, 60);
        Assert.Null(simulation.World.Net.HelpedBy(medics));
        Assert.True(Vector2.Distance(medics.Centre, new(40, 50)) < 15, $"The medics are at {medics.Centre}.");
    }

    [Fact]
    public void Nobody_calls_when_nobody_could_answer()
    {
        var map = new GameMap(220, 100);
        map.Fill(167, 40, 1, 20, Terrain.LowWall);
        var simulation = new Simulation(map, 1);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(60, 40), 0);
        simulation.AddSquad(1, SquadType.MachineGun, new(170, 50), MathF.PI);
        simulation.Submit(0, new MoveCommand([squad.Id], new Order(new(170, 50), 0, Formation.Line)));

        var heard = Run(simulation, 120);
        Assert.DoesNotContain(heard, h => h.Text.Contains("Erbitten"));
    }
}
