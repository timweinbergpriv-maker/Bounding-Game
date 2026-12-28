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

    [Theory]
    [InlineData(Approach.Careful, true)]
    [InlineData(Approach.Fast, false)]
    public void Medics_on_their_way_take_the_detour_and_go_on_to_their_goal(Approach approach, bool comes)
    {
        var simulation = new Simulation(new GameMap(240, 100), 1);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(110, 75), 0);
        var medics = simulation.AddSquad(0, SquadType.Medic, new(30, 40), 0);
        foreach (var man in squad.Members) man.SmokeGrenades = 0;
        var goal = new Vector2(210, 40);
        simulation.Submit(0, new MoveCommand([medics.Id], new Order(goal, 0, Formation.Line, approach)));
        Run(simulation, 8);
        var victims = squad.Members.Skip(3).ToList();
        foreach (var victim in victims) simulation.World.Combat.Strike(victim, Wound.Critical);

        var tended = 0;
        var heard = Run(simulation, 240, () =>
            tended += simulation.Events.OfType<RadioEvent>().Count(e => e.Text == "Verwundeter geborgen." && simulation.Soldiers[e.SoldierId].Squad == medics));
        // Told to hurry they first go where they were sent. Once there they are free to help.
        var answer = heard.First(h => h.Squad == medics.Id && h.To == squad.Id);
        Assert.Equal(comes ? "Sanitäter kommt." : "Negativ. Eigener Auftrag geht vor.", answer.Text);
        if (comes) Assert.True(tended >= 1, "The medics tended nobody.");
        Assert.Equal(goal, medics.Order!.Target);
        Assert.True(Vector2.Distance(medics.Centre, goal) < 15, $"The medics are at {medics.Centre}.");
    }

    [Fact]
    public void A_squad_short_of_ammunition_gets_some_from_a_neighbour_who_goes_back_afterwards()
    {
        var simulation = new Simulation(new GameMap(220, 100), 1);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(140, 50), 0);
        var neighbour = simulation.AddSquad(0, SquadType.Rifle, new(70, 60), 0);
        Run(simulation, 2);
        foreach (var man in squad.Members) man.Weapon.SpareMagazines = 0;
        var before = neighbour.Members.Sum(m => m.Weapon.SpareMagazines);

        var heard = Run(simulation, 90);
        Assert.Equal(["Munition knapp. Erbitten Munition.", "Munition kommt.", "Munition übergeben."], heard.Select(h => h.Text));
        Assert.Equal((neighbour.Id, squad.Id), (heard[2].Squad, heard[2].To!.Value));
        var given = squad.Members.Sum(m => m.Weapon.SpareMagazines);
        Assert.True(given >= 2 * squad.Members.Count, $"The squad got {given} magazines.");
        Assert.Equal(before, given + neighbour.Members.Sum(m => m.Weapon.SpareMagazines));
        Assert.True(neighbour.Members.Sum(m => m.Weapon.SpareMagazines) * 2 >= before, "The neighbour gave away more than half.");

        Run(simulation, 60);
        Assert.Null(simulation.World.Net.HelpedBy(neighbour));
        Assert.True(Vector2.Distance(neighbour.Centre, new(70, 60)) < 15, $"The neighbour is at {neighbour.Centre}.");
    }

    [Fact]
    public void A_neighbour_who_is_short_himself_keeps_his_ammunition()
    {
        var simulation = new Simulation(new GameMap(220, 100), 1);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(140, 50), 0);
        var neighbour = simulation.AddSquad(0, SquadType.Rifle, new(70, 60), 0);
        Run(simulation, 2);
        foreach (var man in squad.Members) man.Weapon.SpareMagazines = 0;
        foreach (var man in neighbour.Members) man.Weapon.SpareMagazines = 2;

        var heard = Run(simulation, 60);
        Assert.Equal(["Munition knapp. Erbitten Munition.", "Negativ. Munition knapp."], heard.Select(h => h.Text));
        Assert.All(squad.Members, man => Assert.Equal(0, man.Weapon.SpareMagazines));
    }

    [Fact]
    public void A_squad_without_smoke_asks_and_the_neighbour_throws_it()
    {
        var thrown = Count(seed =>
        {
            var map = new GameMap(160, 60);
            map.Fill(30, 10, 1, 40, Terrain.LowWall);
            var simulation = new Simulation(map, (uint)seed);
            var squad = simulation.AddSquad(0, SquadType.Rifle, new(26, 24), 0);
            var neighbour = simulation.AddSquad(0, SquadType.Rifle, new(26, 40), 0);
            simulation.AddSquad(1, SquadType.MachineGun, new(130, 30), MathF.PI);
            foreach (var member in squad.Members) member.SmokeGrenades = 0;
            Run(simulation, 10);
            var victim = squad.Members[^1];
            victim.Position = new Vector2(36, 26);
            simulation.World.Combat.Strike(victim, Wound.Critical);

            var heard = Run(simulation, 40);
            var request = heard.Find(h => h.Squad == squad.Id && h.Text.EndsWith("Erbitten Rauch."));
            var answer = heard.Find(h => h.Squad == neighbour.Id && h.To == squad.Id && h.Text == "Rauch kommt.");
            var isHidden = simulation.TakeSnapshot(0).Smoke.Any(cloud => Vector2.Distance(new(cloud.Centre.X, cloud.Centre.Z), victim.Position) < 20);
            return request is not null && answer is not null && isHidden && neighbour.Members.Sum(m => m.SmokeGrenades) < neighbour.Members.Count;
        });
        Assert.True(thrown >= 0.8 * Runs, $"The neighbour threw smoke in {thrown} of {Runs} battles.");
    }

    [Fact]
    public void A_squad_that_is_outnumbered_calls_for_another_which_comes_up_beside_it()
    {
        var joined = Count(seed =>
        {
            var map = new GameMap(260, 100);
            map.Fill(100, 30, 1, 40, Terrain.LowWall);
            map.AddBuilding(new Building(50, 10, 6, 80, 6));
            var simulation = new Simulation(map, (uint)seed);
            var squad = simulation.AddSquad(0, SquadType.Rifle, new(96, 50), 0);
            var reserve = simulation.AddSquad(0, SquadType.Rifle, new(20, 50), 0);
            var enemies = new[] { 35, 50, 65 }.Select(z => simulation.AddSquad(1, SquadType.Rifle, new(220, z), MathF.PI).Id).ToArray();
            simulation.Submit(1, new MoveCommand(enemies, new Order(new(120, 50), null, Formation.Line)));

            var nearest = float.MaxValue;
            var heard = Run(simulation, 150, () => nearest = MathF.Min(nearest, Vector2.Distance(reserve.Centre, squad.Centre)));
            return heard.Exists(h => h.Squad == squad.Id && h.Text == "Erbitten Verstärkung.")
                && heard.Exists(h => h.Squad == reserve.Id && h.To == squad.Id && h.Text == "Verstärkung kommt.") && nearest < 55;
        });
        Assert.True(joined >= 0.8 * Runs, $"The reserve came in {joined} of {Runs} battles.");
    }

    [Fact]
    public void A_reserve_that_was_told_to_do_exactly_as_ordered_stays_where_it_is()
    {
        var stayed = Count(seed =>
        {
            var map = new GameMap(260, 100);
            map.Fill(100, 30, 1, 40, Terrain.LowWall);
            map.AddBuilding(new Building(50, 10, 6, 80, 6));
            var simulation = new Simulation(map, (uint)seed);
            var squad = simulation.AddSquad(0, SquadType.Rifle, new(96, 50), 0);
            var reserve = simulation.AddSquad(0, SquadType.Rifle, new(20, 50), 0);
            simulation.Submit(0, new MoveCommand([reserve.Id], new Order(new(20, 50), 0, Freedom: Freedom.Tight)));
            var enemies = new[] { 35, 50, 65 }.Select(z => simulation.AddSquad(1, SquadType.Rifle, new(220, z), MathF.PI).Id).ToArray();
            simulation.Submit(1, new MoveCommand(enemies, new Order(new(120, 50), null, Formation.Line)));

            var heard = Run(simulation, 150);
            return Vector2.Distance(reserve.Centre, new(20, 50)) < 10 && !heard.Exists(h => h.Text == "Verstärkung kommt.")
                && (!heard.Exists(h => h.Text == "Erbitten Verstärkung.") || heard.Exists(h => h.Squad == reserve.Id && h.Text == "Negativ. Eigener Auftrag geht vor."));
        });
        Assert.Equal(Runs, stayed);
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
