using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>A hand grenade from the open up through a window of the upper floor: only from close by, and not every time.</summary>
public class UpperWindowGrenadeTests
{
    private static readonly GrenadeValues Rules = Balance.Default.Grenades;

    /// <summary>
    /// A house with two floors, an enemy at one of its upper windows, and a rifleman of the other
    /// side in the open in front of that window.
    /// </summary>
    private static (Simulation Simulation, Soldier Thrower, Soldier Enemy, Building House, Vector2 Window, Vector2 Outward) InFront(float metres, uint seed = 2)
    {
        var map = new GameMap(200, 80);
        var house = Houses.Plan(60, 30, 9, 8, 6, -1, 0);
        map.AddBuilding(house);
        var simulation = new Simulation(map, seed);
        var opening = house.Openings.First(o => o is { Storey: 1, Kind: OpeningKind.Window } && house.UpstairsAt(o.X, o.Z) == Terrain.Window && house.Outward(o.X, o.Z) == (-1, 0));
        var window = new Vector2(opening.X + 0.5f, opening.Z + 0.5f);
        var outward = new Vector2(-1, 0);
        var enemy = simulation.AddSquad(1, SquadType.Rifle, new(150, 60), 0).Members[0];
        (enemy.Position, enemy.Storey) = (window, 1);
        var thrower = simulation.AddSquad(0, SquadType.Rifle, new(20, 70), 0).Members[0];
        thrower.Position = window + outward * metres;
        return (simulation, thrower, enemy, house, window, outward);
    }

    private static bool IsUpstairs(Simulation simulation, GrenadeEvent thrown) =>
        thrown.To.Y - simulation.Map.HeightAt(new Vector2(thrown.To.X, thrown.To.Z)) > 1.5f;

    [Fact]
    public void From_the_open_it_goes_up_through_a_window_only_from_close_by_and_from_its_side()
    {
        var (simulation, thrower, _, house, window, outward) = InFront(9);
        var grenades = simulation.World.Grenades;

        Assert.True(grenades.CanReach(thrower, window, 1));
        // A step into the room behind the window is still the same throw.
        Assert.True(grenades.CanReach(thrower, window - outward * 1.5f, 1));

        thrower.Position = window + outward * (Rules.WindowRange + 3);
        Assert.False(grenades.CanReach(thrower, window, 1), "Nobody lobs it that far up.");
        // From behind the house there is no window to that place.
        thrower.Position = new Vector2(house.X + house.Width + 8, window.Y);
        Assert.False(grenades.CanReach(thrower, window, 1));
        // And not through the ceiling to a place away from every window.
        thrower.Position = window + outward * 9;
        var middle = new Vector2(house.X + house.Width / 2 + 0.5f, house.Z + house.Depth / 2 + 0.5f);
        if (house.Openings.All(o => o.Storey != 1 || Vector2.Distance(new(o.X + 0.5f, o.Z + 0.5f), middle) > 3.5f))
            Assert.False(grenades.CanReach(thrower, middle, 1));
    }

    [Fact]
    public void Not_every_throw_goes_in_and_what_misses_comes_down_in_front_of_the_house()
    {
        var (simulation, thrower, _, house, window, outward) = InFront(9);
        const int throws = 400;
        for (var i = 0; i < throws; i++) simulation.World.Grenades.Throw(thrower, window, 1);

        var thrown = simulation.World.Events.OfType<GrenadeEvent>().ToList();
        Assert.Equal(throws, thrown.Count);
        var inside = thrown.Count(one => IsUpstairs(simulation, one));
        // From nine metres about three of five go in.
        Assert.InRange(inside, throws * 0.45, throws * 0.75);
        foreach (var missed in thrown.Where(one => !IsUpstairs(simulation, one)))
        {
            var place = new Vector2(missed.To.X, missed.To.Z);
            Assert.Null(simulation.Map.HouseAt(place));
            Assert.InRange(Vector2.Dot(place - window, outward), 0.5f, 4.5f);
            Assert.True(Vector2.Distance(place, thrower.Position) > 3, "It came down at his feet.");
        }
        foreach (var hit in thrown.Where(one => IsUpstairs(simulation, one)))
            Assert.Same(house, simulation.Map.HouseAt(new Vector2(hit.To.X, hit.To.Z)));
    }

