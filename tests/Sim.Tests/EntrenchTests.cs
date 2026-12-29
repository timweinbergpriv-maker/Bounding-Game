using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>A whole position on one order: the trench, the roofed way behind it, and where it goes at an outpost.</summary>
public class EntrenchTests
{
    private static readonly WorkValues Rules = Balance.Default.Works;
    private static readonly int Roofs = (int)Rules.Engineering[WorkKind.Dugout].Line + 1;

    private static void Run(Simulation simulation, float seconds)
    {
        for (var i = 0; i < seconds * Simulation.TicksPerSecond; i++) simulation.Step();
    }

    /// <summary>Lets the squad work until it has laid down its spades, and says how long that took.</summary>
    private static int Build(Simulation simulation, Squad squad, Vector2 place)
    {
        simulation.Submit(squad.Player, new ActCommand([squad.Id], Deed.Entrench, place));
        simulation.Step();
        Assert.Equal(Drill.Build, squad.Tactics.Drill);
        var seconds = 0;
        for (; seconds < 900 && squad.Tactics.Drill == Drill.Build; seconds++) Run(simulation, 1);
        Assert.NotEqual(Drill.Build, squad.Tactics.Drill);
        return seconds;
    }

    private static List<WorkState> Done(Simulation simulation, WorkKind kind) =>
        [.. simulation.TakeSnapshot(0).Works.Where(work => work.Kind == kind && work.Progress >= 1)];

    [Fact]
    public void Engineers_dig_a_trench_and_roof_a_way_behind_its_middle()
    {
        var simulation = new Simulation(new GameMap(120, 60), 2);
        var engineers = simulation.AddSquad(0, SquadType.Engineer, new(40, 30), 0);
        var seconds = Build(simulation, engineers, new(60.5f, 30.5f));

        var trench = Done(simulation, WorkKind.Trench);
        var roofs = Done(simulation, WorkKind.Dugout);
        Assert.Equal(Rules.PositionFront + 1, trench.Count);
        Assert.Equal(Roofs, roofs.Count);
        // They came from the west, so the trench runs north to south and the roofed way leads back west.
        Assert.All(trench, work => Assert.Equal(60, work.X));
        Assert.All(roofs, work => Assert.Equal((30, true), (work.Z, work.X is >= 52 and < 60)));
        Assert.InRange(seconds, 150, 300);
        // The builders end up in the trench they dug, where they can see, not under the roof.
        Run(simulation, 15);
        Assert.All(engineers.Members, man => Assert.True(MathF.Abs(man.Position.X - 60.5f) < 1 && !simulation.World.Works.IsDugout(man.Position), $"{man.Position}"));
    }

    [Fact]
    public void A_squad_in_the_position_sits_out_a_shelling_under_its_roofs()
    {
        var simulation = new Simulation(new GameMap(120, 60), 2);
        var engineers = simulation.AddSquad(0, SquadType.Engineer, new(40, 30), 0);
        Build(simulation, engineers, new(60.5f, 30.5f));
        simulation.Submit(0, new MoveCommand([engineers.Id], new Order(new(20, 50), null, null, null, null, null)));
        var rifles = simulation.AddSquad(0, SquadType.Rifle, new(64, 30), 0);
        simulation.Submit(0, new MoveCommand([rifles.Id], new Order(new(60.5f, 30.5f), null, null, null, null, null)));
        Run(simulation, 40);
        Assert.All(rifles.Members, man => Assert.True(simulation.Map.DugAt((int)man.Position.X, (int)man.Position.Y) > 0, $"Not in the trench: {man.Position}"));

        simulation.World.Grenades.Burst(new(92, 30), Explosive.MortarBomb, 1);
        Run(simulation, 8);
        var under = rifles.Members.Count(man => simulation.World.Works.IsDugout(man.Position));
        Assert.Equal(rifles.Members.Count - 1, under);
        Assert.Single(rifles.Members, man => !simulation.World.Works.IsDugout(man.Position) && simulation.Map.DugAt((int)man.Position.X, (int)man.Position.Y) > 0);
    }

    [Fact]
    public void Riflemen_do_not_build_positions()
    {
        var simulation = new Simulation(new GameMap(120, 60), 2);
        var rifles = simulation.AddSquad(0, SquadType.Rifle, new(40, 30), 0);
        simulation.Submit(0, new ActCommand([rifles.Id], Deed.Entrench, new(60, 30)));
        Run(simulation, 1);
        Assert.NotEqual(Drill.Build, rifles.Tactics.Drill);
        Assert.Equal("Das können nur Pioniere", simulation.TakeSnapshot(0).Squads[0].Trouble);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void At_an_outpost_the_position_goes_in_front_of_it(bool isSideNamed)
    {
        var (simulation, outpost) = OutpostTests.WithOutpost();
        var operation = simulation.World.Operation!;
        var engineers = simulation.Squads.First(squad => squad.Player == 0 && squad.Type == SquadType.Engineer);
        var supply = operation.Sides[0].Supply;
        // This outpost has a road to its north and east and a house to its south: only the west has room.
        // A click on the outpost leaves the side to the squad, one beside it names the side.
        Build(simulation, engineers, isSideNamed ? outpost.Centre + new Vector2(-9, 0) : outpost.Centre + new Vector2(1, 1));

        var trench = Done(simulation, WorkKind.Trench);
        var roofs = Done(simulation, WorkKind.Dugout);
        Assert.True(trench.Count + roofs.Count >= (Rules.PositionFront + 1 + Roofs) * 0.7f, $"Only {trench.Count} of trench and {roofs.Count} roofs.");
        Assert.Equal(Roofs, roofs.Count);
        var ahead = new Vector2(-1, 0);
        float Ahead(WorkState work) => Vector2.Dot(new Vector2(work.X + 0.5f, work.Z + 0.5f) - outpost.Centre, ahead);
        float Beside(WorkState work) => MathF.Abs(Vector2.Dot(new Vector2(work.X + 0.5f, work.Z + 0.5f) - outpost.Centre, new Vector2(-ahead.Y, ahead.X)));
        var far = outpost.Width / 2f + Roofs + 2;
        Assert.All(trench, work => Assert.True(MathF.Abs(Ahead(work) - far) <= 1 && Beside(work) <= Rules.PositionFront / 2 + 1, $"Trench at {work.X}, {work.Z}"));
        Assert.All(roofs, work => Assert.True(Ahead(work) > outpost.Width / 2f && Ahead(work) < far && Beside(work) <= 1, $"Roof at {work.X}, {work.Z}"));
        // Only the roofs cost supply. Lorries bring more in the meantime, so it is at most this much less.
        Assert.True(operation.Sides[0].Supply >= supply - roofs.Count * Rules.Engineering[WorkKind.Dugout].Cost - 1);
    }
}
