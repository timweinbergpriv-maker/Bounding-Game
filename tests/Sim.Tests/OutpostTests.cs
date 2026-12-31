using System.Numerics;
using System.Text.Json;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>Outposts: where they may stand, how lorries fill them, what they give and how they are lost.</summary>
public class OutpostTests
{
    private static readonly OperationValues Rules = Balance.Default.Operation;
    private static readonly OutpostValues Outposts = Rules.Outpost;
    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true };

    private static void Run(Simulation simulation, float seconds)
    {
        for (var i = 0; i < seconds * Simulation.TicksPerSecond; i++) simulation.Step();
    }

    private static OperationState StateOf(Simulation simulation, int player) => simulation.TakeSnapshot(player).Operation!;

    private static Squad SquadOf(Simulation simulation, int player, SquadType type) =>
        simulation.Squads.First(squad => squad.Player == player && squad.Type == type);

    /// <summary>Puts every man of the squad on free ground around the place at once, without the walk.</summary>
    private static void Put(Simulation simulation, Squad squad, Vector2 place)
    {
        var free = new Queue<Vector2>(Enumerable.Range(-4, 9).SelectMany(x => Enumerable.Range(-4, 9).Select(z => place + new Vector2(x * 1.5f, z * 1.5f)))
            .Where(simulation.Map.IsPassable).OrderBy(spot => Vector2.Distance(spot, place)));
        foreach (var member in squad.Members)
        {
            // The place he was on his way to is free again, else nobody could ever stand there.
            simulation.World.Places.Release(member);
            member.Position = member.Destination = free.Dequeue();
            member.OrderedPlace = null;
        }
    }

    /// <summary>Free places for an outpost of the player along his roads, the one closest to his base first.</summary>
    internal static IEnumerable<Vector2> Rooms(Simulation simulation, int player)
    {
        var home = simulation.World.Operation!.Sides[player].Base.Centre;
        foreach (var point in SupplyRoads.Of(simulation.Map).Points.OrderBy(point => Vector2.Distance(point, home)))
            for (var angle = 0f; angle < MathF.Tau; angle += 0.5f)
                if (point + 12 * Formations.Direction(angle) is var place && simulation.CanBuild(player, StructureKind.Outpost, place)) yield return place;
    }

    /// <summary>A quiet operation in which the first player's outpost stands, its engineers beside it.</summary>
    internal static (Simulation Simulation, Structure Outpost) WithOutpost()
    {
        var simulation = OperationTests.Quiet();
        var engineers = SquadOf(simulation, 0, SquadType.Engineer);
        var place = Rooms(simulation, 0).First();
        simulation.Submit(0, new BuildCommand([engineers.Id], StructureKind.Outpost, place));
        simulation.Step();
        var outpost = simulation.World.Operation!.Structures.Single(structure => structure.Kind == StructureKind.Outpost);
        Put(simulation, engineers, outpost.Outside(simulation.World.Operation.Sides[0].Base.Centre, 3));
        for (var second = 0; second < 120 && !outpost.IsDone; second++) Run(simulation, 1);
        Assert.True(outpost.IsDone, "The outpost was not finished.");
        return (simulation, outpost);
    }

    [Fact]
    public void An_outpost_stands_at_a_road_away_from_the_base_and_there_are_only_so_many()
    {
        var simulation = OperationTests.Quiet();
        var operation = simulation.World.Operation!;
        var roads = SupplyRoads.Of(simulation.Map);
        var home = operation.Sides[0].Base.Centre;

        var rooms = Rooms(simulation, 0).ToList();
        Assert.NotEmpty(rooms);
        Assert.All(rooms, room =>
        {
            Assert.True(Vector2.Distance(room, home) >= Outposts.Spacing - 4, "Too close to the base.");
            Assert.True(roads.Points.Min(point => Vector2.Distance(point, room)) <= Outposts.RoadRange + 4, "Too far from a road.");
        });
        // What the player is told beforehand agrees with that.
        var own = new[] { (StructureKind.Base, home, true) };
        Assert.Equal(BuildProblem.TooClose, BuildRules.CheckReach(StructureKind.Outpost, home + new Vector2(30, 0), roads, own));
        var remote = Enumerable.Range(0, 40).SelectMany(x => Enumerable.Range(0, 40).Select(z => new Vector2(x * 5 + 2, z * 5 + 2)))
            .First(place => Vector2.Distance(place, home) > Outposts.Spacing && roads.Points.All(point => Vector2.Distance(point, place) > Outposts.RoadRange + 1));
        Assert.Equal(BuildProblem.NoRoad, BuildRules.CheckReach(StructureKind.Outpost, remote, roads, own));
        Assert.False(simulation.CanBuild(0, StructureKind.Outpost, remote));

        // The buildings of the base do not stand out there. At a finished outpost an aid station may.
        Assert.False(simulation.CanBuild(0, StructureKind.Barracks, rooms[0]));
        operation.Sides[0].Supply = 2000;
        for (var built = 0; built < Outposts.Most; built++)
        {
            var place = Rooms(simulation, 0).First();
            simulation.Submit(0, new BuildCommand([], StructureKind.Outpost, place));
            simulation.Step();
            var raised = operation.Structures.Last();
            Assert.Equal((StructureKind.Outpost, 0), (raised.Kind, raised.Player));
            Assert.True(raised.Point >= 0);
            var beside = raised.Centre + new Vector2(0, raised.Depth / 2f + 6);
            Assert.Equal(BuildProblem.TooFar, BuildRules.Check(simulation.Map, simulation.TakeSnapshot(0), 0, StructureKind.AidStation, beside, false));
            raised.Built = 1;
            Assert.NotEqual(BuildProblem.TooFar, BuildRules.Check(simulation.Map, simulation.TakeSnapshot(0), 0, StructureKind.AidStation, beside, false));
            Assert.Equal(BuildProblem.TooFar, BuildRules.Check(simulation.Map, simulation.TakeSnapshot(0), 0, StructureKind.Barracks, beside, false));
        }
        Assert.Empty(Rooms(simulation, 0));
        Assert.Equal(BuildProblem.TooMany, BuildRules.Check(simulation.Map, simulation.TakeSnapshot(0), 0, StructureKind.Outpost, remote, false));
        // The other one is not held back by that.
        Assert.NotEmpty(Rooms(simulation, 1));
    }

    [Fact]
    public void Lorries_from_the_base_fill_an_outpost_and_then_leave_the_map()
    {
        var (simulation, outpost) = WithOutpost();
        var operation = simulation.World.Operation!;
        var side = operation.Sides[0];
        var roads = SupplyRoads.Of(simulation.Map);
        var edge = roads.Points[side.Entry];
        Assert.True(outpost.IsLinked);
        Assert.Equal(0, outpost.Stock);
        var shown = StateOf(simulation, 0).Structures.Single(structure => structure.Kind == StructureKind.Outpost);
        Assert.True(shown.IsLinked);
        // The other side learns nothing of what is in it.
        outpost.IsKnownTo[1] = true;
        Assert.Equal((0f, false), StateOf(simulation, 1).Structures.Single(structure => structure.Kind == StructureKind.Outpost) is var theirs ? (theirs.Stock, theirs.IsLinked) : default);

        var last = new Dictionary<Truck, Vector2>();
        var before = side.Supply;
        var brought = 0f;
        var income = 0f;
        var seconds = 0;
        for (; seconds < 600 && outpost.Stock < Outposts.Stock; seconds++)
        {
            for (var tick = 0; tick < Simulation.TicksPerSecond; tick++)
            {
                var loads = operation.Trucks.ToDictionary(truck => truck, truck => (truck.Load, truck.Outpost));
                var stock = outpost.Stock;
                var supply = side.Supply;
                simulation.Step();
                brought += outpost.Stock - stock;
                // Whatever lorry is gone from one step to the next was at the edge of the map, and empty.
                foreach (var (truck, place) in last.Where(seen => !operation.Trucks.Contains(seen.Key)).ToList())
                {
                    Assert.True(truck.IsEmpty, "A lorry with its load is gone.");
                    Assert.InRange(Vector2.Distance(place, edge), 0, 2);
                    last.Remove(truck);
                }
                foreach (var truck in operation.Trucks.Where(truck => truck.Player == 0)) last[truck] = truck.Position;
                // What a lorry takes along for the outpost is taken from the side, and nothing else moves.
                foreach (var truck in operation.Trucks.Where(truck => truck.Player == 0 && truck.Outpost >= 0 && loads.GetValueOrDefault(truck).Outpost < 0))
                    Assert.InRange(truck.Load, 1, Outposts.Load);
                income += MathF.Max(0, side.Supply - supply);
            }
            Assert.True(side.Supply >= Outposts.Reserve - 0.01f || side.Supply >= before, "The side is left without its reserve.");
        }
        Assert.Equal(Outposts.Stock, outpost.Stock, 0.01f);
        Assert.Equal(Outposts.Stock, brought, 0.01f);
        Assert.InRange(seconds, 20, 420);
        // Full, it gets no more: the lorries drive off empty as before.
        Run(simulation, 90);
        Assert.Equal(Outposts.Stock, outpost.Stock, 0.01f);
        Assert.DoesNotContain(operation.Trucks, truck => truck.Outpost >= 0);
        Assert.Equal(Outposts.Stock, StateOf(simulation, 0).Structures.Single(structure => structure.Kind == StructureKind.Outpost).Stock, 0.5f);
    }

    [Fact]
    public void Men_at_an_outpost_get_magazines_from_its_stock_until_it_is_empty()
    {
        var (simulation, outpost) = WithOutpost();
        var side = simulation.World.Operation!.Sides[0];
        var riflemen = SquadOf(simulation, 0, SquadType.Rifle);
        // No lorry comes while the side has nothing to send.
        side.Supply = 0;
        outpost.Stock = 5;
        foreach (var man in riflemen.Members) man.Weapon.SpareMagazines = 0;
        Put(simulation, riflemen, outpost.Outside(new Vector2(100, 100), 6));
        Assert.True(simulation.World.Operation.IsSupplied(0, riflemen.Centre));

        var news = new List<NewsEvent>();
        var wasSeen = false;
        for (var tick = 0; tick < 60 * Simulation.TicksPerSecond; tick++)
        {
            simulation.Step();
            wasSeen |= simulation.TakeSnapshot(0).Soldiers.Any(man => man.SquadId == riflemen.Id && man.Gesture == Gesture.Refilling);
            news.AddRange(simulation.Events.OfType<NewsEvent>().Where(told => told.Player == 0));
            side.Supply = 0;
        }
        Assert.True(wasSeen, "Nobody was seen putting a magazine away.");
        Assert.DoesNotContain(simulation.TakeSnapshot(0).Soldiers, man => man.Gesture == Gesture.Refilling);
        Assert.Equal(5 / Rules.MagazineCost, riflemen.Members.Sum(man => man.Weapon.SpareMagazines));
        Assert.Equal(0, outpost.Stock, 0.01f);
        Assert.Single(news, told => told.News == News.OutpostEmpty);
        Assert.False(simulation.World.Operation.Draw(0, riflemen.Centre, Rules.MagazineCost));

        // At the base the same comes out of the supply of the side.
        Put(simulation, riflemen, side.Base.Outside(new Vector2(100, 100), 6));
        side.Supply = 3;
        var had = riflemen.Members.Sum(man => man.Weapon.SpareMagazines);
        for (var tick = 0; tick < 40 * Simulation.TicksPerSecond; tick++)
        {
            // Without what the lorries bring meanwhile.
            var left = side.Supply;
            simulation.Step();
            side.Supply = MathF.Min(side.Supply, left);
        }
        Assert.Equal(had + 3 / Rules.MagazineCost, riflemen.Members.Sum(man => man.Weapon.SpareMagazines));
    }

    [Fact]
    public void A_road_closed_by_the_enemy_cuts_an_outpost_off()
    {
        var (simulation, outpost) = WithOutpost();
        var operation = simulation.World.Operation!;
        var roads = SupplyRoads.Of(simulation.Map);
        var side = operation.Sides[0];
        // Somewhere on the way from the base to the outpost, away from both.
        var way = new List<int>();
        for (var point = side.BasePoint; point != outpost.Point; point = outpost.WaysHere[point]) way.Add(point);
        var block = roads.Points[way[way.Count / 2]];
        var enemy = SquadOf(simulation, 1, SquadType.Rifle);
        Put(simulation, enemy, block);
        simulation.Submit(1, new MoveCommand([enemy.Id], new Order(block, Freedom: Freedom.Tight, FireRule: FireRule.Hold)));

        var news = new List<NewsEvent>();
        for (var tick = 0; tick < 5 * Simulation.TicksPerSecond; tick++)
        {
            simulation.Step();
            news.AddRange(simulation.Events.OfType<NewsEvent>().Where(told => told.Player == 0));
        }
        Assert.False(outpost.IsLinked);
        Assert.Contains(news, told => told.News == News.RoadCut && Vector2.Distance(told.Place, outpost.Centre) < 1);
        Assert.False(StateOf(simulation, 0).Structures.Single(structure => structure.Kind == StructureKind.Outpost).IsLinked);
        Assert.Contains((byte)2, StateOf(simulation, 0).Roads);
        Run(simulation, 120);
        Assert.Equal(0, outpost.Stock);
    }

    [Fact]
    public void An_enemy_alone_at_an_outpost_takes_it_and_what_is_stored_in_it()
    {
        var (simulation, outpost) = WithOutpost();
        var operation = simulation.World.Operation!;
        outpost.Stock = 70;
        var engineers = SquadOf(simulation, 0, SquadType.Engineer);
        var enemy = SquadOf(simulation, 1, SquadType.Rifle);
        var beside = outpost.Outside(new Vector2(100, 100), 5);
        Put(simulation, enemy, beside);
        simulation.Submit(1, new MoveCommand([enemy.Id], new Order(beside, Freedom: Freedom.Tight, FireRule: FireRule.Hold)));
        simulation.Submit(0, new MoveCommand([engineers.Id], new Order(engineers.Centre, Freedom: Freedom.Tight, FireRule: FireRule.Hold)));

        // While its own men stand at it, it holds.
        Run(simulation, Outposts.FallSeconds + 5);
        Assert.Contains(outpost, operation.Structures);

        Put(simulation, engineers, operation.Sides[0].Base.Centre + new Vector2(0, 12));
        simulation.Submit(0, new MoveCommand([engineers.Id], new Order(engineers.Centre, Freedom: Freedom.Tight, FireRule: FireRule.Hold)));
        var theirs = operation.Sides[1].Supply;
        var news = new List<NewsEvent>();
        for (var tick = 0; tick < (Outposts.FallSeconds + 3) * Simulation.TicksPerSecond; tick++)
        {
            var income = operation.Sides[1].Supply;
            simulation.Step();
            news.AddRange(simulation.Events.OfType<NewsEvent>());
            if (operation.Sides[1].Supply - income is > 0 and < 60) theirs += operation.Sides[1].Supply - income;
        }
        Assert.DoesNotContain(outpost, operation.Structures);
        Assert.Equal(theirs + 70, operation.Sides[1].Supply, 0.5f);
        Assert.Contains(news, told => told is { Player: 0, News: News.OutpostLost });
        Assert.Contains(news, told => told is { Player: 1, News: News.OutpostTaken });
        Assert.True(simulation.Map.IsPassable(outpost.Centre));
        Assert.DoesNotContain(StateOf(simulation, 0).Structures, structure => structure.Kind == StructureKind.Outpost);
    }

    [Fact]
    public void A_lorry_on_its_way_to_an_outpost_that_is_blown_up_takes_its_load_back_to_the_base()
    {
        var (simulation, outpost) = WithOutpost();
        var operation = simulation.World.Operation!;
        var side = operation.Sides[0];
        Truck? truck = null;
        for (var tick = 0; tick < 120 * Simulation.TicksPerSecond && truck is null; tick++)
        {
            simulation.Step();
            truck = operation.Trucks.FirstOrDefault(one => one.Outpost == outpost.Id);
        }
        Assert.NotNull(truck);
        Run(simulation, 2);
        var load = truck.Load;

        for (var shell = 0; shell < 6 && operation.Structures.Contains(outpost); shell++) simulation.World.Grenades.Burst(outpost.Centre, Explosive.Shell, 1);
        Assert.DoesNotContain(outpost, operation.Structures);
        Assert.Contains(simulation.Events.OfType<NewsEvent>(), told => told is { Player: 0, News: News.OutpostLost });

        var arrived = false;
        var supply = side.Supply;
        for (var tick = 0; tick < 120 * Simulation.TicksPerSecond && !arrived; tick++)
        {
            supply = side.Supply;
            simulation.Step();
            arrived = truck.IsEmpty;
        }
        Assert.True(arrived, "The lorry never came back.");
        Assert.True(side.Supply >= supply + load - 0.01f, "Its load is lost.");
        Assert.Equal(-1, truck.Outpost);
    }

    private const string Generated = "gen7-400-hilly-0.1.4-0.1-8.medium-medium-medium-1";

    [Fact]
    public void The_computer_sets_up_an_outpost_on_its_way_forward_and_lorries_fill_it()
    {
        var simulation = new Simulation(MapGenerator.Create(MapSettings.FromCode(Generated)!), 1);
        // As in the lesson nobody wins, so that it has the time: left alone it would be through before it needs one.
        simulation.BeginLesson();
        var operation = simulation.World.Operation!;
        var bot = new OperationBot(1, simulation.Map);
        Structure? outpost = null;
        for (var tick = 0; tick < 1500 * Simulation.TicksPerSecond && outpost is not { Stock: > 0 }; tick++)
        {
            foreach (var command in bot.Think(simulation.TakeSnapshot(1))) simulation.Submit(1, command);
            simulation.Step();
            outpost ??= operation.Structures.FirstOrDefault(structure => structure.Kind == StructureKind.Outpost);
        }
        Assert.True(outpost is not null, $"No outpost. Tick {simulation.Tick}, winner {operation.Winner}, squads {string.Join(",", simulation.Squads.Where(q => q.Player == 1).Select(q => q.Type))}, buildings {string.Join(",", operation.Structures.Where(q => q.Player == 1).Select(q => q.Kind))}, sites {string.Join(",", operation.Sites.Select(q => $"{q.Owner}@{Vector2.Distance(q.Position, operation.Sides[1].Base.Centre):0}"))}");
        Assert.Equal(1, outpost.Player);
        Assert.True(outpost.Stock > 0, $"Nothing was brought to it. Built {outpost.Built:0.00}, tick {simulation.Tick}, winner {operation.Winner}.");
        // It stands on the way to the front, not at home.
        Assert.True(Vector2.Distance(outpost.Centre, operation.Sides[1].Base.Centre) > Outposts.Spacing);
    }

    [Fact]
    public void The_computer_sends_a_squad_without_magazines_to_the_outpost_when_that_is_nearer()
    {
        var (simulation, outpost) = WithOutpost();
        var operation = simulation.World.Operation!;
        var home = operation.Sides[0].Base.Centre;
        outpost.Stock = 100;
        var riflemen = SquadOf(simulation, 0, SquadType.Rifle);
        var beyond = outpost.Centre + Vector2.Normalize(outpost.Centre - home) * 45;
        Put(simulation, riflemen, beyond);
        foreach (var man in riflemen.Members) man.Weapon.SpareMagazines = 0;

        var bot = new OperationBot(0, simulation.Map);
        var goal = Vector2.Zero;
        for (var tick = 0; tick < 90 * Simulation.TicksPerSecond; tick++)
        {
            foreach (var command in bot.Think(simulation.TakeSnapshot(0)))
            {
                if (command is MoveCommand move && move.SquadIds.Contains(riflemen.Id) && goal == Vector2.Zero) goal = move.Order.Target;
                simulation.Submit(0, command);
            }
            simulation.Step();
            // The village it stands in hands out the supply of the side as well, so that has to be gone.
            operation.Sides[0].Supply = 0;
        }
        Assert.True(outpost.DistanceTo(goal) < Outposts.Range, $"It sent them to {goal}, the outpost is at {outpost.Centre}, home {home}, they are at {riflemen.Centre} with {riflemen.Members.Sum(man => man.Weapon.SpareMagazines)}.");
        Assert.True(riflemen.Members.Sum(man => man.Weapon.SpareMagazines) >= riflemen.Members.Count * 3, "They were not filled up.");
        Assert.True(outpost.Stock < 100);
    }

    [Fact]
    public void An_outpost_and_the_lorry_on_its_way_to_it_are_saved()
    {
        var (simulation, outpost) = WithOutpost();
        var operation = simulation.World.Operation!;
        var original = new LocalSession(simulation, 0);
        for (var tick = 0; tick < 120 * Simulation.TicksPerSecond && !operation.Trucks.Exists(truck => truck.Outpost == outpost.Id); tick++) original.Advance(Simulation.TickSeconds);
        Assert.Contains(operation.Trucks, truck => truck.Outpost == outpost.Id);

        using var file = new MemoryStream();
        original.Save(file, "Vorposten", new DateTime(2026, 12, 29, 12, 0, 0));
        file.Position = 0;
        var loaded = LocalSession.Load(file).Session;
        for (var tick = 0; tick < 60 * Simulation.TicksPerSecond; tick++)
        {
            original.Advance(Simulation.TickSeconds);
            loaded.Advance(Simulation.TickSeconds);
            Assert.True(Describe(original.Current) == Describe(loaded.Current), $"Different {tick + 1} ticks after loading.");
        }
        var kept = loaded.Current.Operation!.Structures.Single(structure => structure.Kind == StructureKind.Outpost);
        Assert.True(kept is { IsLinked: true, Stock: > 0 }, "The lorry did not arrive in the loaded match.");

        static string Describe(Snapshot snapshot) =>
            JsonSerializer.Serialize(snapshot with { Events = [] }, Json) + JsonSerializer.Serialize(snapshot.Events.Cast<object>(), Json);
    }
}
