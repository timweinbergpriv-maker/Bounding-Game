using System.Numerics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>An attack can be made in three ways: in bounds, as a storm, or by fire from where the enemy can be seen.</summary>
public class AttackWayTests
{
    private const int Runs = 16;
    private const float Seconds = 240;

    private sealed record Outcome(float SecondsToTheEnd, float Nearest, float NearestGun, int Left, int Enemy, float Ammunition);

    /// <summary>Two rifle squads and a machine gun attack a rifle squad 140 m away, behind a wall or in the open.</summary>
    private static Outcome Battle(int seed, AttackWay way, bool hasWall)
    {
        var map = new GameMap(300, 160);
        for (var z = 40; z < 120; z += 3)
        {
            map.Set(110, z, Terrain.LowWall);
            map.Set(150, z + 1, Terrain.Hedge);
        }
        if (hasWall) for (var z = 70; z < 92; z++) map.Set(199, z, Terrain.LowWall);
        var simulation = new Simulation(map, (uint)seed + 1);
        var defenders = simulation.AddSquad(1, SquadType.Rifle, new(201, 80), MathF.PI);
        for (var i = 0; i < 30 * Simulation.TicksPerSecond; i++) simulation.Step();
        Squad[] attackers =
        [
            simulation.AddSquad(0, SquadType.Rifle, new(60, 66), 0), simulation.AddSquad(0, SquadType.Rifle, new(60, 94), 0),
            simulation.AddSquad(0, SquadType.MachineGun, new(56, 80), 0),
        ];
        simulation.Submit(0, new AttackCommand([.. attackers.Select(squad => squad.Id)], new Order(new(201, 80), 0, Formation.Line), way));
        var (end, nearest, nearestGun) = (Seconds, float.MaxValue, float.MaxValue);
        for (var i = 0; i < Seconds * Simulation.TicksPerSecond; i++)
        {
            simulation.Step();
            foreach (var man in attackers[0].Fit.Concat(attackers[1].Fit)) nearest = MathF.Min(nearest, Vector2.Distance(man.Position, new(201, 80)));
            foreach (var man in attackers[2].Fit) nearestGun = MathF.Min(nearestGun, Vector2.Distance(man.Position, new(201, 80)));
            if (end == Seconds && !defenders.Fit.Any()) end = i * Simulation.TickSeconds;
        }
        var ammunition = attackers.Take(2).SelectMany(squad => squad.Members).Average(man => man.Weapon.Share);
        return new(end, nearest, nearestGun, attackers.Sum(squad => squad.Fit.Count()), defenders.Fit.Count(), ammunition);
    }

    private static Outcome[] Battles(AttackWay way, bool hasWall)
    {
        var outcomes = new Outcome[Runs];
        Parallel.For(0, Runs, seed => outcomes[seed] = Battle(seed, way, hasWall));
        return outcomes;
    }

    [Fact]
    public void A_storm_over_open_ground_is_over_much_sooner_than_an_attack_in_bounds()
    {
        var storm = Battles(AttackWay.Storm, hasWall: false);
        var bounds = Battles(AttackWay.Bounds, hasWall: false);
        Assert.True(storm.Sum(battle => battle.SecondsToTheEnd) * 3 < bounds.Sum(battle => battle.SecondsToTheEnd) * 2,
            $"Storm {storm.Average(battle => battle.SecondsToTheEnd):0} s, bounds {bounds.Average(battle => battle.SecondsToTheEnd):0} s.");
        // The riflemen close in. The machine gun covers them from where it sees the enemy.
        Assert.True(storm.Count(battle => battle.Nearest < 15) >= Runs * 3 / 4, $"Nearest: {string.Join(" ", storm.Select(battle => $"{battle.Nearest:0}"))}");
        Assert.All(storm, battle => Assert.True(battle.NearestGun >= 40, $"The gun came as near as {battle.NearestGun:0} m."));
    }

    [Fact]
    public void Told_to_fight_by_fire_nobody_closes_in()
    {
        var fire = Battles(AttackWay.Fire, hasWall: true);
        var bounds = Battles(AttackWay.Bounds, hasWall: true);
        Assert.All(fire, battle => Assert.True(battle.Nearest >= 40, $"A rifleman came as near as {battle.Nearest:0} m."));
        // They fire all the same, and it costs them next to nobody.
        Assert.True(fire.Average(battle => battle.Ammunition) < 0.8f, $"Ammunition left: {fire.Average(battle => battle.Ammunition):0.00}");
        Assert.True(fire.Sum(battle => battle.Enemy) < Runs * 8, "Nobody behind the wall was hit.");
        Assert.True(fire.Sum(battle => battle.Left) > bounds.Sum(battle => battle.Left),
            $"Fire {fire.Average(battle => battle.Left):0.0} left, bounds {bounds.Average(battle => battle.Left):0.0}.");
    }

