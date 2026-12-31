using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>Drones: what they see and hit, and what roofs, trees, bullets and jammers do against them.</summary>
public class DroneTests
{
    private const int Runs = 40;
    private static readonly DroneRules Rules = Balance.Default.Drones;

    private static void Run(Simulation simulation, float seconds, Action? afterEachStep = null)
    {
        for (var i = 0; i < seconds * Simulation.TicksPerSecond; i++)
        {
            simulation.Step();
            afterEachStep?.Invoke();
        }
    }

    /// <summary>A wall across the map that nobody on the ground sees over.</summary>
    private static GameMap Divided()
    {
        var map = new GameMap(240, 80);
        for (var x = 90; x < 94; x++)
            for (var z = 0; z < 80; z++) map.Set(x, z, Terrain.Building);
        return map;
    }

    private static Squad Team(Simulation simulation, int player, Vector2 place, Freedom freedom = Freedom.Tight)
    {
        var squad = simulation.AddSquad(player, SquadType.Drone, place, player == 0 ? 0 : MathF.PI);
        simulation.Submit(player, new ConductCommand([squad.Id], Freedom: freedom));
        return squad;
    }

    private static void Quiet(Simulation simulation, Squad squad) =>
        simulation.Submit(squad.Player, new ConductCommand([squad.Id], Freedom: Freedom.Tight, FireRule: FireRule.Hold));

    private static bool Sees(Simulation simulation, Squad enemy) => simulation.TakeSnapshot(0).Soldiers.Any(man => man.SquadId == enemy.Id);

    [Fact]
    public void A_scout_drone_shows_what_stands_behind_a_wall_and_comes_home_with_an_empty_battery()
    {
        var simulation = new Simulation(Divided(), 1);
        var team = Team(simulation, 0, new(40, 40));
        var enemy = simulation.AddSquad(1, SquadType.Rifle, new(150, 40), MathF.PI);
        Quiet(simulation, enemy);
        Run(simulation, 5);
        Assert.False(Sees(simulation, enemy));
        Assert.Empty(simulation.TakeSnapshot(0).Air.Drones);

        simulation.Submit(0, new ActCommand([team.Id], Deed.Scout, new(150, 40)));
        Run(simulation, 40);
        Assert.True(Sees(simulation, enemy));
        var drone = Assert.Single(simulation.TakeSnapshot(0).Air.Drones);
        Assert.Equal(DronePhase.OnStation, drone.Phase);
        Assert.InRange(drone.Position.Y, 40, 50);
        // The leader knows from his pilot where they are.
        Assert.Contains(team.Leader!.Knowledge.Contacts, contact => contact.Uncertainty < 5);

        var isHome = false;
        Run(simulation, Rules.Kinds[DroneKind.Scout].FlightSeconds, () => isHome |= simulation.TakeSnapshot(0).Air.Teams[0].Scouts == 2);
        Assert.True(isHome);
    }

    [Fact]
    public void In_a_sandstorm_drones_come_home_and_stay_there()
    {
        var simulation = new Simulation(new GameMap(200, 80) { Scenery = Scenery.Desert }, 1);
        var team = Team(simulation, 0, new(40, 40));
        simulation.Submit(0, new ActCommand([team.Id], Deed.Scout, new(150, 40)));
        Run(simulation, 30);
        Assert.Single(simulation.TakeSnapshot(0).Air.Drones);
        simulation.Map.Weather = new(Weather.Sandstorm);
        Run(simulation, 40);
        Assert.Empty(simulation.TakeSnapshot(0).Air.Drones);
        Assert.Equal("Im Sandsturm kann keine Drohne fliegen", simulation.TakeSnapshot(0).Squads.Single(squad => squad.Id == team.Id).Trouble);

        simulation.Map.Weather = new(Weather.Clear);
        Run(simulation, 60);
        Assert.Single(simulation.TakeSnapshot(0).Air.Drones);
    }

