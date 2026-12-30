using System.Numerics;
using System.Text.Json;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>Trenches and obstacles that stand on the practice ground before the match begins.</summary>
public class SandboxWorksTests
{
    private static GameMap Meadow() => new(200, 200);

    private static Vector2[] Line(float x, float fromZ, float toZ) => [new(x, fromZ), new(x, toZ)];

    /// <summary>One of each kind for the second player, a position and wire for the first.</summary>
    private static SandboxPlan Everything()
    {
        var plan = SandboxPlan.Empty.Add(0, SquadType.Rifle, new(60, 100), 0).Add(1, SquadType.Rifle, new(140, 100), MathF.PI);
        var x = 130f;
        foreach (var kind in Enum.GetValues<WorkKind>()) plan = plan.Build(1, kind, Line(x += 5.2f, 90, 104), MathF.PI);
        return plan.Build(0, WorkKind.Trench, [new(60, 90), new(60, 100), new(66, 106)], 0, hasCoveredWay: true).Build(0, WorkKind.Wire, Line(70, 80, 120), 0);
    }

    [Fact]
    public void Everything_stands_finished_when_the_match_begins_just_as_the_setup_shows_it()
    {
        var plan = Everything();
        var setup = new SandboxSetup(Meadow(), SandboxPlan.Empty);
        foreach (var part in new[] { SandboxPlan.Empty.Build(0, WorkKind.TankTrap, Line(60, 90, 110), 0), plan.Clear(1), plan }) setup.Change(part);
        var match = new Simulation(Meadow(), 3);
        match.BeginSandbox(plan);
        var start = match.TakePicture(0);

        Assert.Equal(start.Works, setup.Current.Works);
        Assert.All(start.Works, work => Assert.Equal(1, work.Progress));
        Assert.Equal(Enum.GetValues<WorkKind>().Order(), start.Works.Where(work => work.Player == 1).Select(work => work.Kind).Distinct().Order());
        Assert.Contains(start.Works, work => work is { Player: 0, Kind: WorkKind.Dugout });
        Assert.Equal(start.Soldiers.Select(man => (man.Player, man.Position, man.Facing)), setup.Current.Soldiers.Select(man => (man.Player, man.Position, man.Facing)));
        for (var cell = 0; cell < 200 * 200; cell++) Assert.Equal(match.Map.Read(cell), setup.Map.Read(cell));
    }

    [Fact]
    public void What_is_taken_away_leaves_nothing_behind()
    {
        var map = Meadow();
        map.Fill(100, 0, 5, 200, Terrain.Road);
        var untouched = Enumerable.Range(0, 200 * 200).Select(map.Read).ToArray();
        var setup = new SandboxSetup(map, SandboxPlan.Empty);
        setup.Change(Everything().Build(0, WorkKind.TankTrap, [new(95, 50), new(110, 50)], 0));
        Assert.NotEmpty(setup.Current.Works);
        Assert.Contains(untouched.Select((state, cell) => state != map.Read(cell)), isChanged => isChanged);

        setup.Change(setup.Plan.Clear(0));
        Assert.All(setup.Current.Works, work => Assert.Equal(1, work.Player));
        setup.Change(setup.Plan.Clear(1));
        Assert.Empty(setup.Current.Works);
        for (var cell = 0; cell < untouched.Length; cell++) Assert.Equal(untouched[cell], map.Read(cell));

        setup.Undo();
        setup.Undo();
        Assert.Contains(setup.Current.Works, work => work.Kind == WorkKind.TankTrap && work.X == 102);
    }

    [Fact]
    public void A_work_is_found_moved_and_turned()
    {
        var setup = new SandboxSetup(Meadow(), SandboxPlan.Empty);
        setup.Change(setup.Plan.Build(0, WorkKind.Trench, Line(60.5f, 90, 110), 0).Build(1, WorkKind.Wire, Line(80.5f, 90, 110), MathF.PI));
        Assert.Equal(1, setup.WorkAt(new(80.6f, 95)));
        Assert.Null(setup.WorkAt(new(70, 95)));

        setup.Change(setup.Plan.ChangeWork(0, work => work.Move(new(10, 0)).Turn(MathF.PI / 2)));
        Assert.Equal(0, setup.WorkAt(new(63, 100)));
        Assert.Equal(0, setup.WorkAt(new(78, 100)));
        Assert.Null(setup.WorkAt(new(70.5f, 95)));
        Assert.Equal(MathF.PI / 2, setup.Plan.Works[0].Facing, 0.001f);

        setup.Change(setup.Plan.RemoveWork(1));
        Assert.Null(setup.WorkAt(new(80.6f, 95)));
        Assert.Single(setup.Plan.Works);
    }

