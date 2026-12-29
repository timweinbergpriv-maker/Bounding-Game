using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>Who can do what for a wounded man, and the way to the aid station and back.</summary>
public class MedicalTests
{
    private static readonly WoundValues Wounds = Balance.Default.Wounds;

    private static void Run(Simulation simulation, float seconds, Action? each = null)
    {
        for (var i = 0; i < seconds * Simulation.TicksPerSecond; i++)
        {
            simulation.Step();
            each?.Invoke();
        }
    }

    /// <summary>Runs until it is so and says after how many seconds, or fails.</summary>
    private static float Until(Simulation simulation, float atMost, Func<bool> isSo, string what)
    {
        for (var i = 0; i < atMost * Simulation.TicksPerSecond; i++)
        {
            if (isSo()) return i * Simulation.TickSeconds;
            simulation.Step();
        }
        Assert.Fail($"Not within {atMost} s: {what}");
        return 0;
    }

    private static Simulation Field(out Squad squad, SquadType type = SquadType.Rifle)
    {
        var simulation = new Simulation(new GameMap(120, 60), 3);
        squad = simulation.AddSquad(0, type, new(30, 30), 0);
        return simulation;
    }

    /// <summary>An operation on open ground without the enemy, with a finished aid station at the base.</summary>
    internal static (Simulation Simulation, Structure Station) WithStation()
    {
        var simulation = new Simulation(new GameMap(300, 120), 1);
        simulation.BeginOperation();
        foreach (var man in simulation.Squads.Where(squad => squad.Player == 1).SelectMany(squad => squad.Members)) simulation.World.Combat.Strike(man, Wound.Dead);
        var home = simulation.World.Operation!.Sides[0].Base.Centre;
        var place = Enumerable.Range(0, 400).Select(i => home + (10 + i / 20) * Formations.Direction(i * 0.7f)).First(p => simulation.CanBuild(0, StructureKind.AidStation, p));
        simulation.Submit(0, new BuildCommand([], StructureKind.AidStation, place, false));
        simulation.Step();
        var station = simulation.World.Operation.Structures.Single(s => s.Kind == StructureKind.AidStation);
        station.Built = 1;
        simulation.Step();
        return (simulation, station);
    }

    internal static Soldier Down(Simulation simulation, Squad squad, Wound wound, Vector2 place)
    {
        var man = squad.Members[^1];
        man.Position = place;
        simulation.World.Combat.Strike(man, wound);
        return man;
    }

    private static Command HelpHim(Squad squad, Soldier man) => new ActCommand([squad.Id], Deed.Recover, man.Position);

    [Fact]
    public void A_light_wound_is_bandaged_without_a_medic_and_then_no_longer_hinders()
    {
        var simulation = Field(out var squad);
        var man = Down(simulation, squad, Wound.Light, squad.Members[^1].Position);
        var worse = man.Condition.Dispersion;
        Until(simulation, 60, () => man.Condition.IsTended, "the light wound is bandaged");
        Assert.Equal(Wound.Light, man.Condition.Wound);
        Assert.False(man.Condition.NeedsCare);
        Assert.True(man.Condition.Dispersion < worse);
    }

    [Fact]
    public void Nobody_is_pulled_into_a_wall_when_he_is_brought_behind_the_corner_of_a_house()
    {
        var map = new GameMap(60, 60);
        for (var z = 20; z < 30; z++)
            for (var x = 20; x < 30; x++) map.Set(x, z, Terrain.Building, 6);
        var simulation = new Simulation(map, 1);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(10, 10), 0);
        var man = Down(simulation, squad, Wound.Critical, new(19.6f, 20.4f));
        var helper = squad.Members[0];
        helper.Position = new(20f, 19.7f);

