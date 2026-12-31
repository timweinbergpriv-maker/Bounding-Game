using System.Numerics;
using Bounding.Sim;

namespace Bounding.Sim.Tests;

/// <summary>Blowing up bridges and mending them.</summary>
public class CrossingTests
{
    private static readonly Bridge Near = new(50, 20, 18, 7), Far = new(50, 70, 18, 7);

    /// <summary>A river from north to south with one or two bridges, and a road over each.</summary>
    private static GameMap River(bool hasSecond = true)
    {
        var map = new GameMap(120, 100) { WaterLevel = -0.5f };
        map.Fill(54, 0, 10, 100, Terrain.Water);
        foreach (var bridge in hasSecond ? new[] { Near, Far } : [Near])
        {
            map.Bridges.Add(bridge);
            map.Fill(0, bridge.Z + 1, 120, Bridge.DeckWidth, Terrain.Road);
            map.PutUp(bridge);
        }
        return map;
    }

    private static Squad Engineers(Simulation simulation, Vector2 place, int player = 0) =>
        simulation.AddSquad(player, SquadType.Engineer, place, player == 0 ? 0 : MathF.PI);

    private static void Order(Simulation simulation, Squad squad, Deed deed, Vector2 place) => simulation.Submit(squad.Player, new ActCommand([squad.Id], deed, place));

    private static int Run(Simulation simulation, float seconds, Func<bool>? isEnough = null)
    {
        for (var tick = 0; tick < seconds * Simulation.TicksPerSecond; tick++)
        {
            if (isEnough?.Invoke() == true) return tick;
            simulation.Step();
        }
        return -1;
    }

    [Fact]
    public void Engineers_blow_up_a_bridge_and_are_out_of_the_way_by_then()
    {
        var map = River();
        var simulation = new Simulation(map, 1);
        var squad = Engineers(simulation, new(20, 23));
        Order(simulation, squad, Deed.Demolish, Near.Centre);
        Assert.True(Run(simulation, 200, () => map.IsDown(Near)) > 0, $"{squad.Centre} {simulation.TakeSnapshot(0).Squads[0].Trouble}");
        Assert.All(squad.Members, man => Assert.Equal(Wound.None, man.Condition.Wound));
        Assert.False(map.IsDown(Far));
        Assert.Empty(simulation.TakeSnapshot(0).Bridges);
        // Both sides have heard it.
        Assert.Contains(new WreckState(Near.X, Near.Z, WreckKind.Bridge, 1), simulation.TakeSnapshot(1).Wrecks);
    }

    [Fact]
    public void A_mended_bridge_is_as_it_was()
    {
        var (map, whole) = (River(), River());
        var simulation = new Simulation(map, 1);
        simulation.World.Crossings.Blow(0, 1);
        Assert.False(map.IsPassable(Near.Centre));
        var squad = Engineers(simulation, new(20, 23));
        Order(simulation, squad, Deed.Mend, Near.Centre);
        Assert.True(Run(simulation, 200, () => !map.IsDown(Near)) > 0);
        for (var z = Near.Z; z < Near.Z + Near.Depth; z++)
            for (var x = Near.X; x < Near.X + Near.Width; x++)
                if (GameMap.IsSpan(Near, x, z)) Assert.Equal((whole[x, z], whole.HeightAt(new(x + 0.5f, z + 0.5f)), whole.TopOf(x, z)), (map[x, z], map.HeightAt(new(x + 0.5f, z + 0.5f)), map.TopOf(x, z)));
        Assert.Contains(new WreckState(Near.X, Near.Z, WreckKind.Bridge, 0), simulation.TakeSnapshot(0).Wrecks);

        simulation.Submit(0, new MoveCommand([squad.Id], new Order(new(90, 23))));
        Assert.True(Run(simulation, 120, () => squad.Centre.X > 85) > 0);
    }

    [Fact]
    public void Whoever_is_on_the_bridge_goes_with_it_and_the_others_walk_round()
    {
        var map = River();
        var simulation = new Simulation(map, 1);
        var unlucky = simulation.AddSquad(1, SquadType.Rifle, Near.Centre, 0);
        var tank = simulation.AddSquad(1, SquadType.Tank, Near.Centre + new Vector2(2, 0), 0);
        var walkers = simulation.AddSquad(0, SquadType.Rifle, new(25, 23), 0);
        simulation.Submit(0, new MoveCommand([walkers.Id], new Order(new(95, 23))));
        simulation.Step();
        simulation.World.Crossings.Blow(0, 0);
        Assert.Contains(unlucky.Members, man => man.Condition.Wound == Wound.Dead);
        Assert.All(tank.Members, man => Assert.Equal(Wound.Dead, man.Condition.Wound));
        Assert.All(simulation.World.Soldiers.Where(man => Near.IsOnSpan(man.Position)), man => Assert.Equal(Wound.Dead, man.Condition.Wound));
        Assert.True(Run(simulation, 240, () => walkers.Centre.X > 85) > 0, $"{walkers.Centre}");
    }