    [Theory]
    [InlineData(WorkKind.Trench)]
    [InlineData(WorkKind.Foxhole)]
    [InlineData(WorkKind.Sandbags)]
    [InlineData(WorkKind.GunNest)]
    public void Who_is_put_at_a_position_stands_in_it(WorkKind kind)
    {
        var plan = SandboxPlan.Empty.Build(0, kind, Line(60.5f, 80, 120), 0).Add(0, SquadType.MachineGun, new(kind == WorkKind.Sandbags ? 59.5f : 60.5f, 100.5f), 0).Add(1, SquadType.Rifle, new(170, 100), MathF.PI);
        var match = new Simulation(Meadow(), 3);
        match.BeginSandbox(plan);
        var squad = match.Squads[0];
        // The arrows under the mouse show the same places, before the squad is put there and while it is chosen.
        var expected = squad.Members.Select(man => match.Map.CellOf(man.Position)).Order();
        var before = new SandboxSetup(Meadow(), plan with { Squads = [] }).PlacesOf(plan.Squads[0]);
        var after = new SandboxSetup(Meadow(), plan).PlacesOf(plan.Squads[0]);
        Assert.Equal(expected, before.Select(match.Map.CellOf).Order());
        Assert.Equal(expected, after.Select(match.Map.CellOf).Order());
        var inPlace = squad.Members.Count(man => kind == WorkKind.Sandbags ? match.Map.IsSnug(man.Position) : match.Map.DugAt((int)man.Position.X, (int)man.Position.Y) > 0);
        Assert.True(inPlace >= (kind == WorkKind.GunNest ? 3 : squad.Members.Count), $"{inPlace} of {squad.Members.Count}");
        Assert.Equal(squad.Members.Count, squad.Members.Select(man => match.Map.CellOf(man.Position)).Distinct().Count());
        if (kind == WorkKind.GunNest) Assert.Contains(squad.Members, man => man.Weapon.Type == WeaponType.MachineGun && match.World.Works.IsNest(match.Map.CellOf(man.Position)));

        var places = squad.Members.Select(man => man.Position).ToList();
        for (var i = 0; i < 20 * Simulation.TicksPerSecond; i++) match.Step();
        Assert.True(squad.Members.Zip(places).Count(pair => Vector2.Distance(pair.First.Position, pair.Second) < 2) >= squad.Members.Count - 1, "They have left their position.");
    }

    [Fact]
    public void The_other_side_does_not_know_of_the_mines()
    {
        var match = new Simulation(Meadow(), 3);
        match.BeginSandbox(SandboxPlan.Empty.Add(0, SquadType.Rifle, new(20, 100), 0).Add(1, SquadType.Rifle, new(180, 100), MathF.PI).Build(1, WorkKind.Mine, Line(100, 80, 120), MathF.PI));
        Assert.NotEmpty(match.TakeSnapshot(1).Works);
        Assert.Empty(match.TakeSnapshot(0).Works);
        Assert.NotEmpty(match.TakePicture(0).Works);
    }

    [Fact]
    public void A_side_takes_only_so_many_works()
    {
        var plan = SandboxPlan.Empty;
        for (var i = 0; i < SandboxPlan.MostWorks + 5; i++) plan = plan.Build(0, WorkKind.Mine, Line(20 + i, 80, 90), 0);
        Assert.Equal(SandboxPlan.MostWorks, plan.Works.Length);
        Assert.True(plan.HasRoomForWork(1));
    }

    [Fact]
    public void Holes_along_a_line_are_as_far_apart_as_men()
    {
        var setup = new SandboxSetup(Meadow(), SandboxPlan.Empty.Build(0, WorkKind.Foxhole, Line(60.5f, 80, 80 + 6 * Balance.Default.Formations.LineSpacing), 0));
        Assert.Equal(7, setup.Current.Works.Length);
    }

    [Fact]
    public void A_plan_with_works_can_be_kept_in_a_file_and_older_files_still_open()
    {
        var json = new JsonSerializerOptions { IncludeFields = true, IgnoreReadOnlyProperties = true };
        var plan = Everything();
        var read = JsonSerializer.Deserialize<SandboxPlan>(JsonSerializer.Serialize(plan, json), json)!;
        Assert.Equal(plan.Works.Select(work => (work.Key, work.Player, work.Kind, work.Facing, work.HasCoveredWay)), read.Works.Select(work => (work.Key, work.Player, work.Kind, work.Facing, work.HasCoveredWay)));
        Assert.Equal(plan.Works.SelectMany(work => work.Path), read.Works.SelectMany(work => work.Path));
        Assert.Empty(JsonSerializer.Deserialize<SandboxPlan>("""{"Squads":[],"Own":0,"Enemy":1}""", json)!.Works);
        Assert.Empty(JsonSerializer.Deserialize<SandboxPlan>("""{"Squads":[],"Works":null}""", json)!.Works);
    }

    [Fact]
    public void A_match_with_works_goes_on_in_the_same_way_after_loading()
    {
        var map = Meadow();
        var plan = Everything() with { Own = SandboxStance.Attack, Enemy = SandboxStance.Hold };
        var match = new Simulation(map, 3);
        match.BeginSandbox(plan);
        var session = new LocalSession(match, 0, SandboxBot.For(map, plan));
        Run(session, 10);
        using var file = new MemoryStream();
        session.Save(file, "Test", new DateTime(2026, 12, 30));
        file.Position = 0;
        var loaded = LocalSession.Load(file).Session;
        Assert.Equal(plan.Works.SelectMany(work => work.Path), loaded.Current.Sandbox!.Plan.Works.SelectMany(work => work.Path));
        Run(session, 20);
        Run(loaded, 20);
        Assert.Equal(session.Current.Soldiers.Select(man => man.Position), loaded.Current.Soldiers.Select(man => man.Position));
        Assert.Equal(session.Current.Works, loaded.Current.Works);

        static void Run(LocalSession session, float seconds)
        {
            for (var i = 0; i < seconds * Simulation.TicksPerSecond; i++) session.Advance(Simulation.TickSeconds);
        }
    }
}