    [Fact]
    public void An_enemy_who_sees_the_pilot_sees_him_steer()
    {
        var simulation = new Simulation(new GameMap(160, 80), 1);
        var team = Team(simulation, 0, new(40, 40));
        var watchers = simulation.AddSquad(1, SquadType.Rifle, new(90, 40), MathF.PI);
        Quiet(simulation, team);
        Quiet(simulation, watchers);
        simulation.Submit(0, new ActCommand([team.Id], Deed.Scout, new(40, 70)));
        var seenFlying = 0;
        Run(simulation, 20, () => seenFlying += simulation.TakeSnapshot(1).Soldiers.Count(man => man is { Player: 0, Details: null, Gesture: Gesture.Flying }));
        Assert.True(seenFlying > 0);
    }

    [Theory]
    [InlineData(Terrain.Grass, true)]
    [InlineData(Terrain.Tree, false)]
    public void Trees_hide_men_from_above(Terrain around, bool isSeen)
    {
        var map = Divided();
        // Men stand in the lanes between the trunks.
        for (var x = 130; x < 170; x++)
            for (var z = 20; z < 60; z++)
                if (x % 2 == 0 && around == Terrain.Tree) map.Set(x, z, around);
        var simulation = new Simulation(map, 1);
        var team = Team(simulation, 0, new(40, 40));
        var enemy = simulation.AddSquad(1, SquadType.Rifle, new(150, 40), MathF.PI);
        Quiet(simulation, enemy);
        simulation.Submit(0, new ActCommand([team.Id], Deed.Scout, new(150, 40)));
        var hasSeen = false;
        Run(simulation, 60, () => hasSeen |= Sees(simulation, enemy));
        Assert.Equal(isSeen, hasSeen);
    }

    [Fact]
    public void Under_a_roof_nobody_is_seen_from_above()
    {
        var map = Divided();
        map.AddBuilding(Houses.Plan(145, 34, 10, 10, 4, 0, 1));
        var simulation = new Simulation(map, 1);
        var team = Team(simulation, 0, new(40, 40));
        var enemy = simulation.AddSquad(1, SquadType.Medic, new(150, 39), MathF.PI);
        Quiet(simulation, enemy);
        Assert.All(enemy.Members, man => Assert.NotNull(map.HouseAt(man.Position)));
        simulation.Submit(0, new ActCommand([team.Id], Deed.Scout, new(150, 40)));
        Run(simulation, 60, () => Assert.False(Sees(simulation, enemy)));
        Assert.Single(simulation.TakeSnapshot(0).Air.Drones);
    }

    /// <summary>Six strike drones on ordered targets among eight men. Returns drones sent and men hit.</summary>
    private static (int Sent, int Hit) Strikes(uint seed, GameMap map, bool mayFire, bool hasJammer = false)
    {
        var simulation = new Simulation(map, seed);
        var team = Team(simulation, 0, new(40, 40));
        var enemy = simulation.AddSquad(1, SquadType.Rifle, new(150, 40), MathF.PI);
        simulation.Submit(1, new ConductCommand([enemy.Id], Freedom: Freedom.Tight));
        if (!mayFire) foreach (var man in enemy.Members) while (man.Weapon.SpareMagazines + man.Weapon.Rounds > 0) Empty(man.Weapon);
        if (hasJammer) simulation.AddSquad(1, SquadType.Jammer, new(158, 40), MathF.PI);
        for (var i = 0; i < 25; i++)
        {
            if (enemy.Fit.FirstOrDefault() is { } target) simulation.Submit(0, new ActCommand([team.Id], Deed.DroneStrike, target.Position));
            Run(simulation, 8);
        }
        var left = simulation.TakeSnapshot(0).Air.Teams.Single(state => state.SquadId == team.Id).Strikes;
        return (Rules.Kinds[DroneKind.Strike].Stock - left, enemy.Members.Count(man => man.Condition.Wound > Wound.None));
    }

    private static void Empty(Weapon weapon)
    {
        while (weapon.Rounds > 0) weapon.Spend();
        weapon.SpareMagazines = 0;
    }