    [Fact]
    public void In_the_open_a_fight_by_fire_alone_wears_the_enemy_down()
    {
        var fire = Battles(AttackWay.Fire, hasWall: false);
        Assert.True(fire.Sum(battle => battle.Enemy) <= Runs, $"Left of the enemy: {string.Join(" ", fire.Select(battle => battle.Enemy))}");
    }

    [Fact]
    public void A_way_nobody_knows_is_no_order()
    {
        var simulation = new Simulation(new GameMap(200, 100), 3);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(40, 50), 0);
        simulation.Submit(0, new AttackCommand([squad.Id], new Order(new(150, 50)), (AttackWay)9));
        simulation.Submit(0, QueueCommand.Of(new AttackCommand([squad.Id], new Order(new(150, 50)), (AttackWay)9)));
        for (var i = 0; i < 40; i++) simulation.Step();
        Assert.False(squad.HasDestination);
        Assert.True(squad.Queue.IsEmpty);
    }

    [Fact]
    public void A_storm_ordered_for_later_is_still_a_storm_when_its_turn_comes()
    {
        var simulation = new Simulation(new GameMap(300, 100), 3);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(40, 50), 0);
        simulation.Submit(0, new MoveCommand([squad.Id], new Order(new(60, 50), 0, Formation.Line, Approach.Fast)));
        simulation.Submit(0, QueueCommand.Of(new AttackCommand([squad.Id], new Order(new(250, 50)), AttackWay.Storm)));
        while (simulation.Tick < 120 * Simulation.TicksPerSecond && squad.OrderCentre.X < 200) simulation.Step();
        Assert.True(squad.OrderCentre.X >= 200, "The attack never began.");
        Assert.Equal((Approach.Fast, Freedom.Tight), (squad.Order!.Approach, squad.Order.Freedom));
    }

    [Fact]
    public void The_way_survives_the_network_and_a_replay_and_older_ones_mean_bounds()
    {
        var command = new AttackCommand([3], new Order(new(12, 34)), AttackWay.Fire);
        var json = new Replay(1, 2, [new IssuedCommand(0, 0, command)]).ToJson();
        Assert.Equal(AttackWay.Fire, Assert.IsType<AttackCommand>(Replay.FromJson(json).Commands[0].Command).Way);

        var older = Regex.Replace(json, ",\\s*\"[Ww]ay\"\\s*:\\s*(\\d+|\"\\w+\")", "");
        Assert.NotEqual(json, older);
        Assert.Equal(AttackWay.Bounds, Assert.IsType<AttackCommand>(Replay.FromJson(older).Commands[0].Command).Way);
    }

    [Fact]
    public void A_fight_by_fire_goes_on_the_same_after_loading()
    {
        var map = new GameMap(300, 160);
        var simulation = new Simulation(map, 5);
        var defenders = simulation.AddSquad(1, SquadType.Rifle, new(201, 80), MathF.PI);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(60, 80), 0);
        var original = new LocalSession(simulation, 0);
        simulation.Submit(0, new AttackCommand([squad.Id], new Order(new(201, 80)), AttackWay.Fire));
        // The defenders walk off: only a squad that still knows how it was told to fight follows them the same way.
        simulation.Submit(1, new MoveCommand([defenders.Id], new Order(new(201, 150), null, Formation.Line, Approach.Careful, null, FireRule.Hold)));
        for (var i = 0; i < 3 * Simulation.TicksPerSecond; i++) original.Advance(Simulation.TickSeconds);
        using var file = new MemoryStream();
        original.Save(file, "Test", new DateTime(2026, 12, 30, 6, 0, 0), "Kamera");
        var loaded = LocalSession.Load(new MemoryStream(file.ToArray())).Session;
        for (var i = 0; i < 90 * Simulation.TicksPerSecond; i++)
        {
            original.Advance(Simulation.TickSeconds);
            loaded.Advance(Simulation.TickSeconds);
        }
        static string Describe(Snapshot snapshot) => JsonSerializer.Serialize(snapshot.Squads, new JsonSerializerOptions { IncludeFields = true });
        Assert.Equal(Describe(original.Current), Describe(loaded.Current));
    }
}
