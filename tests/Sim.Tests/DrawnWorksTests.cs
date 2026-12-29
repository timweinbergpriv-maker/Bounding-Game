using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>Works along a line that the player has drawn: how long they get, where they bend and which way they look.</summary>
public class DrawnWorksTests
{
    private static readonly WorkValues Rules = Balance.Default.Works;

    private static void Run(Simulation simulation, float seconds)
    {
        for (var i = 0; i < seconds * Simulation.TicksPerSecond; i++) simulation.Step();
    }

    private static List<WorkState> Finish(Simulation simulation, int seconds, params Squad[] squads)
    {
        simulation.Step();
        Assert.All(squads, squad => Assert.Equal(Drill.Build, squad.Tactics.Drill));
        for (var second = 0; second < seconds && squads.Any(squad => squad.Tactics.Drill == Drill.Build); second++) Run(simulation, 1);
        Assert.All(squads, squad => Assert.NotEqual(Drill.Build, squad.Tactics.Drill));
        return [.. simulation.TakeSnapshot(0).Works.Where(work => work.Progress >= 1)];
    }

    private static Vector2 Place(WorkState work) => new(work.X + 0.5f, work.Z + 0.5f);

    private static bool IsWithoutGap(List<WorkState> works) => works.TrueForAll(work =>
        works.Exists(other => other != work && Math.Abs(other.X - work.X) <= 1 && Math.Abs(other.Z - work.Z) <= 1));

    [Theory]
    [InlineData(WorkKind.Trench, 0)]
    [InlineData(WorkKind.Trench, 0.4f)]
    [InlineData(WorkKind.Sandbags, 0.8f)]
    [InlineData(WorkKind.Wire, 1.2f)]
    [InlineData(WorkKind.Wire, 2.7f)]
    [InlineData(WorkKind.Dugout, 0.6f)]
    public void A_line_is_built_as_long_and_in_the_direction_it_was_drawn(WorkKind kind, float angle)
    {
        var simulation = new Simulation(new GameMap(120, 80), 2);
        var engineers = simulation.AddSquad(0, SquadType.Engineer, new(30, 40), 0);
        Vector2 from = new(60.5f, 40.5f), to = from + Formations.Direction(angle) * 22;
        simulation.Submit(0, new FortifyCommand([engineers.Id], kind, from, to));
        var works = Finish(simulation, 900, engineers);
        Assert.All(works, work => Assert.Equal(kind, work.Kind));
        Assert.True(IsWithoutGap(works));
        foreach (var end in new[] { from, to }) Assert.True(works.Min(work => Vector2.Distance(Place(work), end)) < 1);
        // Nothing beside the line.
        var normal = Formations.Direction(angle + MathF.PI / 2);
        Assert.All(works, work => Assert.True(MathF.Abs(Vector2.Dot(Place(work) - from, normal)) < 1));
    }