    [Fact]
    public void The_charges_wait_until_the_own_men_are_across()
    {
        var map = River();
        var simulation = new Simulation(map, 1);
        var squad = Engineers(simulation, new(45, 23));
        var late = simulation.AddSquad(0, SquadType.Rifle, Near.Centre, 0);
        Order(simulation, squad, Deed.Demolish, Near.Centre);
        Assert.Equal(-1, Run(simulation, 90, () => map.IsDown(Near)));
        Assert.Equal(1, Assert.Single(simulation.TakeSnapshot(0).Bridges).Progress);
        simulation.Submit(0, new MoveCommand([late.Id], new Order(new(110, 23))));
        Assert.True(Run(simulation, 90, () => map.IsDown(Near)) > 0);
        Assert.DoesNotContain(late.Members, man => man.Condition.Wound == Wound.Dead);
    }

    [Fact]
    public void What_has_been_begun_stays_when_the_squad_is_called_away()
    {
        var map = River();
        var simulation = new Simulation(map, 1);
        var squad = Engineers(simulation, new(45, 23));
        Order(simulation, squad, Deed.Demolish, Near.Centre);
        float Progress() => simulation.TakeSnapshot(0).Bridges is [var work] ? work.Progress : 0;
        Assert.True(Run(simulation, 60, () => Progress() > 0.3f) > 0);
        simulation.Submit(0, new MoveCommand([squad.Id], new Order(new(10, 60))));
        Run(simulation, 5);
        var before = Progress();
        Assert.True(simulation.TakeSnapshot(0).Bridges[0].IsIdle);
        Run(simulation, 10);
        Assert.Equal(before, Progress());
        Assert.Empty(simulation.TakeSnapshot(1).Bridges);
    }

    [Theory]
    [InlineData(Deed.Demolish, 20, 60, "Hier ist keine Brücke")]
    [InlineData(Deed.Mend, 59, 23, "Die Brücke steht noch")]
    [InlineData(Deed.Demolish, 59, 73, "Die Brücke ist schon zerstört")]
    public void What_cannot_be_done_is_said(Deed deed, float x, float z, string reason)
    {
        var simulation = new Simulation(River(), 1);
        simulation.World.Crossings.Blow(1, 1);
        var squad = Engineers(simulation, new(45, 40));
        Order(simulation, squad, deed, new(x, z));
        simulation.Step();
        Assert.Equal(reason, simulation.TakeSnapshot(0).Squads.First(state => state.Id == squad.Id).Trouble);
    }

    [Fact]
    public void Only_a_bridge_with_another_way_round_can_be_spared()
    {
        Assert.True(River().HasWayAround(Near));
        Assert.False(River(hasSecond: false).HasWayAround(Near));
    }

    [Fact]
    public void The_enemy_learns_of_the_repair_only_when_he_sees_it()
    {
        var map = River();
        var simulation = new Simulation(map, 1);
        simulation.World.Crossings.Blow(0, 1);
        var squad = Engineers(simulation, new(45, 23));
        Order(simulation, squad, Deed.Mend, Near.Centre);
        Assert.True(Run(simulation, 200, () => !map.IsDown(Near)) > 0);
        Run(simulation, 2);
        Assert.Contains(simulation.TakeSnapshot(1).Wrecks, wreck => wreck is { Kind: WreckKind.Bridge, Damage: 1 });
        simulation.AddSquad(1, SquadType.Rifle, new(105, 23), MathF.PI);
        Run(simulation, 3);
        Assert.Contains(simulation.TakeSnapshot(1).Wrecks, wreck => wreck is { Kind: WreckKind.Bridge, Damage: 0 });
    }

