using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>
/// An anti-tank squad that holds a place and hears of armour it has no line to: its gunner goes to a place
/// nearby with a line and with cover, fires, and comes back. The scene: the squad behind a long building,
/// the vehicle 110 m beyond it, and riflemen further off who see the vehicle and tell of it by radio.
/// </summary>
public class HuntTests
{
    private const int Runs = 12;
    private const string AtIt = "Geht in Stellung gegen ein Panzerfahrzeug";
    private static readonly Vector2 Place = new(45, 80);

    private sealed record Outcome(int Rockets, bool IsVehicleGone, float FarthestGunner, bool OthersSteppedOut, float GunnerAtTheEnd, bool WasAtIt, int Down,
        bool KnewOnTheWay = false, bool WasAtItOnTheWay = false, float FirstHarm = 0);

    /// <param name="bow">Where the bow of the vehicle points: π towards the squad, π/2 across.</param>
    /// <param name="goal">Where the squad is sent, instead of being told to hold the place it stands at.</param>
    private static Outcome Play(uint seed, SquadType vehicle = SquadType.Carrier, float bow = MathF.PI, Freedom freedom = Freedom.Normal,
        bool vehicleFires = false, Vector2? goal = null, float seconds = 150)
    {
        var map = new GameMap(260, 160);
        for (var x = 60; x < 64; x++)
            for (var z = 30; z < (goal is null ? 110 : 158); z++) map.Set(x, z, Terrain.Building);
        for (var z = 112; z < 125; z++) map.Set(70, z, Terrain.LowWall);
        var simulation = new Simulation(map, seed);
        var squad = simulation.AddSquad(0, SquadType.AntiTank, Place, 0);
        var enemy = simulation.AddSquad(1, vehicle, new(170, 80), bow);
        var scouts = simulation.AddSquad(0, SquadType.Rifle, new(45, 10), 0);
        simulation.Submit(0, new ConductCommand([scouts.Id], FireRule: FireRule.Hold));
        if (!vehicleFires) simulation.Submit(1, new ConductCommand([enemy.Id], FireRule: FireRule.Hold));
        if (goal is not null)
        {
            // Told to stay until the vehicle is known, so that the news does not come too late for the way.
            simulation.Submit(0, new MoveCommand([squad.Id], new Order(Place, Freedom: Freedom.Tight)));
            for (var tick = 0; tick < 20 * Simulation.TicksPerSecond && !squad.Leader!.Knowledge.Contacts.Any(contact => contact.IsArmoured); tick++) simulation.Step();
        }
        simulation.Submit(0, new MoveCommand([squad.Id], new Order(goal ?? Place, Freedom: freedom)));
        simulation.Step();

        var gunner = squad.Members.Single(man => man.Gear is not null);
        var others = squad.Members.Where(man => man != gunner).ToList();
        var rockets = 0;
        float farthestGunner = 0, firstHarm = 0;
        var othersSteppedOut = false;
        bool wasAtIt = false, knewOnTheWay = false, wasAtItOnTheWay = false;
        for (var tick = 0; tick < seconds * Simulation.TicksPerSecond; tick++)
        {
            simulation.Step();
            foreach (var rocket in simulation.Events.OfType<RocketEvent>())
            {
                if (rockets++ == 0 && enemy.Vehicle is { } armour) firstHarm = simulation.World.Vehicles.Harm(armour, new(rocket.From.X, rocket.From.Z), Explosive.Rocket);
            }
            wasAtIt |= squad.Tactics.Report == AtIt;
            if (goal is { } there && Vector2.Distance(squad.Centre, there) > 35)
            {
                knewOnTheWay |= squad.Leader!.Knowledge.Contacts.Any(contact => contact.IsArmoured);
                wasAtItOnTheWay |= squad.Tactics.Report == AtIt;
            }
            farthestGunner = MathF.Max(farthestGunner, Vector2.Distance(gunner.Position, Place));
            othersSteppedOut |= others.Exists(man => man.Position.X >= 60 || man.Position.Y is <= 30 or >= 110);
        }
        return new Outcome(rockets, enemy.Vehicle is null or { IsWreck: true }, farthestGunner, othersSteppedOut,
            Vector2.Distance(gunner.Position, Place), wasAtIt, squad.Members.Count(man => !man.Condition.IsConscious), knewOnTheWay, wasAtItOnTheWay, firstHarm);
    }

