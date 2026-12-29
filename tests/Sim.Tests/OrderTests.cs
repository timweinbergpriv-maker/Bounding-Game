using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>Orders are carried out by every kind of squad, and whatever cannot be done is explained.</summary>
public class OrderTests
{
    private static readonly Vector2 Start = new(30, 50);

    public static TheoryData<SquadType> Kinds => [.. Enum.GetValues<SquadType>()];

    public static TheoryData<SquadType, Deed> Deeds
    {
        get
        {
            var all = new TheoryData<SquadType, Deed>();
            foreach (var type in Enum.GetValues<SquadType>())
                foreach (var deed in Enum.GetValues<Deed>()) all.Add(type, deed);
            return all;
        }
    }

    [Theory, MemberData(nameof(Kinds))]
    public void A_squad_goes_where_it_is_sent_and_says_so(SquadType type)
    {
        var (simulation, squad) = Field(type);
        Send(simulation, squad, new(120, 40));
        var said = Run(simulation, squad, 120);
        Assert.True(Vector2.Distance(squad.Centre, new(120, 40)) < 10, $"{squad.Centre}");
        Assert.Contains(said, text => text.StartsWith("Stellung erreicht."));
        Assert.Null(TroubleOf(simulation));
    }

    [Theory, MemberData(nameof(Kinds))]
    public void The_last_order_counts(SquadType type)
    {
        var (simulation, squad) = Field(type);
        Send(simulation, squad, new(120, 40));
        Run(simulation, squad, 8);
        Send(simulation, squad, new(40, 85));
        Run(simulation, squad, 120);
        Assert.True(Vector2.Distance(squad.Centre, new(40, 85)) < 10, $"{squad.Centre}");
    }

    [Theory, MemberData(nameof(Kinds))]
    public void A_halted_squad_stays_where_it_is(SquadType type)
    {
        var (simulation, squad) = Field(type);
        Send(simulation, squad, new(150, 50));
        Run(simulation, squad, 10);
        var halted = squad.Centre;
        Assert.True(Vector2.Distance(halted, Start) > 5);
        simulation.Submit(0, new StopCommand([squad.Id]));
        Run(simulation, squad, 30);
        Assert.True(Vector2.Distance(squad.Centre, halted) < 12, $"{halted} {squad.Centre}");
    }

    [Theory, MemberData(nameof(Kinds))]
    public void A_place_without_a_way_is_not_reported_as_reached(SquadType type)
    {
        var map = new GameMap(200, 100);
        map.Fill(100, 0, 12, 100, Terrain.Water);
        var (simulation, squad) = Field(type, map);
        Send(simulation, squad, new(150, 50));
        var said = Run(simulation, squad, 90);
        Assert.DoesNotContain(said, text => text.StartsWith("Stellung erreicht."));
        Assert.Equal("Findet keinen Weg zum Ziel", TroubleOf(simulation));

        Send(simulation, squad, new(60, 50));
        Run(simulation, squad, 60);
        Assert.True(Vector2.Distance(squad.Centre, new(60, 50)) < 10, $"{squad.Centre}");
        Assert.Null(TroubleOf(simulation));
    }

    /// <summary>The one thing that must never happen is that the player hears and sees nothing at all.</summary>
    [Theory, MemberData(nameof(Deeds))]
    public void Every_deed_is_answered(SquadType type, Deed deed)
    {
        foreach (var metres in new[] { 5, 20, 110, 250, 420 })
        {
            var (simulation, squad) = Field(type);
            var said = Run(simulation, squad, 3, new ActCommand([squad.Id], deed, Start + new Vector2(metres, 0)));
            // Without a word it also counts when the plan of the squad shows what it is about to do.
            var isShown = simulation.TakeSnapshot(0).Squads[0].Plan?.Deed == deed;
            Assert.True(said.Count > 0 || isShown || TroubleOf(simulation) is not null, $"{type} {deed} {metres} m");
        }
    }