    [Fact]
    public void The_nearer_he_stands_the_surer_it_goes_in()
    {
        int Inside(float metres)
        {
            var (simulation, thrower, _, _, window, _) = InFront(metres);
            for (var i = 0; i < 400; i++) simulation.World.Grenades.Throw(thrower, window, 1);
            return simulation.World.Events.OfType<GrenadeEvent>().Count(one => IsUpstairs(simulation, one));
        }

        var (near, far) = (Inside(5), Inside(Rules.WindowRange - 0.5f));
        Assert.InRange(near, 400 * (Rules.WindowChanceNear - 0.08f), 400 * (Rules.WindowChanceNear + 0.08f));
        Assert.InRange(far, 400 * (Rules.WindowChanceFar - 0.08f), 400 * (Rules.WindowChanceFar + 0.1f));
    }

    [Fact]
    public void Inside_it_gets_the_man_at_the_window_and_nobody_in_front_of_the_house()
    {
        var (simulation, thrower, enemy, _, window, _) = InFront(9);
        var grenades = simulation.World.Grenades;
        for (var i = 0; i < 50 && !simulation.World.Events.OfType<GrenadeEvent>().Any(one => IsUpstairs(simulation, one)); i++) grenades.Throw(thrower, window, 1);
        var landed = simulation.World.Events.OfType<GrenadeEvent>().First(one => IsUpstairs(simulation, one));
        var place = new Vector2(landed.To.X, landed.To.Z);
        Assert.True(Vector2.Distance(place, window) < 1.6f, "It did not land behind the window.");

        for (var i = 0; i < 10; i++) grenades.Burst(place, Explosive.HandGrenade, 0, storey: 1);

        Assert.True(enemy.Condition.Wound > Wound.None, "The man at the window was not hit.");
        Assert.Equal(Wound.None, thrower.Condition.Wound);
    }

    [Fact]
    public void Of_his_own_accord_nobody_throws_with_comrades_where_a_miss_comes_down_or_from_right_below()
    {
        var (simulation, thrower, _, _, window, outward) = InFront(9);
        var grenades = simulation.World.Grenades;
        var comrade = thrower.Squad.Members[1];
        Assert.False(grenades.EndangersOwnMen(thrower, window, 1), "Alone in front of the house he may throw.");

        // A comrade on his way to the wall.
        comrade.Position = window + outward * 5;
        Assert.True(grenades.EndangersOwnMen(thrower, window, 1));
        comrade.Position = new(20, 70);

        // He himself right below the window: what misses lands on him.
        thrower.Position = window + outward * 4;
        Assert.True(grenades.CanReach(thrower, window, 1));
        Assert.True(grenades.EndangersOwnMen(thrower, window, 1));
    }

    [Fact]
    public void Ordered_at_an_enemy_seen_upstairs_the_grenade_goes_to_the_upper_floor()
    {
        var (simulation, _, enemy, house, window, outward) = InFront(9);
        // The squad comes to stand in front of the house, and the man at the window stays where he is.
        var squad = simulation.Squads.First(one => one.Player == 0);
        foreach (var (man, index) in squad.Members.Select((man, index) => (man, index)))
            man.Position = man.Destination = window + outward * 11 + new Vector2(0, (index - 4) * 2f);
        simulation.Submit(0, new MoveCommand([squad.Id], new Order(window + outward * 11, 0, Freedom: Freedom.Tight, FireRule: FireRule.Hold)));
        simulation.Submit(1, new ConductCommand([enemy.Squad.Id], Freedom: Freedom.Tight, FireRule: FireRule.Hold));
        for (var i = 0; i < 20 * Simulation.TicksPerSecond && !squad.Fit.Any(man => man.Knowledge.Contacts.Any(contact => contact.Storey > 0)); i++)
        {
            (enemy.Position, enemy.Storey) = (window, 1);
            simulation.Step();
        }
        Assert.Contains(squad.Fit, man => man.Knowledge.Contacts.Any(contact => contact.Storey > 0 && Vector2.Distance(contact.Position, window) < 3));

        simulation.Submit(0, new ActCommand([squad.Id], Deed.Grenade, window));
        GrenadeEvent? thrown = null;
        for (var i = 0; i < 8 * Simulation.TicksPerSecond && thrown is null; i++)
        {
            (enemy.Position, enemy.Storey) = (window, 1);
            simulation.Step();
            thrown = simulation.TakeSnapshot(0).Events.OfType<GrenadeEvent>().FirstOrDefault();
        }

        Assert.True(thrown is not null, "Nobody threw: " + simulation.TakeSnapshot(0).Squads.First(one => one.Id == squad.Id).Trouble);
        var place = new Vector2(thrown.To.X, thrown.To.Z);
        // Up through the window, or against the wall and down in front of it. Never into the ground floor.
        Assert.True(IsUpstairs(simulation, thrown) ? simulation.Map.HouseAt(place) == house : simulation.Map.HouseAt(place) is null);
    }
}