    private static List<Outcome> All(Func<uint, Outcome> play) => [.. Enumerable.Range(1, Runs).Select(seed => play((uint)seed))];

    [Fact]
    public void The_gunner_goes_round_the_corner_alone_fires_and_comes_back()
    {
        var outcomes = All(seed => Play(seed));
        Assert.True(outcomes.Count(outcome => outcome.IsVehicleGone) >= Runs - 2, $"{outcomes.Count(outcome => outcome.IsVehicleGone)} of {Runs} carriers gone");
        Assert.All(outcomes, outcome =>
        {
            Assert.True(outcome.WasAtIt);
            // His way is the squad's freedom at the most, and the others wait for him behind the building.
            Assert.InRange(outcome.FarthestGunner, 20, 90);
            Assert.False(outcome.OthersSteppedOut);
            Assert.True(outcome.GunnerAtTheEnd < 20, $"the gunner ended {outcome.GunnerAtTheEnd:0} m from his place");
        });
    }

    [Fact]
    public void Ordered_to_do_exactly_as_told_nobody_goes()
    {
        Assert.All(All(seed => Play(seed, freedom: Freedom.Tight)), outcome =>
        {
            Assert.False(outcome.WasAtIt);
            Assert.Equal(0, outcome.Rockets);
            Assert.True(outcome.FarthestGunner < 8, $"the gunner went {outcome.FarthestGunner:0} m");
        });
    }

    [Fact]
    public void He_does_not_step_out_in_front_of_the_bow_of_a_tank_but_takes_its_side()
    {
        // A rocket does less than a third of the harm at the front of a tank and more than half of it at the side.
        // Hit once, the tank turns its bow to him, so only the first shot says where he meant to fire from.
        Assert.All(All(seed => Play(seed, SquadType.Tank)), outcome => Assert.True(outcome.Rockets == 0 || outcome.FirstHarm > 0.5f, "the first rocket at the bow"));
        var atTheSide = All(seed => Play(seed, SquadType.Tank, bow: MathF.PI / 2));
        Assert.True(atTheSide.Sum(outcome => outcome.Rockets) >= Runs, $"{atTheSide.Sum(outcome => outcome.Rockets)} rockets at the side of {Runs} tanks");
    }

    [Fact]
    public void Against_a_carrier_that_fires_it_costs_few_men()
    {
        var outcomes = All(seed => Play(seed, vehicleFires: true));
        var (gone, down) = (outcomes.Count(outcome => outcome.IsVehicleGone), outcomes.Sum(outcome => outcome.Down));
        Assert.True(gone >= Runs * 2 / 3, $"{gone} of {Runs} carriers gone");
        Assert.True(down <= Runs, $"{down} men down in {Runs} hunts");
    }

    /// <summary>The way leads round the building to the vehicle. Before, the gunner only ever looked for a place once he had arrived.</summary>
    [Fact]
    public void On_the_attack_he_takes_a_place_against_the_armour_ahead()
    {
        var outcomes = All(seed => Play(seed, goal: new(160, 80), seconds: 120));
        Assert.True(outcomes.Count(outcome => outcome.WasAtItOnTheWay) >= Runs - 2, $"{outcomes.Count(outcome => outcome.WasAtItOnTheWay)} of {Runs} took a place on the way");
        Assert.True(outcomes.Count(outcome => outcome.IsVehicleGone) >= Runs / 2, $"{outcomes.Count(outcome => outcome.IsVehicleGone)} of {Runs} carriers gone");
    }

    [Fact]
    public void A_squad_on_its_way_past_armour_goes_on()
    {
        // 70 m along the back of the building, with the vehicle known from the first step.
        Assert.All(All(seed => Play(seed, goal: new(45, 150), seconds: 40)), outcome =>
        {
            Assert.True(outcome.KnewOnTheWay);
            Assert.False(outcome.WasAtItOnTheWay);
        });
    }
}