        var rescue = new RescueAction(simulation.World, man, new(20.9f, 19.7f), RescueKind.Bandage);
        rescue.Start(helper);
        var status = ActionStatus.Running;
        for (var i = 0; i < 60 * Simulation.TicksPerSecond && status == ActionStatus.Running; i++)
        {
            status = rescue.Step(helper);
            Assert.True(map.IsPassable(man.Position), $"He lies in the wall at {man.Position}.");
        }
        Assert.Equal(ActionStatus.Done, status);
    }

    [Fact]
    public void A_man_on_his_own_bandages_his_light_wound_himself()
    {
        var simulation = Field(out var squad);
        foreach (var other in squad.Members.Skip(1)) simulation.World.Combat.Strike(other, Wound.Dead);
        simulation.World.Combat.Strike(squad.Members[0], Wound.Light);
        Until(simulation, 90, () => squad.Members[0].Condition.IsTended, "he bandages himself");
    }

    [Fact]
    public void Comrades_only_stop_the_bleeding_of_a_severe_wound_and_a_medic_gets_him_up_again_on_the_spot()
    {
        var simulation = Field(out var squad);
        var man = Down(simulation, squad, Wound.Severe, squad.Members[^1].Position);
        Run(simulation, 90);
        Assert.Equal(Wound.Severe, man.Condition.Wound);
        Assert.False(man.Condition.IsBleeding);
        Assert.True(man.Condition.NeedsCare);

        var place = man.Position;
        simulation.AddSquad(0, SquadType.Medic, new(20, 40), 0);
        Until(simulation, 90, () => !man.Condition.NeedsCare, "the medic treats him");
        Assert.True(Vector2.Distance(place, man.Position) < 2, "He was treated where he lay.");
        Assert.Equal(Wound.Light, man.Condition.Wound);
        simulation.Submit(0, new MoveCommand([squad.Id], new Order(new(80, 30))));
        Run(simulation, 60);
        Assert.True(Vector2.Distance(man.Position, new(80, 30)) < 20, "He walks with his squad again.");
    }

    [Fact]
    public void Medics_who_are_called_come_for_a_severely_wounded_man_who_no_longer_bleeds()
    {
        var simulation = Field(out var squad);
        simulation.AddSquad(0, SquadType.Medic, new(105, 30), 0);
        var man = Down(simulation, squad, Wound.Severe, squad.Members[^1].Position);
        man.Condition.StopBleeding();
        Until(simulation, 150, () => !man.Condition.NeedsCare, "medics from 75 m away treat him");
    }

    [Fact]
    public void Without_an_aid_station_even_medics_can_only_keep_a_critically_wounded_man_alive()
    {
        var simulation = Field(out var squad);
        simulation.AddSquad(0, SquadType.Medic, new(20, 40), 0);
        var man = Down(simulation, squad, Wound.Critical, new(40, 30));
        Run(simulation, 200);
        Assert.Equal(Wound.Critical, man.Condition.Wound);
        Assert.False(man.Condition.IsBleeding);
    }

    [Fact]
    public void Medics_carry_him_to_the_tent_on_their_own_and_he_returns_to_his_squad()
    {
        var (simulation, station) = WithStation();
        var squad = simulation.Squads.First(s => s is { Player: 0, Type: SquadType.Rifle });
        var medics = simulation.AddSquad(0, SquadType.Medic, station.Outside(new(150, 60), 4), 0);
        simulation.Submit(0, new MoveCommand([squad.Id], new Order(new(130, 60))));
        Run(simulation, 60);
        var man = Down(simulation, squad, Wound.Critical, squad.Members[^1].Position);

        var most = 0f;
        var seconds = Until(simulation, 300, () =>
        {
            foreach (var stretcher in simulation.TakeSnapshot(0).Operation!.Stretchers.Where(s => s.IsCarried))
            {
                Assert.Equal(man.Id, stretcher.PatientId);
                most = MathF.Max(most, Vector2.Distance(medics.Members[0].Position, medics.Members[1].Position));
            }
            return man.Condition.IsConscious;
        }, "he is treated at the tent");
        Assert.InRange(most, 1.5f, 4);
        Assert.True(station.DistanceTo(man.Position) < 6);
        Until(simulation, 200, () => !man.IsAway, "he is back");
        Assert.True(Vector2.Distance(man.Position, squad.Centre) < 20, $"Back at his squad, after {seconds} s.");
        Assert.Contains(man, squad.Fit);
        Assert.All(simulation.TakeSnapshot(0).Operation!.Stretchers, s => Assert.Equal(-1, s.PatientId));
    }

    [Fact]
    public void Riflemen_fetch_a_stretcher_when_the_player_wants_it_and_two_with_a_stretcher_are_faster_than_one_without()
    {
        float Carry(bool hasStretchers)
        {
            var (simulation, station) = WithStation();
            var squad = simulation.Squads.First(s => s is { Player: 0, Type: SquadType.Rifle });
            simulation.Submit(0, new MoveCommand([squad.Id], new Order(station.Centre + new Vector2(60, 0))));
            Run(simulation, 60);
            var man = Down(simulation, squad, Wound.Critical, squad.Members[^1].Position);
            simulation.Submit(0, HelpHim(squad, man));
            var isUsed = false;
            var seconds = Until(simulation, 400, () =>
            {
                if (!hasStretchers) simulation.World.Operation!.Medical.Stretchers.Clear();
                isUsed |= simulation.World.Operation!.Medical.Stretchers.Any(s => s.IsCarried);
                return station.DistanceTo(man.Position) <= Balance.Default.Medical.TentRange && man.Rescuer is null;
            }, "he is at the tent");
            Assert.Equal(hasStretchers, isUsed);
            Until(simulation, 120, () => man.Condition.IsConscious, "he is treated");
            if (!hasStretchers) return seconds;
            // Afterwards both bearers go back, and the stretcher stands ready again.
            Run(simulation, 60);
            Assert.True(squad.Fit.All(m => Vector2.Distance(m.Position, squad.Centre) < 25), "Everybody is back.");
            Assert.Equal(Balance.Default.Medical.StretchersPerStation, simulation.World.Operation!.Medical.Stretchers.Count(s => s.Home == station));
            return seconds;
        }

        float with = Carry(true), without = Carry(false);
        Assert.True(with < without * 0.85f, $"{with} s with a stretcher, {without} s without.");
    }

    [Fact]
    public void Left_alone_the_riflemen_only_keep_him_alive()
    {
        var (simulation, _) = WithStation();
        var squad = simulation.Squads.First(s => s is { Player: 0, Type: SquadType.Rifle });
        var man = Down(simulation, squad, Wound.Critical, squad.Centre + new Vector2(20, 0));
        Run(simulation, 120);
        Assert.False(man.Condition.IsBleeding);
        Assert.False(man.Condition.IsConscious);
    }

    [Fact]
    public void A_new_order_for_the_bearers_leaves_the_stretcher_there_and_it_is_used_again()
    {
        var (simulation, station) = WithStation();
        var squad = simulation.Squads.First(s => s is { Player: 0, Type: SquadType.Rifle });
        simulation.Submit(0, new MoveCommand([squad.Id], new Order(station.Centre + new Vector2(70, 0))));
        Run(simulation, 60);
        var man = Down(simulation, squad, Wound.Critical, squad.Members[^1].Position);
        simulation.Submit(0, HelpHim(squad, man));
        Until(simulation, 200, () => simulation.World.Operation!.Medical.Stretchers.Any(s => s.IsCarried), "he is being carried");
        Run(simulation, 3);

        simulation.Submit(0, new MoveCommand([squad.Id], new Order(squad.Centre + new Vector2(10, 0))));
        Run(simulation, 20);
        var state = Assert.Single(simulation.TakeSnapshot(0).Operation!.Stretchers);
        Assert.False(state.IsCarried);
        Assert.Equal(man.Id, state.PatientId);
        var place = man.Position;
        Run(simulation, 5);
        Assert.Equal(place, man.Position);

        simulation.Submit(0, HelpHim(squad, man));
        Until(simulation, 200, () => man.Condition.IsConscious, "he is treated after all");
    }

    [Fact]
    public void The_last_man_of_a_squad_leads_it_again_once_he_is_treated()
    {
        var (simulation, station) = WithStation();
        var squad = simulation.Squads.First(s => s is { Player: 0, Type: SquadType.Rifle });
        foreach (var other in squad.Members.Skip(1)) simulation.World.Combat.Strike(other, Wound.Dead);
        squad.Members[0].Position = station.Outside(squad.Members[0].Position, 2);
        simulation.World.Combat.Strike(squad.Members[0], Wound.Critical);
        simulation.Step();
        Assert.Null(squad.Leader);
        Until(simulation, 120, () => squad.Leader == squad.Members[0], "he leads");
        simulation.Submit(0, new MoveCommand([squad.Id], new Order(new(120, 60), Approach: Approach.Fast)));
        Until(simulation, 120, () => Vector2.Distance(squad.Members[0].Position, new(120, 60)) < 5, "he follows an order");
    }

    [Theory]
    [InlineData(Wound.Severe, true, false, false, Help.Treat)]
    [InlineData(Wound.Severe, false, false, false, Help.Rescue)]
    [InlineData(Wound.Severe, false, true, false, Help.None)]
    [InlineData(Wound.Severe, false, true, true, Help.Bring)]
    [InlineData(Wound.Critical, true, false, true, Help.Rescue)]
    [InlineData(Wound.Critical, true, true, false, Help.None)]
    [InlineData(Wound.Critical, true, true, true, Help.Bring)]
    [InlineData(Wound.Light, true, false, true, Help.None)]
    public void The_player_is_told_what_a_squad_would_do_for_a_wounded_man(Wound wound, bool byMedics, bool isStable, bool hasStation, Help expected)
    {
        var (simulation, station) = WithStation();
        var squad = simulation.Squads.First(s => s is { Player: 0, Type: SquadType.Rifle });
        var man = Down(simulation, squad, wound, new(150, 60));
        if (isStable) man.Condition.StopBleeding();
        if (!hasStation) station.Built = 0.5f;
        var snapshot = simulation.TakeSnapshot(0);
        Assert.Equal(expected, TargetOrders.HelpFor(snapshot.Soldiers.Single(s => s.Id == man.Id), snapshot, byMedics));
    }
}