    private static (float Sent, float Hit) Average(Func<GameMap> map, bool mayFire, bool hasJammer = false)
    {
        var results = new (int Sent, int Hit)[Runs];
        Parallel.For(0, Runs, i => results[i] = Strikes((uint)i + 1, map(), mayFire, hasJammer));
        return ((float)results.Average(r => r.Sent), (float)results.Average(r => r.Hit));
    }

    [Fact]
    public void Strike_drones_hurt_men_in_the_open_and_a_jammer_keeps_them_off()
    {
        var open = Average(Divided, mayFire: true);
        var jammed = Average(Divided, mayFire: true, hasJammer: true);
        var text = $"open {open}, jammed {jammed}";
        Assert.True(open.Hit is > 1.5f and < 6, text);
        Assert.True(jammed.Hit < open.Hit * 0.35f, text);
    }

    [Fact]
    public void A_squad_on_the_alert_brings_down_some_strike_drones_but_not_most()
    {
        const int flights = 100;
        var down = 0;
        Parallel.For(0, flights, i =>
        {
            var simulation = new Simulation(Divided(), (uint)i + 1);
            var team = Team(simulation, 0, new(40, 40));
            simulation.AddSquad(1, SquadType.Rifle, new(150, 40), MathF.PI);
            simulation.Submit(0, new ActCommand([team.Id], Deed.DroneStrike, new(150, 40)));
            for (var tick = 0; tick < 400; tick++)
            {
                simulation.Step();
                if (simulation.Events.OfType<CallEvent>().Any(call => call.Text == "Drohne ist unten!")) Interlocked.Increment(ref down);
            }
        });
        Assert.InRange(down, flights * 0.25f, flights * 0.6f);
    }

    [Fact]
    public void Right_click_on_an_enemy_sends_a_drone_and_the_riflemen_on_foot()
    {
        var simulation = new Simulation(Divided(), 1);
        var team = Team(simulation, 0, new(40, 40));
        var rifles = simulation.AddSquad(0, SquadType.Rifle, new(40, 60), 0);
        var commands = TargetOrders.For(simulation.Map, simulation.TakeSnapshot(0), 0, [team.Id, rifles.Id], new OrderTarget(TargetKind.Enemy, new(150, 40)), new Order(default));
        Assert.Equal([rifles.Id], Assert.Single(commands.OfType<AttackCommand>()).SquadIds);
        var strike = Assert.Single(commands.OfType<ActCommand>());
        Assert.Equal(Deed.DroneStrike, strike.Deed);
        Assert.Equal([team.Id], strike.SquadIds);
    }

    [Fact]
    public void Computer_players_send_drones_and_answer_them_with_jammers()
    {
        int strikes = 0, matchesWithJammer = 0;
        Parallel.For(1, 9, seed =>
        {
            var simulation = new Simulation(VillageMatch.CreateMap(), (uint)seed);
            simulation.BeginOperation();
            IBot[] bots = [new OperationBot(0, simulation.Map), new OperationBot(1, simulation.Map)];
            var sent = new HashSet<int>();
            var isJammed = false;
            for (var tick = 0; tick < 1200 * Simulation.TicksPerSecond && simulation.World.Operation!.Winner < 0; tick++)
            {
                foreach (var bot in bots)
                    foreach (var command in bot.Think(simulation.TakeSnapshot(bot.Player))) simulation.Submit(bot.Player, command);
                simulation.Step();
                sent.UnionWith(simulation.World.Drones.Flying.Where(drone => drone.Kind == DroneKind.Strike).Select(drone => drone.Id));
                isJammed |= tick % 20 == 0 && bots.Any(bot => simulation.TakeSnapshot(bot.Player).Air.Jammers.Length > 0);
            }
            Interlocked.Add(ref strikes, sent.Count);
            if (isJammed) Interlocked.Increment(ref matchesWithJammer);
        });
        // Supply also goes to mortars and rockets, so there are fewer than when drones were the only choice.
        Assert.True(strikes >= 30, $"Only {strikes} strike drones in eight matches.");
        Assert.True(matchesWithJammer >= 2, $"A jammer ran in {matchesWithJammer} of eight matches.");
    }
}