    [Fact]
    public void The_copy_for_the_view_follows()
    {
        var map = River();
        var mirror = new MapMirror(map);
        var simulation = new Simulation(map, 1);
        simulation.World.Crossings.Blow(0, 1);
        mirror.Apply(mirror.Collect());
        Same();
        Assert.True(mirror.Copy.IsDown(Near));
        map.PutUp(Near);
        mirror.Apply(mirror.Collect());
        Same();

        void Same()
        {
            for (var z = 0; z < map.Depth; z++)
                for (var x = 0; x < map.Width; x++)
                    Assert.Equal((map[x, z], map.SurfaceAt(new(x + 0.5f, z + 0.5f)), map.TopOf(x, z)), (mirror.Copy[x, z], mirror.Copy.SurfaceAt(new(x + 0.5f, z + 0.5f)), mirror.Copy.TopOf(x, z)));
        }
    }

    private static Simulation Operation(uint seed)
    {
        var map = MapGenerator.Create(MapSettings.Default with { Size = MapSize.Small, Villages = 1, Farms = 3, Rivers = 1, Woods = 4, Seed = seed });
        var simulation = new Simulation(map, seed);
        simulation.BeginOperation();
        return simulation;
    }

    [Fact]
    public void A_fallen_bridge_closes_the_road_and_no_lorry_drives_into_the_river()
    {
        var simulation = Operation(4);
        var (map, operation) = (simulation.Map, simulation.World.Operation!);
        IBot[] bots = [new OperationBot(0, map), new OperationBot(1, map)];
        Play(simulation, 240, bots);
        for (var number = 0; number < map.Bridges.Count; number++) simulation.World.Crossings.Blow(number, 0);
        var lost = operation.Trucks.Count(truck => truck.IsWreck);
        // Measured from open ground beside the base: in four minutes the bot may have built on any one cell there.
        var beside = operation.Sides[0].Base.Centre + new Vector2(0, 8);
        var home = Enumerable.Range(0, map.Width * map.Depth).Where(cell => map.AreConnected(cell, cell)).MinBy(cell => Vector2.DistanceSquared(map.Centre(cell), beside));
        var beyond = operation.Sites.Where(site => !map.AreConnected(home, map.CellOf(site.Position))).ToList();
        Assert.NotEmpty(beyond);
        for (var i = 0; i < 60 * Simulation.TicksPerSecond; i++)
        {
            simulation.Step();
            Assert.All(operation.Trucks.Where(truck => !truck.IsWreck), truck => Assert.NotEqual(Terrain.Water, map.TerrainAt(truck.Position)));
            Assert.All(beyond.Where(site => site.Owner == 0), site => Assert.False(site.IsLinked));
        }
        Assert.Equal(lost, operation.Trucks.Count(truck => truck.IsWreck));
    }

    [Fact]
    public void The_computer_mends_a_bridge_it_needs()
    {
        var simulation = Operation(4);
        IBot[] bots = [new OperationBot(0, simulation.Map), new OperationBot(1, simulation.Map)];
        Play(simulation, 240, bots);
        for (var number = 0; number < simulation.Map.Bridges.Count; number++) simulation.World.Crossings.Blow(number, 0);
        // While there is fighting at the bridges nobody mends them. So the other side is gone from here on.
        foreach (var man in simulation.Soldiers.Where(man => man.Squad.Player == 1)) simulation.World.Combat.Strike(man, Wound.Dead);
        Play(simulation, 600, [bots[0]], () => simulation.Map.Bridges.Exists(bridge => !simulation.Map.IsDown(bridge)));
        Assert.Contains(simulation.Map.Bridges, bridge => !simulation.Map.IsDown(bridge));
    }

    [Fact]
    public void Work_at_a_bridge_costs_supply_once_and_is_refused_without_it()
    {
        var simulation = Operation(4);
        var side = simulation.World.Operation!.Sides[0];
        var bridge = simulation.Map.Bridges.MinBy(bridge => Vector2.Distance(bridge.Centre, side.Base.Centre));
        // Nobody is to disturb them.
        foreach (var man in simulation.World.Soldiers.Where(man => man.Squad.Player == 1)) simulation.World.Combat.Strike(man, Wound.Dead);
        var squad = simulation.Squads.First(squad => squad is { Player: 0, Type: SquadType.Engineer });
        side.Supply = 0;
        Order(simulation, squad, Deed.Demolish, bridge.Centre);
        simulation.Step();
        Assert.Equal("Zu wenig Nachschub für die Brücke", simulation.TakeSnapshot(0).Squads.First(state => state.Id == squad.Id).Trouble);
        side.Supply = 1000;
        Order(simulation, squad, Deed.Demolish, bridge.Centre);
        var before = side.Supply;
        var spent = 0f;
        Assert.True(Run(simulation, 300, () =>
        {
            spent += MathF.Max(0, before - side.Supply);
            before = side.Supply;
            return simulation.Map.IsDown(bridge);
        }) > 0, $"{bridge} {squad.Centre} {simulation.TakeSnapshot(0).Squads.First(state => state.Id == squad.Id)} {string.Join(',', simulation.TakeSnapshot(0).Bridges)}");
        Assert.Equal(Balance.Default.Bridges.ChargeCost, spent, 1f);
    }

