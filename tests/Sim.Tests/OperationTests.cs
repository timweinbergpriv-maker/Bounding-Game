using System.Numerics;
using System.Text.Json;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>Base, supply, sites and victory: the rules of an operation on top of the fighting.</summary>
public class OperationTests
{
    private static readonly OperationValues Rules = Balance.Default.Operation;
    private static readonly VictoryRules Usual = new();
    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true };

    private static Simulation Village(uint seed = 1, VictoryRules? victory = null)
    {
        var simulation = new Simulation(VillageMatch.CreateMap(), seed);
        simulation.BeginOperation(victory: victory);
        return simulation;
    }

    /// <summary>An operation in which nobody shoots or acts on his own, to try the rules without a fight getting in the way.</summary>
    internal static Simulation Quiet(uint seed = 1, VictoryRules? victory = null)
    {
        var simulation = Village(seed, victory);
        foreach (var squad in simulation.Squads)
            simulation.Submit(squad.Player, new MoveCommand([squad.Id], new Order(squad.Centre, Freedom: Freedom.Tight, FireRule: FireRule.Hold)));
        simulation.Step();
        return simulation;
    }

    private static void Run(Simulation simulation, float seconds)
    {
        for (var i = 0; i < seconds * Simulation.TicksPerSecond; i++) simulation.Step();
    }

    private static Squad SquadOf(Simulation simulation, int player, SquadType type) =>
        simulation.Squads.First(squad => squad.Player == player && squad.Type == type);

    private static OperationState StateOf(Simulation simulation, int player) => simulation.TakeSnapshot(player).Operation!;

    /// <summary>A free place for the building near the base of the player.</summary>
    private static Vector2 RoomFor(Simulation simulation, int player, StructureKind kind)
    {
        var home = simulation.World.Operation!.Sides[player].Base.Centre;
        for (var ring = 8; ring < Rules.BuildRadius; ring += 2)
            for (var angle = 0f; angle < MathF.Tau; angle += 0.3f)
                if (home + ring * Formations.Direction(angle) is var place && simulation.CanBuild(player, kind, place)) return place;
        throw new InvalidOperationException("No room at the base.");
    }

    [Theory]
    [InlineData(50)]
    [InlineData(200)]
    public void The_player_decides_how_much_supply_the_other_side_gets(int percent)
    {
        var usual = new Simulation(VillageMatch.CreateMap(), 1);
        usual.BeginOperation();
        var changed = new Simulation(VillageMatch.CreateMap(), 1);
        changed.BeginOperation(enemySupply: percent);
        Assert.Equal(StateOf(usual, 0).Supply, StateOf(changed, 0).Supply);
        Assert.Equal(StateOf(usual, 0).Inflow, StateOf(changed, 0).Inflow);
        Assert.Equal(StateOf(usual, 1).Supply * percent / 100, StateOf(changed, 1).Supply, 2);
        Assert.Equal(StateOf(usual, 1).Inflow * percent / 100, StateOf(changed, 1).Inflow, 2);

        // What the lorries bring is what counts in the end, and a saved match goes on with the same rule.
        var loaded = SavedMatch.Restore(new MemoryStream(SavedMatch.State(changed, 0, [], null)), hasLayout: true).Simulation;
        Assert.Equal(percent, loaded.World.Operation!.EnemySupply);
        foreach (var simulation in (Simulation[])[usual, loaded])
        {
            foreach (var squad in simulation.Squads)
                simulation.Submit(squad.Player, new MoveCommand([squad.Id], new Order(squad.Centre, Freedom: Freedom.Tight, FireRule: FireRule.Hold)));
            Run(simulation, 120);
        }
        var came = StateOf(usual, 1).Supply - Rules.StartSupply;
        Assert.True(came > 0);
        Assert.Equal(came * percent / 100, StateOf(loaded, 1).Supply - Rules.StartSupply * percent / 100, 1);
    }

    /// <summary>Steep land leaves no room for the base at its road, and where rivers meet a bridge may lose one of its ends.</summary>
    [Theory]
    [InlineData("gen7-400-steep-1.0.2-2.0-12.large-much-little-932")]
    [InlineData("gen7-200-steep-1.2.0-0.1-4.large-little-little-644")]
    [InlineData("gen7-400-steep-1.6.0-2.3-12.large-medium-medium-653")]
    [InlineData("gen7-400-steep-1.6.0-2.3-12.small-little-little-476")]
    public void An_operation_begins_on_difficult_land_as_well(string code)
    {
        var simulation = new Simulation(MapGenerator.Create(MapSettings.FromCode(code)!), 1);
        simulation.BeginOperation();
        simulation.Step();

        var map = simulation.Map;
        var bases = simulation.World.Operation!.Sides.Select(side => side.Base.Centre).ToList();
        Assert.True(Vector2.Distance(bases[0], bases[1]) > map.Width * 0.4f);
        Assert.All(simulation.World.Soldiers, soldier => Assert.True(map.AreConnected(map.CellOf(soldier.Position), map.CellOf(map.CapturePoints[0]))));
        for (var player = 0; player < 2; player++) Assert.True(StateOf(simulation, player).IsBaseLinked);
    }

    /// <summary>Puts every man of the squad around the place at once, without the walk.</summary>
    private static void Put(Squad squad, Vector2 place)
    {
        var number = 0;
        foreach (var member in squad.Members)
        {
            member.Position = member.Destination = place + new Vector2(number % 4 * 2 - 3, number / 4 * 2);
            member.OrderedPlace = null;
            number++;
        }
    }

    [Theory]
    [InlineData("village")]
    [InlineData("gen7-200-flat-0.1.2-0.0-4.medium-little-little-3")]
    [InlineData("gen7-400-hilly-0.1.4-0.1-8.medium-medium-medium-1")]
    [InlineData("gen7-400-hilly-1.2.3-1.1-8.medium-medium-medium-7")]
    [InlineData("gen7-600-steep-0.5.4-2.2-20.large-much-much-2")]
    [InlineData("gen7-800-flat-0.0.8-0.0-10.small-little-much-5")]
    public void Both_sides_start_with_a_base_riflemen_and_engineers(string code)
    {
        var map = code == "village" ? VillageMatch.CreateMap() : MapGenerator.Create(MapSettings.FromCode(code)!);
        var simulation = new Simulation(map, 1);
        simulation.BeginOperation();

        Assert.Equal(GameMode.Operation, simulation.Mode);
        for (var player = 0; player < 2; player++)
        {
            var state = StateOf(simulation, player);
            Assert.Equal([SquadType.Rifle, SquadType.Engineer], simulation.Squads.Where(squad => squad.Player == player).Select(squad => squad.Type));
            Assert.Equal(12, state.Men);
            Assert.Equal(Rules.Forces[ForceSize.Small].StartMen, state.MenLimit);
            Assert.Equal(Rules.StartSupply, state.Supply);
            Assert.Equal(Rules.BaseInflow, state.Inflow);
            Assert.True(state.IsBaseLinked);
            Assert.Equal(map.CapturePoints.Count, state.Sites.Length);
            Assert.All(state.Sites, site => Assert.Equal(-1, site.Owner));

            // Both bases are known from the start, and each lies on its own side of the map.
            Assert.Equal(2, state.Structures.Length);
            var own = state.Structures.Single(structure => structure.Player == player);
            Assert.Equal((StructureKind.Base, 1f), (own.Kind, own.Built));
            var middle = own.X + own.Width / 2f;
            Assert.True(player == 0 ? middle < map.Width * 0.3f : middle > map.Width * 0.7f, $"Base of {player} at {middle} on {code}.");
            Assert.All(simulation.Soldiers, soldier => Assert.True(map.IsPassable(soldier.Position)));
        }
        // The road to the base is drawn as in use.
        Assert.Contains((byte)1, StateOf(simulation, 0).Roads);
    }

    [Fact]
    public void Larger_forces_get_more_men_and_more_supply_up_to_the_limit()
    {
        var map = MapGenerator.Create(MapSettings.FromCode("gen7-800-flat-0.0.8-0.0-10.small-little-much-5")!);
        var simulation = new Simulation(map, 1);
        simulation.BeginOperation(ForceSize.Large);

        var force = Rules.Forces[ForceSize.Large];
        var state = StateOf(simulation, 0);
        Assert.Equal((force.StartMen, Rules.StartSupply * force.Supply, Rules.BaseInflow * force.Supply), (state.MenLimit, state.Supply, state.Inflow));
        Run(simulation, Rules.TruckSeconds + 1);
        Assert.Equal(Rules.BaseInflow * force.Supply * Rules.TruckSeconds / 60, StateOf(simulation, 0).Trucks[0].Load);

        // Every site together would allow for more than the most.
        Assert.True(force.StartMen + force.MenPerSite * map.CapturePoints.Count > Rules.MostMen);
        foreach (var site in simulation.World.Operation!.Sites) site.Owner = 0;
        Run(simulation, 2);
        Assert.Equal(Rules.MostMen, StateOf(simulation, 0).MenLimit);
    }

    [Fact]
    public void Supply_comes_by_lorry_from_the_edge_of_the_map()
    {
        var simulation = Quiet();
        var load = Rules.BaseInflow * Rules.TruckSeconds / 60;
        Run(simulation, Rules.TruckSeconds - 2);
        Assert.Empty(StateOf(simulation, 0).Trucks);
        Assert.Equal(Rules.StartSupply, StateOf(simulation, 0).Supply);

        // The first one sets out and has not arrived yet.
        Run(simulation, 2);
        var truck = Assert.Single(StateOf(simulation, 0).Trucks);
        Assert.Equal((0, load), (truck.Player, truck.Load));
        Assert.Equal(Rules.StartSupply, StateOf(simulation, 0).Supply);
        // The other side has nobody near and does not see it.
        Assert.DoesNotContain(StateOf(simulation, 1).Trucks, other => other.Player == 0);

        // Over the minutes it adds up to the inflow, less what is still on the road.
        Run(simulation, 240 - Rules.TruckSeconds);
        Assert.InRange(StateOf(simulation, 0).Supply, Rules.StartSupply + 4 * Rules.BaseInflow - 2 * load, Rules.StartSupply + 4 * Rules.BaseInflow);
    }

    [Fact]
    public void A_site_sends_its_supply_down_the_road_to_the_base()
    {
        var simulation = Quiet();
        var operation = simulation.World.Operation!;
        var site = operation.Sites.OrderBy(site => Vector2.Distance(site.Position, new(100, 100))).First();
        (site.Owner, site.KnownOwner[0]) = (0, 0);
        Run(simulation, Rules.TruckSeconds + 1);

        var roads = SupplyRoads.Of(simulation.Map);
        var start = roads.Points[site.Point];
        var truck = operation.Trucks.Where(truck => truck.Player == 0).MinBy(truck => Vector2.Distance(truck.Position, start))!;
        Assert.Equal(Rules.SiteInflow[site.Kind] * Rules.TruckSeconds / 60, truck.Load, 0.1f);
        Assert.InRange(Vector2.Distance(truck.Position, start), 1, Rules.TruckSpeed * 2);
        // It keeps to the road and comes closer to the base.
        var home = roads.Points[operation.Sides[0].BasePoint];
        var before = Vector2.Distance(truck.Position, home);
        Run(simulation, 3);
        Assert.Contains(roads.Points, point => Vector2.Distance(point, truck.Position) < 6);
        Assert.True(Vector2.Distance(truck.Position, home) < before - Rules.TruckSpeed, "It does not drive towards the base.");

        var (supply, load) = (operation.Sides[0].Supply, truck.Load);
        var arrived = Enumerable.Range(0, 60 * Simulation.TicksPerSecond).Any(_ =>
        {
            simulation.Step();
            return truck.IsEmpty;
        });
        Assert.True(arrived, "It never arrives.");
        Assert.True(operation.Sides[0].Supply >= supply + load, "Its load does not count.");
    }

    [Fact]
    public void A_lorry_that_has_unloaded_drives_back_and_leaves_at_the_edge_of_the_map()
    {
        var simulation = Quiet();
        var operation = simulation.World.Operation!;
        var site = operation.Sites.OrderBy(site => Vector2.Distance(site.Position, new(100, 100))).First();
        (site.Owner, site.KnownOwner[0]) = (0, 0);
        var roads = SupplyRoads.Of(simulation.Map);
        var side = operation.Sides[0];
        var edge = roads.Points[side.Entry];
        Assert.Contains(side.Entry, roads.Borders);

        // Whatever lorry is gone from one step to the next was at the edge of the map, and empty.
        var last = new Dictionary<Truck, Vector2>();
        var (left, shown) = (0, false);
        for (var tick = 0; tick < 240 * Simulation.TicksPerSecond; tick++)
        {
            simulation.Step();
            foreach (var (truck, place) in last.Where(seen => !operation.Trucks.Contains(seen.Key)).ToList())
            {
                Assert.True(truck.IsEmpty, "A lorry with its load is gone.");
                // It keeps to the right of the road.
                Assert.InRange(Vector2.Distance(place, edge), 0, 2);
                last.Remove(truck);
                left++;
            }
            foreach (var truck in operation.Trucks.Where(truck => truck.Player == 0)) last[truck] = truck.Position;
            if (shown || !last.Keys.Any(truck => truck.IsEmpty)) continue;
            // An empty one is shown without a load.
            Assert.Contains(StateOf(simulation, 0).Trucks, truck => truck.Load == 0);
            shown = true;
        }
        Assert.True(left >= 4, $"Only {left} lorries have left the map.");
        Assert.True(shown, "No lorry was shown on its way back.");
    }

    /// <summary>One of them who lay there used to keep a place from everybody for the rest of the match, and a lorry as well.</summary>
    [Theory]
    [InlineData(Wound.None, 0)]
    [InlineData(Wound.Severe, 1)]
    public void A_badly_wounded_man_alone_neither_keeps_a_site_nor_stops_a_lorry(Wound wound, int owner)
    {
        var simulation = Quiet();
        var operation = simulation.World.Operation!;
        var site = operation.Sites.OrderBy(site => Vector2.Distance(site.Position, new(100, 100))).First();
        site.Owner = site.KnownOwner[0] = 0;
        var man = SquadOf(simulation, 0, SquadType.Engineer);
        Put(man, site.Position);
        foreach (var member in man.Members) simulation.World.Combat.Strike(member, wound);
        Put(SquadOf(simulation, 1, SquadType.Engineer), site.Position + new Vector2(8, 0));
        for (var second = 0; second < 5 * Rules.CaptureSeconds && site.Owner != 1; second++) Run(simulation, 1);
        Assert.Equal(owner, site.Owner);

        // What the taker sends off from there passes the wounded man.
        if (owner != 1) return;
        Put(SquadOf(simulation, 1, SquadType.Engineer), new(150, 150));
        Run(simulation, Rules.TruckSeconds + 5);
        Assert.DoesNotContain(operation.Trucks, truck => truck.Player == 1 && truck.IsHeld);
    }

    [Fact]
    public void Lorries_from_many_sites_do_not_queue_up_and_everything_they_carry_arrives()
    {
        var simulation = new Simulation(MapCatalog.Find("desert-2")!.Create(), 1);
        simulation.BeginOperation();
        foreach (var soldier in simulation.Soldiers) soldier.Condition.Evacuate();
        var operation = simulation.World.Operation!;
        foreach (var site in operation.Sites) site.Owner = site.KnownOwner[0] = 0;
        Run(simulation, 8 * 60);
        var (before, inflow) = (operation.Sides[0].Supply, operation.Sides[0].Inflow);
        Run(simulation, 4 * 60);
        Assert.InRange(operation.Sides[0].Supply - before, 4 * inflow * 0.9f, 4 * inflow * 1.1f);
        Assert.InRange(operation.Trucks.Count, 1, 15);
    }

    [Fact]
    public void Launchers_and_mortars_are_refilled_for_supply_at_the_base_only()
    {
        var simulation = Quiet();
        var side = simulation.World.Operation!.Sides[0];
        var home = side.Base.Centre;
        var near = simulation.AddSquad(0, SquadType.Mortar, home + new Vector2(0, 12), 0).Members.Single(man => man.Gear is not null).Gear!;
        var far = simulation.AddSquad(0, SquadType.AntiTank, home + new Vector2(0, 70), 0).Members.Single(man => man.Gear is not null).Gear!;
        (near.Left, far.Left) = (0, 0);
        side.Supply = 7;
        Run(simulation, 12);
        // Seven is enough for three bombs.
        Assert.Equal(3, near.Left);
        Assert.Equal(0, far.Left);
        Assert.InRange(side.Supply, 0.9f, 1.1f);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_lorry_gets_past_a_tank_on_the_road_without_driving_through_it(bool isWreck)
    {
        var simulation = Quiet();
        var operation = simulation.World.Operation!;
        Run(simulation, Rules.TruckSeconds + 1);
        var truck = operation.Trucks.First(truck => truck.Player == 0);
        // Across the road, right in front of it.
        var tank = simulation.AddSquad(0, SquadType.Tank, truck.Position + Formations.Direction(truck.Facing) * 20, truck.Facing + MathF.PI / 2).Vehicle!;
        if (isWreck) while (!tank.IsWreck) simulation.World.Grenades.Burst(tank.Position, Explosive.Rocket, 1);
        for (var tick = 0; tick < 60 * Simulation.TicksPerSecond && !truck.IsEmpty; tick++)
        {
            simulation.Step();
            Assert.False(Hulls.HullOf(tank).Touches(new Hulls.Hull(truck.Position, Lorries.Half - new Vector2(0.2f), Formations.Direction(truck.Facing))), $"{truck.Position} in {tank.Position}");
        }
        Assert.True(truck.IsEmpty, $"It still stands at {truck.Position}.");
    }

    [Fact]
    public void A_vehicle_on_the_supply_road_goes_off_it_before_the_lorry_is_there_and_stays_beside_it()
    {
        var simulation = Quiet();
        var operation = simulation.World.Operation!;
        Run(simulation, Rules.TruckSeconds + 1);
        var truck = operation.Trucks.First(truck => truck.Player == 0);
        var place = truck.Position + Formations.Direction(truck.Facing) * 30;
        var carrier = simulation.AddSquad(0, SquadType.Carrier, place, truck.Facing + MathF.PI / 2).Vehicle!;
        var stands = 0;
        for (var tick = 0; tick < 60 * Simulation.TicksPerSecond && !truck.IsEmpty; tick++)
        {
            var before = truck.Position;
            simulation.Step();
            if (truck.Position == before && truck.Unloading <= 0) stands++;
        }
        Assert.True(truck.IsEmpty);
        Assert.InRange(stands, 0, 2 * Simulation.TicksPerSecond);
        Run(simulation, 60);
        Assert.All(operation.RoadAround(carrier.Position, 20), point => Assert.True(carrier.DistanceTo(point.Place) > Lorries.Half.Y, $"{point.Place} {carrier.Position}"));
    }

    [Fact]
    public void A_rocket_burns_out_a_lorry_and_the_wreck_stays_beside_the_road()
    {
        var simulation = Quiet();
        var operation = simulation.World.Operation!;
        Run(simulation, Rules.TruckSeconds + 3);
        var truck = operation.Trucks.First(truck => truck.Player == 0);
        var place = truck.Position;
        simulation.World.Grenades.Burst(place, Explosive.Rocket, 1);
        Assert.True(truck.IsWreck);
        Assert.InRange(Vector2.Distance(truck.Position, place), 2, 5);

        var lies = truck.Position;
        Run(simulation, 30);
        Assert.Equal(lies, truck.Position);
        Assert.True(StateOf(simulation, 0).Trucks.Single(other => other.Id == truck.Id).IsWreck);
        // It is no target any more, and the next lorry gets past it.
        Assert.Contains(operation.Trucks, other => other.Player == 0 && !other.IsWreck);
    }

    [Fact]
    public void A_lorry_waits_where_the_road_is_closed_and_an_enemy_alone_at_it_takes_the_load()
    {
        var simulation = Quiet();
        var operation = simulation.World.Operation!;
        var site = operation.Sites.OrderBy(site => Vector2.Distance(site.Position, new(100, 100))).First();
        (site.Owner, site.KnownOwner[0]) = (0, 0);
        Run(simulation, Rules.TruckSeconds + 2);
        var start = SupplyRoads.Of(simulation.Map).Points[site.Point];
        var truck = operation.Trucks.Where(truck => truck.Player == 0).MinBy(truck => Vector2.Distance(truck.Position, start))!;

        // The only road from the village to the base runs along the middle of the map.
        var enemies = SquadOf(simulation, 1, SquadType.Engineer);
        Put(enemies, new(60, 112));
        Run(simulation, 20);
        Assert.Contains(operation.Trucks, other => other == truck);
        var stopped = truck.Position;
        Assert.True(Vector2.Distance(stopped, new(60, 112)) > Rules.AmbushRange, "It drove into the enemy.");
        Run(simulation, 3);
        Assert.Equal(stopped, truck.Position);

        // Escorted it is only stopped. Alone it is taken, and both sides hear of it.
        Put(enemies, truck.Position + new Vector2(0, 5));
        Put(SquadOf(simulation, 0, SquadType.Rifle), truck.Position - new Vector2(0, 5));
        Run(simulation, Rules.AmbushSeconds + 2);
        Assert.Contains(operation.Trucks, other => other == truck);
        Assert.True(StateOf(simulation, 0).Trucks.Single(other => other.Id == truck.Id).IsHeld);
        Assert.Contains(StateOf(simulation, 1).Trucks, other => other.Id == truck.Id);

        Put(SquadOf(simulation, 0, SquadType.Rifle), new(20, 60));
        var supply = operation.Sides[1].Supply;
        var news = Events(simulation, 1, (int)((Rules.AmbushSeconds + 1) * Simulation.TicksPerSecond)).OfType<NewsEvent>().ToList();
        Assert.Contains(news, item => item.News == News.TruckTaken);
        Assert.DoesNotContain(operation.Trucks, other => other == truck);
        Assert.True(operation.Sides[1].Supply >= supply + truck.Load, "The load is not his.");
    }

    [Fact]
    public void Engineers_build_barracks_and_riflemen_come_out_of_it()
    {
        var simulation = Village();
        var engineers = SquadOf(simulation, 0, SquadType.Engineer);
        var place = RoomFor(simulation, 0, StructureKind.Barracks);
        simulation.Submit(0, new BuildCommand([engineers.Id], StructureKind.Barracks, place));
        simulation.Step();

        var site = StateOf(simulation, 0).Structures.Single(structure => structure.Kind == StructureKind.Barracks);
        Assert.InRange(site.Built, 0, 0.01f);
        Assert.Equal(Rules.StartSupply - Rules.Structures[StructureKind.Barracks].Cost, StateOf(simulation, 0).Supply, 1f);
        Assert.False(simulation.Map.IsPassable(place));
        // Not before it stands.
        simulation.Submit(0, new RecruitCommand(site.Id, SquadType.Rifle));
        Run(simulation, 1);
        Assert.Null(StateOf(simulation, 0).Structures.Single(structure => structure.Id == site.Id).Queue.First);

        var seconds = 0;
        while (StateOf(simulation, 0).Structures.Single(structure => structure.Id == site.Id).Built < 1 && seconds++ < 120) Run(simulation, 1);
        Assert.InRange(seconds, Rules.Structures[StructureKind.Barracks].Seconds, Rules.Structures[StructureKind.Barracks].Seconds + 30);
        Assert.Contains(simulation.TakeSnapshot(0).Squads, squad => squad.Id == engineers.Id);
        Assert.All(simulation.Soldiers, soldier => Assert.True(simulation.Map.IsPassable(soldier.Position)));

        var before = StateOf(simulation, 0).Supply;
        simulation.Submit(0, new RecruitCommand(site.Id, SquadType.Rifle));
        simulation.Submit(0, new RecruitCommand(site.Id, SquadType.MachineGun));
        Run(simulation, 1);
        var barracks = StateOf(simulation, 0).Structures.Single(structure => structure.Id == site.Id);
        Assert.Equal(new SquadQueue(SquadType.Rifle), barracks.Queue);
        Assert.Equal(before - Rules.Squads[SquadType.Rifle].Cost, StateOf(simulation, 0).Supply, 1f);

        Run(simulation, Rules.Squads[SquadType.Rifle].Seconds + 1);
        Assert.Equal(2, simulation.Squads.Count(squad => squad is { Player: 0, Type: SquadType.Rifle }));
        Assert.Equal(20, StateOf(simulation, 0).Men);
        var fresh = simulation.Squads[^1];
        Assert.True(Vector2.Distance(fresh.Centre, barracks is var b ? new Vector2(b.X + b.Width / 2f, b.Z + b.Depth / 2f) : default) < 20);
        Assert.All(simulation.Soldiers, soldier => Assert.True(simulation.Map.IsPassable(soldier.Position)));

        // And it does what it is told like any other squad.
        simulation.Submit(0, new MoveCommand([fresh.Id], new Order(new(60, 100), Approach: Approach.Fast)));
        Run(simulation, 30);
        Assert.True(Vector2.Distance(fresh.Centre, new(60, 100)) < 6, $"New squad at {fresh.Centre}.");
    }

    [Theory]
    [InlineData("village")]
    [InlineData("gen7-200-flat-0.1.2-0.0-4.medium-little-little-7")]
    [InlineData("gen7-200-hilly-0.2.1-0.1-6.small-little-much-4")]
    [InlineData("gen7-200-steep-0.1.2-0.0-4.medium-medium-medium-7")]
    [InlineData("gen7-400-hilly-0.1.4-0.1-8.medium-medium-medium-1")]
    public void Where_the_land_gives_cover_the_bases_stand_out_of_sight_of_each_other(string code)
    {
        var map = code == "village" ? VillageMatch.CreateMap() : MapGenerator.Create(MapSettings.FromCode(code)!);
        for (uint seed = 1; seed <= 3; seed++)
        {
            var simulation = new Simulation(map, seed);
            simulation.BeginOperation();
            for (var tick = 0; tick < 30 * Simulation.TicksPerSecond; tick++)
            {
                simulation.Step();
                Assert.Empty(simulation.Events.OfType<ShotEvent>());
            }
            Assert.All(simulation.Squads, squad => Assert.False(squad.IsInCombat));

            // Each base still lies at its road, where the lorries arrive.
            var operation = simulation.World.Operation!;
            Assert.All(operation.Sides, side => Assert.InRange(side.Base.DistanceTo(SupplyRoads.Of(map).Points[side.BasePoint]), 0, 40));
        }
    }

    [Fact]
    public void In_the_village_an_idle_player_is_not_shot_to_pieces_at_his_base()
    {
        // With the bases at their roads an idle player lost 2.3 of his twelve men in two minutes, now 0.8.
        var lost = 0;
        for (uint seed = 1; seed <= 6; seed++)
        {
            var simulation = Village(seed);
            var bot = new OperationBot(1, simulation.Map);
            for (var tick = 0; tick < 120 * Simulation.TicksPerSecond; tick++)
            {
                foreach (var command in bot.Think(simulation.TakeSnapshot(1))) simulation.Submit(1, command);
                simulation.Step();
            }
            lost += simulation.TakeSnapshot(0).Soldiers.Count(soldier => soldier.Player == 0 && soldier.Wound >= Wound.Severe);
        }
        Assert.InRange(lost, 0, 9);
    }

    /// <summary>An explosion that takes this share of a building, spread over its cells as a burst would.</summary>
    private static void Strike(Simulation simulation, StructureState target, float share)
    {
        var force = share * Rules.Structures[target.Kind].Strength * 2 * (target.Width + target.Depth) / (target.Width * target.Depth);
        for (var z = target.Z; z < target.Z + target.Depth; z++)
            for (var x = target.X; x < target.X + target.Width; x++)
                simulation.World.Operation!.Hit(x, z, force);
    }

    private static Vector2 Middle(StructureState structure) => new(structure.X + structure.Width / 2f, structure.Z + structure.Depth / 2f);

    private static StructureState Barracks(Simulation simulation) =>
        StateOf(simulation, 0).Structures.Single(structure => structure.Kind == StructureKind.Barracks);

    /// <summary>A quiet operation in which the first player's barracks stands.</summary>
    private static Simulation WithBarracks()
    {
        var simulation = Quiet();
        var engineers = SquadOf(simulation, 0, SquadType.Engineer);
        simulation.Submit(0, new BuildCommand([engineers.Id], StructureKind.Barracks, RoomFor(simulation, 0, StructureKind.Barracks)));
        for (var second = 0; second < 120 && !StateOf(simulation, 0).Structures.Any(structure => structure is { Kind: StructureKind.Barracks, Built: >= 1 }); second++) Run(simulation, 1);
        Assert.Equal(1, Barracks(simulation).Built);
        return simulation;
    }

    [Fact]
    public void A_building_that_is_hit_serves_again_once_engineers_have_mended_it()
    {
        var simulation = WithBarracks();
        var engineers = SquadOf(simulation, 0, SquadType.Engineer);
        simulation.Submit(0, new MoveCommand([engineers.Id], new Order(Middle(Barracks(simulation)) + new Vector2(0, -30))));
        Run(simulation, 25);

        Strike(simulation, Barracks(simulation), 0.4f);
        var news = simulation.Events.OfType<NewsEvent>().ToList();
        Run(simulation, 1);
        var hit = Barracks(simulation);
        Assert.Equal(0.6f, hit.Built, 0.02f);
        Assert.True(hit.IsDamaged);
        // One message for the whole burst, and only to its owner.
        Assert.Equal((0, News.StructureHit), Assert.Single(news) is var told ? (told.Player, told.News) : default);

        // It sends for nobody now, and without engineers it stays as it is.
        var supply = StateOf(simulation, 0).Supply;
        simulation.Submit(0, new RecruitCommand(hit.Id, SquadType.Rifle));
        Run(simulation, 10);
        Assert.Null(Barracks(simulation).Queue.First);
        Assert.Equal(supply, StateOf(simulation, 0).Supply, 0.5f);
        Assert.Equal(0.6f, Barracks(simulation).Built, 0.02f);

        // A right click on it sends the engineers back to work, as on a building site.
        simulation.Submit(0, new MoveCommand([engineers.Id], new Order(Middle(hit))));
        var mended = false;
        for (var tick = 0; tick < 90 * Simulation.TicksPerSecond && !mended; tick++)
        {
            simulation.Step();
            mended = simulation.Events.OfType<NewsEvent>().Any(told => told is { Player: 0, News: News.Repaired });
        }
        Assert.True(mended);
        Assert.Equal((1f, false), (Barracks(simulation).Built, Barracks(simulation).IsDamaged));
        simulation.Submit(0, new RecruitCommand(hit.Id, SquadType.Rifle));
        Run(simulation, 1);
        Assert.Equal(SquadType.Rifle, Barracks(simulation).Queue.First);
    }

    [Fact]
    public void A_building_that_is_hit_hard_enough_is_gone_and_what_was_ordered_there_is_paid_back()
    {
        var simulation = WithBarracks();
        var barracks = Barracks(simulation);
        simulation.Submit(0, new RecruitCommand(barracks.Id, SquadType.Rifle));
        Run(simulation, 1);
        Assert.Equal(SquadType.Rifle, Barracks(simulation).Queue.First);
        var supply = StateOf(simulation, 0).Supply;

        Strike(simulation, barracks, 0.7f);
        Strike(simulation, barracks, 0.7f);
        Assert.Contains(simulation.Events.OfType<NewsEvent>(), told => told is { Player: 0, News: News.StructureLost });
        Run(simulation, 1);

        Assert.DoesNotContain(StateOf(simulation, 0).Structures, structure => structure.Kind == StructureKind.Barracks);
        Assert.DoesNotContain(StateOf(simulation, 1).Structures, structure => structure.Kind == StructureKind.Barracks);
        Assert.Equal(supply + Rules.Squads[SquadType.Rifle].Cost, StateOf(simulation, 0).Supply, 1f);
        Assert.True(simulation.Map.IsPassable(Middle(barracks)));
        Assert.True(simulation.Map[barracks.X + 1, barracks.Z + 1] is Terrain.Grass or Terrain.Field);

        // The place is free again, and the new one is not mistaken for the old one.
        Assert.True(simulation.CanBuild(0, StructureKind.Barracks, Middle(barracks)));
        simulation.Submit(0, new BuildCommand([], StructureKind.Barracks, Middle(barracks)));
        Run(simulation, 1);
        Assert.NotEqual(barracks.Id, Barracks(simulation).Id);
        Assert.False(Barracks(simulation).IsDamaged);
    }

    [Fact]
    public void A_base_cannot_be_shelled_away_but_loses_supply_and_has_to_be_mended()
    {
        var simulation = Quiet();
        var home = StateOf(simulation, 0).Structures.Single(structure => structure is { Player: 0, Kind: StructureKind.Base });
        var supply = StateOf(simulation, 0).Supply;

        for (var i = 0; i < 3; i++) Strike(simulation, home, 0.4f);
        Run(simulation, 1);

        var state = StateOf(simulation, 0);
        var left = state.Structures.Single(structure => structure.Id == home.Id);
        // The engineers who stand beside it have already begun to mend it.
        Assert.InRange(left.Built, Rules.BaseLeft, Rules.BaseLeft + 0.05f);
        Assert.True(left.IsDamaged);
        Assert.InRange(state.Supply, Rules.Squads[SquadType.Engineer].Cost, supply * 0.7f);
        Assert.Equal(-1, state.Winner);
        Assert.False(simulation.Map.IsPassable(Middle(home)));

        // Engineers can still be sent for, or nobody could ever mend it.
        simulation.Submit(0, new RecruitCommand(home.Id, SquadType.Engineer));
        Run(simulation, 1);
        Assert.Equal(SquadType.Engineer, StateOf(simulation, 0).Structures.Single(structure => structure.Id == home.Id).Queue.First);

        // The enemy's base is not touched by any of it.
        Assert.Equal(1, StateOf(simulation, 1).Structures.Single(structure => structure is { Player: 1, Kind: StructureKind.Base }).Built);
        Assert.InRange(StateOf(simulation, 1).Supply, Rules.StartSupply, Rules.StartSupply + 60);
    }

    [Fact]
    public void Nothing_is_built_without_engineers_or_under_fire()
    {
        var simulation = Village();
        var engineers = SquadOf(simulation, 0, SquadType.Engineer);
        var place = RoomFor(simulation, 0, StructureKind.Armoury);
        // Out of reach of the work, and away from the road, where the enemy could see them.
        Put(engineers, place + new Vector2(0, place.Y < simulation.Map.Depth / 2f ? -32 : 32));
        simulation.Submit(0, new BuildCommand([SquadOf(simulation, 0, SquadType.Rifle).Id], StructureKind.Armoury, place));
        Run(simulation, 30);
        Assert.Equal(0, StateOf(simulation, 0).Structures.Single(structure => structure.Kind == StructureKind.Armoury).Built);

        simulation.Submit(0, new MoveCommand([engineers.Id], new Order(place + new Vector2(0, 5), Approach: Approach.Fast)));
        Run(simulation, 30);
        var built = StateOf(simulation, 0).Structures.Single(structure => structure.Kind == StructureKind.Armoury).Built;
        Assert.InRange(built, 0.05f, 0.9f);
        Assert.Equal("Baut", simulation.TakeSnapshot(0).Squads.Single(squad => squad.Id == engineers.Id).Trouble);

        for (var second = 0; second < 10; second++)
        {
            engineers.NoteIncoming();
            Run(simulation, 1);
        }
        Assert.Equal(built, StateOf(simulation, 0).Structures.Single(structure => structure.Kind == StructureKind.Armoury).Built, 0.03f);
    }

    [Fact]
    public void Buildings_need_room_near_the_base_and_supply()
    {
        var simulation = Village();
        var home = simulation.World.Operation!.Sides[0].Base.Centre;
        Assert.False(simulation.CanBuild(0, StructureKind.Barracks, home));
        Assert.False(simulation.CanBuild(0, StructureKind.Barracks, new(100, 60)));
        Assert.False(simulation.CanBuild(0, StructureKind.Base, RoomFor(simulation, 0, StructureKind.Barracks)));
        Assert.False(simulation.CanBuild(0, StructureKind.Barracks, simulation.Squads[0].Centre));
        Assert.False(simulation.CanBuild(1, StructureKind.Barracks, RoomFor(simulation, 0, StructureKind.Barracks)));

        // Two fit into the purse, the third does not.
        for (var i = 0; i < 3; i++)
        {
            simulation.Submit(0, new BuildCommand([], StructureKind.Barracks, RoomFor(simulation, 0, StructureKind.Barracks)));
            simulation.Step();
        }
        Assert.Equal(2, StateOf(simulation, 0).Structures.Count(structure => structure.Kind == StructureKind.Barracks));
        Assert.Equal(Rules.StartSupply - 2 * Rules.Structures[StructureKind.Barracks].Cost, StateOf(simulation, 0).Supply, 1f);
    }

    [Fact]
    public void A_site_is_taken_by_standing_in_it_and_then_pays()
    {
        var simulation = Quiet();
        var riflemen = SquadOf(simulation, 0, SquadType.Rifle);
        var site = StateOf(simulation, 0).Sites.OrderBy(site => Vector2.Distance(site.Position, new(100, 100))).First();
        Put(riflemen, site.Position);

        Run(simulation, Rules.CaptureSeconds / 2);
        var half = StateOf(simulation, 0).Sites.Single(other => other.Position == site.Position);
        Assert.Equal((-1, 0), (half.Owner, half.Taker));
        Assert.InRange(half.Progress, 0.3f, 0.7f);
        // The other side has nobody near and knows nothing of it.
        Assert.Equal((-1, 0f), (StateOf(simulation, 1).Sites.Single(other => other.Position == site.Position).Taker,
            StateOf(simulation, 1).Sites.Single(other => other.Position == site.Position).Progress));

        Run(simulation, Rules.CaptureSeconds / 2 + 2);
        var state = StateOf(simulation, 0);
        var taken = state.Sites.Single(other => other.Position == site.Position);
        Assert.Equal((0, true), (taken.Owner, taken.IsLinked));
        Assert.Equal(Rules.BaseInflow + Rules.SiteInflow[taken.Kind], state.Inflow);
        Assert.Equal(Rules.Forces[ForceSize.Small].StartMen + Rules.Forces[ForceSize.Small].MenPerSite, state.MenLimit);
        Assert.Equal(-1, StateOf(simulation, 1).Sites.Single(other => other.Position == site.Position).Owner);

        // It stays theirs when they move on, and the enemy needs twice as long to take it.
        Put(riflemen, new(20, 60));
        Put(SquadOf(simulation, 1, SquadType.Rifle), site.Position);
        Run(simulation, Rules.CaptureSeconds + 2);
        Assert.Equal(-1, StateOf(simulation, 0).Sites.Single(other => other.Position == site.Position).Owner);
        Assert.Equal(-1, StateOf(simulation, 1).Sites.Single(other => other.Position == site.Position).Owner);
        Run(simulation, Rules.CaptureSeconds + 2);
        Assert.Equal(1, StateOf(simulation, 1).Sites.Single(other => other.Position == site.Position).Owner);
        Assert.Equal(Rules.BaseInflow, StateOf(simulation, 0).Inflow);
    }

    [Fact]
    public void An_enemy_at_the_road_cuts_a_site_off()
    {
        var simulation = Quiet();
        var operation = simulation.World.Operation!;
        var site = operation.Sites.OrderBy(site => Vector2.Distance(site.Position, new(100, 100))).First();
        (site.Owner, site.KnownOwner[0]) = (0, 0);
        Run(simulation, 1);
        Assert.True(site.IsLinked);
        Assert.Equal(Rules.BaseInflow + Rules.SiteInflow[site.Kind], StateOf(simulation, 0).Inflow);

        // The only road from the base to the village runs along the middle of the map.
        var enemies = SquadOf(simulation, 1, SquadType.Engineer);
        Put(enemies, new(60, 112));
        Run(simulation, 1);
        var state = StateOf(simulation, 0);
        Assert.False(state.Sites.Single(other => other.Position == site.Position).IsLinked);
        Assert.Equal(Rules.BaseInflow, state.Inflow);
        Assert.Equal(Rules.Forces[ForceSize.Small].StartMen, state.MenLimit);
        Assert.Contains((byte)2, state.Roads);

        // He leaves, and after a while the road counts as free again.
        Put(enemies, new(170, 30));
        Run(simulation, Rules.BlockSeconds + 2);
        Assert.True(StateOf(simulation, 0).Sites.Single(other => other.Position == site.Position).IsLinked);
        Assert.DoesNotContain((byte)2, StateOf(simulation, 0).Roads);
    }

    private static IEnumerable<SimEvent> Events(Simulation simulation, int player, int ticks)
    {
        for (var tick = 0; tick < ticks; tick++)
        {
            simulation.Step();
            foreach (var simEvent in simulation.TakeSnapshot(player).Events) yield return simEvent;
        }
    }

    /// <summary>What the player does not see he is not told as if it were certain.</summary>
    [Fact]
    public void How_many_sites_the_enemy_holds_is_only_sure_when_all_are_in_sight()
    {
        var simulation = Quiet();
        var state = StateOf(simulation, 0);
        SiteState[] Sites(params (int Owner, bool IsWatched, bool IsLinked)[] sites) =>
            [.. sites.Select(site => state.Sites[0] with { Owner = site.Owner, IsWatched = site.IsWatched, IsLinked = site.IsLinked, Kind = SiteKind.Village })];
        string Enemy(params (int, bool, bool)[] sites) => Bounding.Game.OperationText.SitesOf(state with { Sites = Sites(sites) }, isEnemy: true, player: 0);

        Assert.Equal("? Orte", Enemy((-1, false, false), (0, true, true)));
        Assert.Equal("1+ Orte", Enemy((-1, false, false), (1, false, false)));
        Assert.Equal("0 Orte", Enemy((-1, true, false), (0, true, true)));
        Assert.Equal("1 Ort", Enemy((0, true, true), (1, false, false)));

        // An own site without a way is told with what it costs.
        var cut = state with { Sites = Sites((0, true, false), (0, true, true), (1, false, false)) };
        var text = Bounding.Game.OperationText.Of(Bounding.Game.OperationText.CutOff(cut, 0), cut);
        Assert.StartsWith("Dorf abgeschnitten: ", text);
        Assert.Contains($"{Rules.Forces[state.Force].MenPerSite} Soldaten", text);
        Assert.Empty(Bounding.Game.OperationText.CutOff(cut with { Sites = Sites((0, true, true)) }, 0));
    }

    [Fact]
    public void A_site_is_watched_while_own_men_are_near_it()
    {
        var simulation = Quiet();
        var site = StateOf(simulation, 0).Sites[0];
        Put(SquadOf(simulation, 0, SquadType.Engineer), site.Position);
        Run(simulation, 1);
        Assert.True(StateOf(simulation, 0).Sites[0].IsWatched);
        Assert.False(StateOf(simulation, 1).Sites[0].IsWatched);
    }

    [Fact]
    public void A_base_cut_off_from_the_edge_gets_neither_supply_nor_squads()
    {
        var simulation = Quiet();
        var side = simulation.World.Operation!.Sides[0];
        side.Base.Orders.Enqueue(SquadType.Engineer);
        var entry = SupplyRoads.Of(simulation.Map).Points[side.Entry];
        Put(SquadOf(simulation, 1, SquadType.Engineer), entry + new Vector2(6, 8));

        var news = Events(simulation, 0, 40).OfType<NewsEvent>().ToList();
        Assert.Contains(news, item => item.News == News.RoadCut);
        Assert.All(news, item => Assert.Equal(0, item.Player));
        var state = StateOf(simulation, 0);
        Assert.False(state.IsBaseLinked);
        Assert.Equal(0, state.Inflow);
        var supply = state.Supply;
        Run(simulation, Rules.Squads[SquadType.Engineer].Seconds + 5);
        Assert.Equal(supply, StateOf(simulation, 0).Supply);
        Assert.Equal(1, simulation.Squads.Count(squad => squad is { Player: 0, Type: SquadType.Engineer }));
    }

    [Fact]
    public void A_new_squad_waits_until_there_is_room_in_the_strength()
    {
        var simulation = Village();
        var side = simulation.World.Operation!.Sides[0];
        // Twelve men stand, twenty-four are allowed: one squad of riflemen fits, a second does not.
        side.Base.Orders.Enqueue(SquadType.Rifle);
        side.Base.Orders.Enqueue(SquadType.Rifle);
        side.Base.Orders.Enqueue(SquadType.Rifle);
        Run(simulation, 3 * Rules.Squads[SquadType.Rifle].Seconds + 5);
        Assert.Equal(20, StateOf(simulation, 0).Men);
        var waiting = StateOf(simulation, 0).Structures.Single(structure => structure.Player == 0);
        Assert.Equal((SquadType.Rifle, 1f, 2), (waiting.Queue.First, waiting.Trained, waiting.Queue.Count));
    }

    [Fact]
    public void Standing_in_the_enemy_base_with_no_defender_left_wins()
    {
        var simulation = Quiet();
        var enemy = simulation.World.Operation!.Sides[1];
        foreach (var squad in simulation.Squads.Where(squad => squad.Player == 1)) Put(squad, new(170, 20));
        Put(SquadOf(simulation, 0, SquadType.Engineer), enemy.Base.Outside(new(100, 100), 6));

        Run(simulation, Usual.BaseSeconds / 2);
        Assert.Equal(-1, StateOf(simulation, 0).Winner);
        Assert.InRange(StateOf(simulation, 0).EnemyBaseFall, 0.4f, 0.6f);
        Assert.InRange(StateOf(simulation, 1).BaseFall, 0.4f, 0.6f);
        Run(simulation, Usual.BaseSeconds / 2 + 2);
        Assert.Equal((0, Ending.BaseTaken), (StateOf(simulation, 0).Winner, StateOf(simulation, 0).Ending));
        Assert.Equal((0, Ending.BaseTaken), (StateOf(simulation, 1).Winner, StateOf(simulation, 1).Ending));
    }

    /// <summary>The first player holds the village on the crossroads in the middle. That also cuts the other one off from the farms.</summary>
    private static Simulation Leading(VictoryRules victory)
    {
        var simulation = Quiet(victory: victory);
        simulation.World.Operation!.Sites.OrderBy(site => Vector2.Distance(site.Position, new(100, 100))).First().Owner = 0;
        foreach (var squad in simulation.Squads) simulation.Submit(squad.Player, new StopCommand([squad.Id]));
        return simulation;
    }

    [Fact]
    public void Holding_fewer_sites_decides_nothing_by_the_usual_rules()
    {
        var simulation = Leading(Usual);
        Run(simulation, 600);
        Assert.Equal((-1, Rules.Support), (StateOf(simulation, 1).Winner, StateOf(simulation, 1).Support));
    }

    [Fact]
    public void Support_comes_back_to_whoever_holds_more_sites()
    {
        var simulation = Leading(new(VictoryGoal.BaseOrSupport, SupportMinutes: 2));
        Run(simulation, 60);
        var low = StateOf(simulation, 1).Support;
        Assert.InRange(low, 40, 80);
        foreach (var site in simulation.World.Operation!.Sites) site.Owner = 1;
        Run(simulation, 30);
        Assert.InRange(StateOf(simulation, 1).Support, low + 5, 99);
        Assert.InRange(StateOf(simulation, 0).Support, 1, 99);
    }

    [Fact]
    public void After_the_time_limit_more_sites_win()
    {
        var simulation = Leading(new(VictoryGoal.Endless, LimitMinutes: 1));
        Run(simulation, 57);
        Assert.Equal(-1, StateOf(simulation, 0).Winner);
        Run(simulation, 5);
        Assert.Equal((0, Ending.TimeUp), (StateOf(simulation, 0).Winner, StateOf(simulation, 0).Ending));
    }

    [Fact]
    public void As_long_as_both_hold_as_many_sites_the_time_limit_waits()
    {
        var simulation = Quiet(victory: new(VictoryGoal.Endless, LimitMinutes: 1));
        Run(simulation, 70);
        Assert.Equal(-1, StateOf(simulation, 0).Winner);
        foreach (var site in simulation.World.Operation!.Sites) site.Owner = 1;
        Run(simulation, 3);
        Assert.Equal((1, Ending.TimeUp), (StateOf(simulation, 0).Winner, StateOf(simulation, 0).Ending));
    }

    [Fact]
    public void To_the_last_man_a_fallen_base_only_cuts_its_side_off()
    {
        var simulation = Quiet(victory: new(VictoryGoal.LastMan, BaseSeconds: 10));
        var enemy = simulation.World.Operation!.Sides[1];
        foreach (var squad in simulation.Squads.Where(squad => squad.Player == 1)) Put(squad, new(170, 20));
        var own = SquadOf(simulation, 0, SquadType.Engineer);
        Put(own, enemy.Base.Outside(new(100, 100), 6));
        Run(simulation, 12);
        Assert.Equal((-1, 1f), (StateOf(simulation, 1).Winner, StateOf(simulation, 1).BaseFall));
        enemy.Supply = 500;
        simulation.Submit(1, new RecruitCommand(enemy.Base.Id, SquadType.Engineer));
        Run(simulation, 1);
        Assert.Equal(500, enemy.Supply);

        // When nobody is there any more it stays lost, until its own men come back.
        Put(own, new(60, 100));
        Run(simulation, 5);
        Assert.Equal(1, StateOf(simulation, 1).BaseFall);
        Put(SquadOf(simulation, 1, SquadType.Engineer), enemy.Base.Outside(new(100, 100), 6));
        Run(simulation, 1);
        Assert.Equal(0, StateOf(simulation, 1).BaseFall);

        // Without a base and with nobody left it is over.
        Put(SquadOf(simulation, 1, SquadType.Engineer), new(170, 20));
        Put(own, enemy.Base.Outside(new(100, 100), 6));
        Run(simulation, 12);
        Assert.Equal(-1, StateOf(simulation, 0).Winner);
        foreach (var man in simulation.World.Soldiers.Where(man => man.Squad.Player == 1).Skip(Rules.LastMen)) man.Condition.Suffer(Wound.Dead, new RandomStream(1, 0));
        Run(simulation, 1);
        Assert.Equal((0, Ending.WipedOut), (StateOf(simulation, 0).Winner, StateOf(simulation, 0).Ending));
    }

    [Fact]
    public void A_decided_operation_can_go_on_and_is_then_never_decided_again()
    {
        var simulation = Leading(new(VictoryGoal.BaseOrSupport, SupportMinutes: 1, LimitMinutes: 3));
        simulation.Submit(0, new PlayOnCommand());
        Run(simulation, 120);
        Assert.Equal((0, Ending.SupportLost), (StateOf(simulation, 0).Winner, StateOf(simulation, 0).Ending));
        var supply = StateOf(simulation, 0).Supply;
        simulation.Submit(0, new PlayOnCommand());
        Run(simulation, 120);
        var state = StateOf(simulation, 0);
        Assert.Equal((-1, Ending.None, VictoryGoal.Endless), (state.Winner, state.Ending, state.Victory.Goal));
        Assert.Null(state.Result);
        Assert.True(state.Supply > supply);
    }

    [Fact]
    public void Holding_fewer_sites_for_long_loses_the_support()
    {
        var simulation = Leading(new(VictoryGoal.BaseOrSupport, SupportMinutes: 10));

        // One of three sites more is two thirds of what counts as far behind, so ten minutes become fifteen.
        Run(simulation, 90);
        Assert.Equal(Rules.Support, StateOf(simulation, 0).Support);
        Assert.Equal(Rules.Support * 0.9f, StateOf(simulation, 0).EnemySupport, 1.5f);
        Run(simulation, 825);
        Assert.Equal((0, Ending.SupportLost), (StateOf(simulation, 1).Winner, StateOf(simulation, 1).Ending));

        // After the end nothing counts any more.
        var supply = StateOf(simulation, 0).Supply;
        var result = StateOf(simulation, 0).Result!;
        Assert.InRange(result.Tick, 1, simulation.World.Tick);
        Assert.Equal((2, 12, 0, 0), (result.Sides[1].Squads, result.Sides[1].Men, result.Sides[1].Out, result.Sides[1].Dead));
        Assert.True(result.Sides[0].Sites > result.Sides[1].Sites);
        simulation.World.Soldiers[0].Condition.Suffer(Wound.Dead, new RandomStream(1, 0));
        Run(simulation, 10);
        Assert.Same(result, StateOf(simulation, 1).Result);
        Assert.Equal(supply, StateOf(simulation, 0).Supply);
    }

    [Fact]
    public void Enemy_buildings_show_only_once_someone_has_been_near()
    {
        var simulation = Quiet();
        simulation.Submit(1, new BuildCommand([], StructureKind.Barracks, RoomFor(simulation, 1, StructureKind.Barracks)));
        Run(simulation, 2);
        Assert.DoesNotContain(StateOf(simulation, 0).Structures, structure => structure.Kind == StructureKind.Barracks);

        var enemy = simulation.World.Operation!.Sides[1];
        Put(SquadOf(simulation, 0, SquadType.Rifle), enemy.Base.Centre + new Vector2(-40, 0));
        Run(simulation, 2);
        Assert.Contains(StateOf(simulation, 0).Structures, structure => structure is { Kind: StructureKind.Barracks, Player: 1 });
    }

    [Fact]
    public void Engineers_who_are_sent_back_to_an_unfinished_building_go_on_with_it()
    {
        var simulation = Quiet();
        var engineers = SquadOf(simulation, 0, SquadType.Engineer);
        var place = RoomFor(simulation, 0, StructureKind.Barracks);
        simulation.Submit(0, new BuildCommand([engineers.Id], StructureKind.Barracks, place));
        Run(simulation, 15);
        var away = place + Vector2.Normalize(new Vector2(100, 100) - place) * 30;
        simulation.Submit(0, new MoveCommand([engineers.Id], new Order(away, Approach: Approach.Fast)));
        Run(simulation, 25);
        var before = StateOf(simulation, 0).Structures.Single(structure => structure.Kind == StructureKind.Barracks).Built;
        Assert.InRange(before, 0.01f, 0.9f);
        Run(simulation, 5);
        Assert.Equal(before, StateOf(simulation, 0).Structures.Single(structure => structure.Kind == StructureKind.Barracks).Built);

        // An ordinary order to go to the building is enough.
        simulation.Submit(0, new MoveCommand([engineers.Id], new Order(place)));
        Run(simulation, 70);
        Assert.Equal(1, StateOf(simulation, 0).Structures.Single(structure => structure.Kind == StructureKind.Barracks).Built);
    }

    [Fact]
    public void A_new_building_waits_until_the_engineers_have_finished_the_one_they_are_at()
    {
        var simulation = Quiet();
        var engineers = SquadOf(simulation, 0, SquadType.Engineer);
        foreach (var kind in new[] { StructureKind.Barracks, StructureKind.AidStation, StructureKind.Armoury })
        {
            simulation.World.Operation!.Sides[0].Supply = 1000;
            simulation.Submit(0, new BuildCommand([engineers.Id], kind, RoomFor(simulation, 0, kind)));
            Run(simulation, 1);
        }
        Assert.Equal([false, true, true], Sites().Select(site => site.IsWaiting));

        // One after the other, in the order they were asked for, and nobody has to be told again.
        for (var next = 0; next < 3; next++)
        {
            for (var second = 0; second < 150 && Sites()[next].Built < 1; second++)
            {
                Assert.All(Sites().Skip(next + 1), site => Assert.InRange(site.Built, 0, 0.01f));
                Run(simulation, 1);
            }
            Assert.Equal(1, Sites()[next].Built);
        }
        Run(simulation, 1);
        Assert.False(engineers.IsBuilding);

        StructureState[] Sites() => [.. StateOf(simulation, 0).Structures.Where(structure => structure.Player == 0 && structure.Kind != StructureKind.Base).OrderBy(structure => structure.Id)];
    }

    [Fact]
    public void Engineers_leave_a_building_only_when_they_are_told_to()
    {
        var simulation = Quiet();
        var engineers = SquadOf(simulation, 0, SquadType.Engineer);
        simulation.World.Operation!.Sides[0].Supply = 1000;
        var first = RoomFor(simulation, 0, StructureKind.Barracks);
        simulation.Submit(0, new BuildCommand([engineers.Id], StructureKind.Barracks, first));
        Run(simulation, 1);
        var second = RoomFor(simulation, 0, StructureKind.AidStation);
        simulation.Submit(0, new BuildCommand([engineers.Id], StructureKind.AidStation, second));
        Run(simulation, 1);

        // Sent to the second one they begin there, and afterwards go back to the first by themselves.
        simulation.Submit(0, new MoveCommand([engineers.Id], new Order(second)));
        Run(simulation, 1);
        Assert.True(Site(StructureKind.Barracks).IsWaiting);
        Assert.False(Site(StructureKind.AidStation).IsWaiting);
        for (var i = 0; i < 250 && Site(StructureKind.Barracks).Built < 1; i++) Run(simulation, 1);
        Assert.Equal(1, Site(StructureKind.AidStation).Built);
        Assert.Equal(1, Site(StructureKind.Barracks).Built);

        // Any other order ends it: they stay where they were sent.
        simulation.Submit(0, new BuildCommand([engineers.Id], StructureKind.Armoury, RoomFor(simulation, 0, StructureKind.Armoury)));
        Run(simulation, 1);
        simulation.Submit(0, new StopCommand([engineers.Id]));
        Run(simulation, 20);
        Assert.True(Site(StructureKind.Armoury).IsWaiting);
        Assert.False(engineers.IsBuilding);

        StructureState Site(StructureKind kind) => StateOf(simulation, 0).Structures.Single(structure => structure.Player == 0 && structure.Kind == kind);
    }

    [Fact]
    public void Engineers_finish_a_position_before_they_go_to_a_new_building()
    {
        var simulation = Quiet();
        var engineers = SquadOf(simulation, 0, SquadType.Engineer);
        var here = engineers.Centre;
        simulation.Submit(0, new FortifyCommand([engineers.Id], WorkKind.Sandbags, here, here + new Vector2(4, 0)));
        Run(simulation, 1);
        Assert.True(engineers.Tactics.HasWork);
        simulation.Submit(0, new BuildCommand([engineers.Id], StructureKind.Barracks, RoomFor(simulation, 0, StructureKind.Barracks)));
        Run(simulation, 1);
        Assert.True(engineers.Tactics.HasWork);

        for (var i = 0; i < 400 && StateOf(simulation, 0).Structures.Any(structure => structure is { Player: 0, Built: < 1 }); i++) Run(simulation, 1);
        Assert.Contains(StateOf(simulation, 0).Structures, structure => structure is { Player: 0, Kind: StructureKind.Barracks, Built: 1 });
        Assert.DoesNotContain(StateOf(simulation, 0).Structures, structure => structure.IsWaiting);
    }

    [Fact]
    public void An_operation_can_be_saved_and_goes_on_the_same_way()
    {
        var simulation = Village(5);
        var original = new LocalSession(simulation, 0);
        var engineers = SquadOf(simulation, 0, SquadType.Engineer);
        original.Send(new BuildCommand([engineers.Id], StructureKind.Barracks, RoomFor(simulation, 0, StructureKind.Barracks)));
        original.Send(new RecruitCommand(0, SquadType.Engineer));
        // Both stay near their base: a fight would reach the engineers, and who is shot at does not build.
        Squad own = SquadOf(simulation, 0, SquadType.Rifle), other = SquadOf(simulation, 1, SquadType.Rifle);
        original.Send(new MoveCommand([own.Id], new Order(own.Centre + new Vector2(12, 0), Approach: Approach.Fast)));
        simulation.Submit(1, new MoveCommand([other.Id], new Order(other.Centre - new Vector2(12, 0), Approach: Approach.Fast)));
        Advance(original, 25);

        using var file = new MemoryStream();
        original.Save(file, "Operation", new DateTime(2026, 12, 28, 16, 0, 0));
        file.Position = 0;
        var loaded = LocalSession.Load(file).Session;
        Assert.Equal(Describe(original.Current), Describe(loaded.Current));

        for (var second = 0; second < 90; second++)
        {
            Advance(original, 1);
            Advance(loaded, 1);
            Assert.True(Describe(original.Current) == Describe(loaded.Current), $"Different {second + 1} s after loading.");
        }
        var state = loaded.Current.Operation!;
        Assert.Contains(state.Structures, structure => structure is { Kind: StructureKind.Barracks, Built: 1 });
        Assert.Equal(2, loaded.Current.Squads.Count(squad => squad is { Player: 0, Type: SquadType.Engineer }));

        static void Advance(LocalSession session, float seconds)
        {
            for (var i = 0; i < seconds * Simulation.TicksPerSecond; i++) session.Advance(Simulation.TickSeconds);
        }

        static string Describe(Snapshot snapshot) =>
            JsonSerializer.Serialize(snapshot with { Events = [] }, Json) + JsonSerializer.Serialize(snapshot.Events.Cast<object>(), Json);
    }

    [Fact]
    public void Replaying_the_commands_of_an_operation_gives_the_same_match()
    {
        var original = Village(9);
        original.Submit(0, new BuildCommand([SquadOf(original, 0, SquadType.Engineer).Id], StructureKind.Barracks, RoomFor(original, 0, StructureKind.Barracks)));
        original.Submit(0, new MoveCommand([SquadOf(original, 0, SquadType.Rifle).Id], new Order(new(100, 100), Approach: Approach.Fast)));
        original.Submit(1, new RecruitCommand(1, SquadType.Engineer));
        // The engineers do not work while shots fly past them, so the barracks takes as long as the fight in the village lets it.
        Run(original, 1);
        for (var second = 1; second < 240 && !original.World.Operation!.Structures[2].IsDone; second++) Run(original, 1);
        original.Submit(0, new RecruitCommand(2, SquadType.Rifle));
        Run(original, 50);
        Assert.Equal(3, original.Squads.Count(squad => squad.Player == 0));
        Assert.Equal(3, original.Squads.Count(squad => squad.Player == 1));

        var replayed = Replay.FromJson(original.TakeReplay().ToJson()).Play(seed => Village(seed));
        Assert.Equal(original.StateHash(), replayed.StateHash());
        Assert.Equal(JsonSerializer.Serialize(StateOf(original, 0), Json), JsonSerializer.Serialize(StateOf(replayed, 0), Json));
    }
}