    [Theory, MemberData(nameof(Kinds))]
    public void Every_order_to_build_is_answered(SquadType type)
    {
        foreach (var work in Enum.GetValues<WorkKind>())
        {
            var (simulation, squad) = Field(type);
            var place = Start + new Vector2(20, 0);
            var said = Run(simulation, squad, 1, new FortifyCommand([squad.Id], work, place, place));
            Assert.True(said.Count > 0 || TroubleOf(simulation) is not null, $"{type} {work}");
        }
    }

    [Theory]
    [InlineData(SquadType.Rifle, Deed.Clear, 20, "Das können nur Pioniere")]
    [InlineData(SquadType.Engineer, Deed.Clear, 20, "Hier gibt es nichts zu räumen")]
    [InlineData(SquadType.Rifle, Deed.Suppress, 330, "Zu weit weg zum Schießen")]
    [InlineData(SquadType.Rifle, Deed.Grenade, 60, "Zu weit für eine Handgranate")]
    [InlineData(SquadType.Rifle, Deed.Smoke, 60, "Zu weit für eine Rauchgranate")]
    [InlineData(SquadType.Rifle, Deed.Recover, 60, "Niemand zu bergen")]
    [InlineData(SquadType.Rifle, Deed.Board, 60, "Dort steht kein eigenes Fahrzeug")]
    [InlineData(SquadType.Rifle, Deed.Bombard, 60, "Hat keine schwere Waffe")]
    [InlineData(SquadType.Rifle, Deed.Scout, 60, "Hat keine Drohnen")]
    [InlineData(SquadType.Mortar, Deed.Bombard, 30, "Zu nah dran, mehr Abstand nötig")]
    [InlineData(SquadType.AntiTank, Deed.Bombard, 300, "Zu weit weg, näher heran")]
    [InlineData(SquadType.Drone, Deed.DroneStrike, 350, "Zu weit für die Drohne")]
    [InlineData(SquadType.Tank, Deed.Bombard, 7, "Zu nah dran, mehr Abstand nötig")]
    [InlineData(SquadType.Tank, Deed.Smoke, 20, "Geht nicht mit einem Fahrzeug")]
    [InlineData(SquadType.Carrier, Deed.Dismount, 20, "Niemand fährt mit")]
    public void A_refusal_gives_its_reason_for_a_while(SquadType type, Deed deed, int metres, string reason)
    {
        var (simulation, squad) = Field(type);
        simulation.Submit(0, new ActCommand([squad.Id], deed, Start + new Vector2(metres, 0)));
        Run(simulation, squad, 5);
        Assert.Equal(reason, TroubleOf(simulation));
        Run(simulation, squad, 15);
        Assert.Null(TroubleOf(simulation));
    }

    [Theory]
    [InlineData(SquadType.Rifle, Deed.Suppress)]
    [InlineData(SquadType.Tank, Deed.Suppress)]
    [InlineData(SquadType.Tank, Deed.Bombard)]
    [InlineData(SquadType.AntiTank, Deed.Bombard)]
    public void A_wall_in_the_line_of_fire_is_named(SquadType type, Deed deed)
    {
        var map = new GameMap(460, 100);
        map.AddBuilding(new Building(60, 35, 8, 30, 6));
        var (simulation, squad) = Field(type, map);
        simulation.Submit(0, new ActCommand([squad.Id], deed, new(120, 50)));
        Run(simulation, squad, 1);
        Assert.Equal("Kein freies Schussfeld dorthin", TroubleOf(simulation));
    }

    [Fact]
    public void A_new_order_ends_the_talk_about_the_last_one()
    {
        var (simulation, squad) = Field(SquadType.Rifle);
        simulation.Submit(0, new ActCommand([squad.Id], Deed.Grenade, new(120, 50)));
        Run(simulation, squad, 1);
        Assert.NotNull(TroubleOf(simulation));
        Send(simulation, squad, new(120, 40));
        Run(simulation, squad, 1);
        Assert.Null(TroubleOf(simulation));
    }