    [Fact]
    public void Whoever_defends_against_waves_cannot_cut_off_every_way()
    {
        var map = MapGenerator.Create(MapSettings.Default with { Size = MapSize.Small, Villages = 1, Farms = 3, Rivers = 1, Woods = 4, Seed = 4 });
        var simulation = new Simulation(map, 1);
        simulation.BeginDefence();
        var squad = simulation.Squads.FirstOrDefault(squad => squad is { Player: 0, Type: SquadType.Engineer }) ?? Engineers(simulation, map.Bridges[0].End(false));
        for (var number = 1; number < map.Bridges.Count; number++) simulation.World.Crossings.Blow(number, 0);
        Order(simulation, squad, Deed.Demolish, map.Bridges[0].Centre);
        simulation.Step();
        Assert.Equal("Die letzte Brücke muss stehen bleiben", simulation.TakeSnapshot(0).Squads.First(state => state.Id == squad.Id).Trouble);
    }

    [Fact]
    public void A_saved_match_remembers_bridges_and_what_was_begun_there()
    {
        var map = River();
        var simulation = new Simulation(map, 1);
        simulation.World.Crossings.Blow(1, 1);
        var squad = Engineers(simulation, new(45, 23));
        Order(simulation, squad, Deed.Demolish, Near.Centre);
        Run(simulation, 20);
        var session = new LocalSession(simulation, 0);
        using var file = new MemoryStream();
        session.Capture("Test", new DateTime(2026, 12, 31), "").Write(file);
        file.Position = 0;
        var loaded = LocalSession.Load(file).Session;
        Assert.True(loaded.Map.IsDown(Far));
        Assert.Equal(session.Current.Bridges, loaded.Current.Bridges);
        Assert.Equal(session.Current.Wrecks, loaded.Current.Wrecks);
        for (var i = 0; i < 120 * Simulation.TicksPerSecond; i++) loaded.Advance(Simulation.TickSeconds);
        Assert.True(loaded.Map.IsDown(Near));
    }

    private static void Play(Simulation simulation, float seconds, IBot[] bots, Func<bool>? isEnough = null)
    {
        for (var i = 0; i < seconds * Simulation.TicksPerSecond && isEnough?.Invoke() != true; i++)
        {
            foreach (var bot in bots)
                foreach (var command in bot.Think(simulation.TakeSnapshot(bot.Player))) simulation.Submit(bot.Player, command);
            simulation.Step();
        }
    }

    [Fact]
    public void A_right_click_on_the_rubble_mends_the_bridge_and_a_click_on_the_sign_goes_on_with_the_charges()
    {
        var simulation = Operation(4);
        var bridge = simulation.Map.Bridges[0];
        var squad = simulation.Squads.First(squad => squad.Player == 0 && squad.Type == SquadType.Engineer);
        var order = new Order(default, null);
        Assert.NotEqual(TargetKind.Bridge, TargetOrders.At(simulation.Map, simulation.TakeSnapshot(0), bridge.Centre)?.Kind);
        var standing = simulation.TakeSnapshot(0) with { Bridges = [new BridgeWork(0, Deed.Demolish, 0.4f, IsIdle: true)] };
        var begun = Assert.Single(TargetOrders.GoOn(simulation.Map, standing, 0, [], [squad.Id], new OrderTarget(TargetKind.Bridge, bridge.Centre)));
        Assert.Equal(Deed.Demolish, Assert.IsType<ActCommand>(begun).Deed);

        simulation.World.Crossings.Blow(0, 0);
        var snapshot = simulation.TakeSnapshot(0);
        var target = TargetOrders.At(simulation.Map, snapshot, bridge.Centre);
        Assert.Equal(TargetKind.Bridge, target?.Kind);
        var mending = Assert.Single(TargetOrders.For(simulation.Map, snapshot, 0, [squad.Id], target!.Value, order));
        Assert.Equal(Deed.Mend, Assert.IsType<ActCommand>(mending).Deed);
        Assert.Empty(TargetOrders.For(simulation.Map, snapshot, 0, [simulation.Squads.First(squad => squad.Player == 0 && squad.Type == SquadType.Rifle).Id], target.Value, order));
    }
}