    [Theory]
    [InlineData(WorkKind.Trench)]
    [InlineData(WorkKind.Sandbags)]
    [InlineData(WorkKind.Wire)]
    public void A_line_may_bend(WorkKind kind)
    {
        var simulation = new Simulation(new GameMap(120, 80), 2);
        var engineers = simulation.AddSquad(0, SquadType.Engineer, new(30, 40), 0);
        Vector2[] path = [new(60.5f, 30.5f), new(68.5f, 36.5f), new(68.5f, 48.5f), new(58.5f, 52.5f)];
        simulation.Submit(0, new FortifyCommand([engineers.Id], kind, path[0], path[^1], Bends: path[1..^1]));
        var works = Finish(simulation, 900, engineers);
        Assert.True(IsWithoutGap(works));
        Assert.All(path, corner => Assert.True(works.Min(work => Vector2.Distance(Place(work), corner)) < 1.5f));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(MathF.PI)]
    public void The_men_look_the_way_the_player_has_chosen(float facing)
    {
        var simulation = new Simulation(new GameMap(120, 80), 2);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(30, 40), 0);
        simulation.Submit(0, new FortifyCommand([squad.Id], WorkKind.Sandbags, new(60.5f, 36.5f), new(60.5f, 44.5f), facing));
        Finish(simulation, 600, squad);
        Run(simulation, 20);
        var ahead = Formations.Direction(facing);
        Assert.All(squad.Members, man => Assert.True(Vector2.Dot(man.Position - new Vector2(60.5f, 40.5f), ahead) < 0, $"{man.Position}"));
        // Some of them keep an eye on the sides and the rear, but the squad as a whole looks ahead.
        Assert.True(Vector2.Dot(Formations.Direction(squad.OrderFacing), ahead) > 0.99f);
    }

    [Fact]
    public void Two_squads_share_a_line()
    {
        var simulation = new Simulation(new GameMap(120, 80), 2);
        var south = simulation.AddSquad(0, SquadType.Rifle, new(40, 60), 0);
        var north = simulation.AddSquad(0, SquadType.Rifle, new(40, 20), 0);
        simulation.Submit(0, new FortifyCommand([south.Id, north.Id], WorkKind.Foxhole, new(60.5f, 20.5f), new(60.5f, 60.5f), 0));
        var holes = Finish(simulation, 300, south, north);
        Assert.Equal(south.Members.Count + north.Members.Count, holes.Count);
        Run(simulation, 20);
        Assert.True(north.Members.Max(man => man.Position.Y) < south.Members.Min(man => man.Position.Y));
    }

    [Fact]
    public void A_line_ends_where_one_order_does()
    {
        var simulation = new Simulation(new GameMap(200, 80), 2);
        var engineers = simulation.AddSquad(0, SquadType.Engineer, new(30, 40), 0);
        simulation.Submit(0, new FortifyCommand([engineers.Id], WorkKind.Wire, new(40.5f, 40.5f), new(180.5f, 40.5f)));
        Assert.Equal(Rules.LongestLine + 1, Finish(simulation, 900, engineers).Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(MathF.PI / 4)]
    [InlineData(MathF.PI / 2)]
    [InlineData(2.4f)]
    public void A_nest_looks_where_it_was_told_to(float facing)
    {
        var simulation = new Simulation(new GameMap(120, 80), 2);
        var engineers = simulation.AddSquad(0, SquadType.Engineer, new(40, 40), 0);
        var across = Formations.Right(facing);
        Vector2 place = new(60.9f, 40.1f);
        simulation.Submit(0, new FortifyCommand([engineers.Id], WorkKind.GunNest, place - across, place + across, facing));
        var works = Finish(simulation, 300, engineers);
        Assert.Equal(3, works.Count);
        Assert.Contains(works, work => (work.X, work.Z) == (60, 40));
        Assert.All(works, work => Assert.True(MathF.Abs(Vector2.Dot(Place(work) - new Vector2(60.5f, 40.5f), Formations.Direction(facing))) < 0.6f));

        // The crew of a gun takes it, whichever way it lies.
        simulation.Submit(0, new MoveCommand([engineers.Id], new Order(new(30, 60))));
        Run(simulation, 15);
        var gun = simulation.AddSquad(0, SquadType.MachineGun, new(45, 35), 0);
        simulation.Submit(0, new MoveCommand([gun.Id], new Order(new(60.5f, 40.5f))));
        Run(simulation, 60);
        Assert.All(gun.Members, man => Assert.True(simulation.World.Works.IsNest(simulation.Map.CellOf(man.Position)), $"{man.Position}"));
    }

    [Fact]
    public void Behind_the_middle_of_a_drawn_trench_goes_a_covered_way()
    {
        var simulation = new Simulation(new GameMap(120, 80), 2);
        var engineers = simulation.AddSquad(0, SquadType.Engineer, new(30, 40), 0);
        // It looks back to where they come from, askew.
        const float facing = 2.6f;
        Vector2 middle = new(60.5f, 40.5f), half = Formations.Right(facing) * 6;
        simulation.Submit(0, new FortifyCommand([engineers.Id], WorkKind.Trench, middle - half, middle + half, facing, HasCoveredWay: true));
        var works = Finish(simulation, 900, engineers);
        var roofs = works.Where(work => work.Kind == WorkKind.Dugout).ToList();
        Assert.InRange(roofs.Count, 7, 8);
        Assert.All(roofs, roof => Assert.True(Vector2.Dot(Place(roof) - middle, Formations.Direction(facing)) < 0));
        Assert.True(works.Count(work => work.Kind == WorkKind.Trench) >= 9);
        Assert.True(IsWithoutGap(works));
    }

    [Fact]
    public void Riflemen_are_told_that_a_covered_way_is_not_for_them()
    {
        var simulation = new Simulation(new GameMap(120, 80), 2);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(30, 40), 0);
        simulation.Submit(0, new FortifyCommand([squad.Id], WorkKind.Trench, new(40, 40), new(40, 50), HasCoveredWay: true));
        simulation.Step();
        Assert.NotEqual(Drill.Build, squad.Tactics.Drill);
        Assert.NotNull(squad.Reasons.Refusal);
    }

    [Fact]
    public void A_drawn_line_survives_the_way_over_the_network_and_nonsense_does_nothing()
    {
        var options = new System.Text.Json.JsonSerializerOptions { IncludeFields = true };
        Command drawn = new FortifyCommand([1], WorkKind.Wire, new(1, 2), new(3, 4), 0.5f, [new(5, 6)], true);
        var back = (FortifyCommand)System.Text.Json.JsonSerializer.Deserialize<Command>(System.Text.Json.JsonSerializer.Serialize(drawn, options), options)!;
        Assert.Equal([new(1, 2), new(5, 6), new(3, 4)], back.Path);
        Assert.Equal((0.5f, true), (back.Facing, back.HasCoveredWay));
        // As it was sent before lines could be drawn.
        var old = (FortifyCommand)System.Text.Json.JsonSerializer.Deserialize<Command>("""{"type":"fortify","SquadIds":[1],"Kind":1,"From":{"X":1,"Y":2},"To":{"X":3,"Y":4}}""", options)!;
        Assert.Equal((2, null), (old.Path.Length, old.Facing));

        var simulation = new Simulation(new GameMap(120, 80), 2);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(30, 40), 0);
        simulation.Submit(0, new FortifyCommand([squad.Id], WorkKind.Trench, new(40, 40), new(40, 50), float.NaN));
        simulation.Submit(0, new FortifyCommand([squad.Id], WorkKind.Trench, new(40, 40), new(40, 50), Bends: [new(float.PositiveInfinity, 1)]));
        simulation.Submit(0, new FortifyCommand([squad.Id], WorkKind.Trench, new(40, 40), new(40, 50), Bends: new Vector2[500]));
        Run(simulation, 2);
        Assert.NotEqual(Drill.Build, squad.Tactics.Drill);
    }
}