    [Fact]
    public void Whoever_cannot_do_it_stays_quiet_when_another_squad_can()
    {
        var (simulation, rifles) = Field(SquadType.Rifle);
        var tank = simulation.AddSquad(0, SquadType.Tank, new(30, 80), 0);
        Run(simulation, rifles, 2, new ActCommand([rifles.Id, tank.Id], Deed.Smoke, new(48, 50)));
        Assert.All(simulation.TakeSnapshot(0).Squads, squad => Assert.Null(squad.Trouble));
    }

    [Fact]
    public void A_drone_team_told_to_fall_back_does_not_start_a_drone_first()
    {
        var (simulation, squad) = Field(SquadType.Drone);
        var said = Run(simulation, squad, 60, new ActCommand([squad.Id], Deed.BreakAway, Start));
        Assert.True(said.Count(text => text == "Sprung!") < 8, string.Join(" / ", said));
    }

    /// <summary>Between trunks a vehicle once got caught, stayed there for good and said it had arrived.</summary>
    [Theory]
    [InlineData(SquadType.Carrier)]
    [InlineData(SquadType.Tank)]
    public void Vehicles_find_their_way_through_woods_and_villages(SquadType type)
    {
        var failures = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.For(0, 12, seed =>
        {
            var map = MapGenerator.Create(new MapSettings(MapSize.Small, (Relief)(seed % 3), 0, 1, 2, 1, 1, 6, (WoodSize)(seed % 3), (Amount)2, (Amount)2, (uint)(11 + seed % 3)).Fitted());
            var random = new Random(seed);
            var simulation = new Simulation(map, (uint)seed);
            var squad = simulation.AddSquad(0, type, Any(), 0);
            for (var leg = 0; leg < 3; leg++)
            {
                var goal = Any();
                Send(simulation, squad, goal);
                for (var tick = 0; tick < 300 * Simulation.TicksPerSecond && (tick < 40 || squad.Vehicle!.Way is not null); tick++) simulation.Step();
                if (Vector2.Distance(squad.Centre, goal) > 15) failures.Add($"{seed}/{leg}: {squad.Centre} -> {goal}, {TroubleOf(simulation)}");
            }

            Vector2 Any()
            {
                while (true)
                {
                    var place = new Vector2(random.Next(8, map.Width - 8) + 0.5f, random.Next(8, map.Depth - 8) + 0.5f);
                    if (map.IsPassable(place) && map.HouseAt(place) is null) return place;
                }
            }
        });
        Assert.Empty(failures);
    }

    private static (Simulation, Squad) Field(SquadType type, GameMap? map = null)
    {
        var simulation = new Simulation(map ?? new GameMap(460, 100), 3);
        var squad = simulation.AddSquad(0, type, Start, 0);
        simulation.Step();
        return (simulation, squad);
    }

    private static void Send(Simulation simulation, Squad squad, Vector2 goal) =>
        simulation.Submit(0, new MoveCommand([squad.Id], new Order(goal)));

    private static string? TroubleOf(Simulation simulation) => simulation.TakeSnapshot(0).Squads[0].Trouble;

    /// <summary>What the squads said meanwhile, over the radio and among themselves.</summary>
    private static List<string> Run(Simulation simulation, Squad squad, float seconds, Command? command = null)
    {
        if (command is not null) simulation.Submit(squad.Player, command);
        var said = new List<string>();
        for (var tick = 0; tick < seconds * Simulation.TicksPerSecond; tick++)
        {
            simulation.Step();
            foreach (var happened in simulation.Events)
            {
                if (happened is RadioEvent radio) said.Add(radio.Text);
                if (happened is CallEvent call) said.Add(call.Text);
            }
        }
        return said;
    }
}
