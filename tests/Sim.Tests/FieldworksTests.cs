using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>Holes, trenches and sandbags: building them, what they are on the map, and what they are worth in a fight.</summary>
public class FieldworksTests
{
    private const int Runs = 40;

    private static void Run(Simulation simulation, float seconds, Action? afterEachStep = null)
    {
        for (var i = 0; i < seconds * Simulation.TicksPerSecond; i++)
        {
            simulation.Step();
            afterEachStep?.Invoke();
        }
    }

    private static List<(int X, int Z)> Dug(GameMap map)
    {
        var cells = new List<(int, int)>();
        for (var z = 0; z < map.Depth; z++)
            for (var x = 0; x < map.Width; x++)
                if (map.DugAt(x, z) > 0) cells.Add((x, z));
        return cells;
    }

    [Fact]
    public void Told_to_dig_in_every_man_digs_a_hole_and_lies_lower_in_it()
    {
        var simulation = new Simulation(new GameMap(120, 60), 2);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(40, 30), 0);
        simulation.Submit(0, new FortifyCommand([squad.Id], WorkKind.Foxhole, new(50, 30), new(50, 30)));

        Run(simulation, 20);
        Assert.Equal(Drill.Build, squad.Tactics.Drill);
        Assert.Contains(simulation.TakeSnapshot(0).Works, work => work is { Kind: WorkKind.Foxhole, Progress: > 0 and < 1 });
        Run(simulation, 100);

        var holes = Dug(simulation.Map);
        Assert.Equal(squad.Members.Count, holes.Count);
        Assert.All(holes, hole => Assert.Equal(Balance.Default.Works.FoxholeDepth, simulation.Map.DugAt(hole.X, hole.Z)));
        Assert.All(simulation.TakeSnapshot(0).Works, work => Assert.Equal(1, work.Progress));
        // Everyone is in a hole of his own, and the picture of the match shows him that much lower.
        Assert.Equal(squad.Members.Count, squad.Members.Select(man => simulation.Map.CellOf(man.Position)).Distinct().Count());
        Assert.All(simulation.TakeSnapshot(0).Soldiers, man => Assert.Equal(-Balance.Default.Works.FoxholeDepth, man.Lift));
        Assert.NotEqual(Drill.Build, squad.Tactics.Drill);
    }

    [Fact]
    public void Pieces_of_trench_dug_one_after_the_other_join_into_one()
    {
        var simulation = new Simulation(new GameMap(120, 60), 2);
        var squad = simulation.AddSquad(0, SquadType.Engineer, new(40, 30), 0);
        simulation.Submit(0, new FortifyCommand([squad.Id], WorkKind.Trench, new(50, 26), new(50, 32)));
        Run(simulation, 150);
        // The second piece starts at the end of the first and runs off at a right angle.
        simulation.Submit(0, new FortifyCommand([squad.Id], WorkKind.Trench, new(50, 32), new(56, 32)));
        Run(simulation, 150);

        var trench = Dug(simulation.Map);
        Assert.Equal(13, trench.Count);
        Assert.All(trench, cell => Assert.Equal(Balance.Default.Works.TrenchDepth, simulation.Map.DugAt(cell.X, cell.Z)));
        // From any piece every other one is reached without leaving the trench.
        var reached = new HashSet<(int, int)> { trench[0] };
        var open = new Queue<(int X, int Z)>([trench[0]]);
        while (open.TryDequeue(out var cell))
            foreach (var next in new[] { (cell.X + 1, cell.Z), (cell.X - 1, cell.Z), (cell.X, cell.Z + 1), (cell.X, cell.Z - 1) })
                if (trench.Contains(next) && reached.Add(next)) open.Enqueue(next);
        Assert.Equal(trench.Count, reached.Count);
        // The men stay in what they have dug.
        Assert.All(squad.Members, man => Assert.True(simulation.Map.DugAt((int)man.Position.X, (int)man.Position.Y) > 0));
    }

    [Fact]
    public void Sandbags_are_stacked_where_nobody_can_dig()
    {
        var map = new GameMap(120, 60);
        map.Fill(0, 28, 120, 5, Terrain.Road);
        var simulation = new Simulation(map, 2);
        var squad = simulation.AddSquad(0, SquadType.Engineer, new(40, 30), 0);
        simulation.Submit(0, new FortifyCommand([squad.Id], WorkKind.Trench, new(50, 28), new(50, 32)));
        Run(simulation, 60);
        Assert.Empty(Dug(map));

        simulation.Submit(0, new FortifyCommand([squad.Id], WorkKind.Sandbags, new(50, 28), new(50, 32)));
        Run(simulation, 90);
        for (var z = 28; z <= 32; z++) Assert.Equal(Terrain.Sandbags, map[50, z]);
        // Behind them a man who kneels is covered from the front and from nowhere else.
        var world = squad.Members[0].World;
        Assert.True(world.Cover.Protection(map.Index(49, 30), new Vector2(1, 0), Stance.Kneeling) >= 60);
        Assert.Equal(0, world.Cover.Protection(map.Index(49, 30), new Vector2(-1, 0), Stance.Kneeling));
    }

    [Fact]
    public void The_enemy_knows_of_earthworks_only_once_he_has_seen_them()
    {
        // A thick hedge stands between the diggers and two enemies who wait behind it.
        var map = new GameMap(200, 60);
        map.Fill(100, 0, 2, 60, Terrain.Hedge);
        var simulation = new Simulation(map, 2);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(70, 30), 0);
        var enemy = simulation.AddSquad(1, SquadType.Medic, new(125, 30), MathF.PI);
        simulation.Submit(0, new FortifyCommand([squad.Id], WorkKind.Foxhole, new(80, 30), new(80, 30)));
        Run(simulation, 120);
        Assert.Equal(squad.Members.Count, simulation.TakeSnapshot(0).Works.Count(work => work.Progress == 1));
        Assert.Empty(simulation.TakeSnapshot(1).Works);

        // The holes stay when the squad leaves, and still nobody on the other side knows of them.
        simulation.Submit(0, new MoveCommand([squad.Id], new Order(new(10, 30), MathF.PI, Formation.Line, Approach.Fast)));
        Run(simulation, 40);
        Assert.Empty(simulation.TakeSnapshot(1).Works);

        simulation.Submit(1, new MoveCommand([enemy.Id], new Order(new(90, 30), MathF.PI, Formation.Line)));
        Run(simulation, 60);
        Assert.Contains(simulation.TakeSnapshot(1).Works, work => work is { X: 80, Kind: WorkKind.Foxhole, Progress: 1 });
    }

    [Fact]
    public void Under_fire_half_of_the_squad_covers_and_the_others_work_on()
    {
        var done = 0;
        var covered = 0;
        var kept = 0;
        for (uint seed = 1; seed <= 10; seed++)
        {
            var simulation = new Simulation(new GameMap(200, 60), seed);
            var squad = simulation.AddSquad(0, SquadType.Rifle, new(40, 30), 0);
            simulation.Submit(0, new FortifyCommand([squad.Id], WorkKind.Trench, new(40, 24), new(40, 36)));
            Run(simulation, 15);
            Assert.Contains(squad.Members, man => man.Action is DigAction);

            // A few riflemen far off: enough to be shot at, not enough to be driven off.
            var enemy = simulation.AddSquad(1, SquadType.Medic, new(170, 30), MathF.PI);
            var (digging, firing) = (0, 0);
            Run(simulation, 60, () =>
            {
                if (!squad.IsUnderFire(5)) return;
                if (squad.Members.Any(man => man.Action is DigAction)) digging++;
                if (squad.Members.Any(man => squad.Tactics.CoversWork(man) && man.Action is FireAction)) firing++;
            });
            if (digging > 0 && firing > 0) covered++;
            // The order is still there for the player to see, whatever the fire did to the squad.
            if (squad.Tactics.Drill == Drill.Build || Dug(simulation.Map).Count >= 13) kept++;

            foreach (var man in enemy.Members) simulation.World.Combat.Strike(man, Wound.Dead);
            Run(simulation, 240, () => { });
            if (Dug(simulation.Map).Count >= 13 && squad.Tactics.Drill != Drill.Build) done++;
        }
        Assert.True(covered >= 7, $"Dug and covered at the same time in only {covered} of 10.");
        Assert.True(kept >= 9, $"The order was still standing in only {kept} of 10.");
        Assert.True(done >= 8, $"The trench was finished in only {done} of 10.");
    }

    [Fact]
    public void One_man_who_has_lost_his_nerve_does_not_keep_the_others_from_the_work()
    {
        var simulation = new Simulation(new GameMap(200, 60), 3);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(40, 30), 0);
        simulation.Submit(0, new FortifyCommand([squad.Id], WorkKind.Trench, new(40, 24), new(40, 36)));
        Run(simulation, 10);
        // Shots from nowhere, then quiet.
        squad.NoteIncoming();
        Run(simulation, 2);
        Assert.True(squad.Tactics.HasWorkWaiting);
        var coward = squad.Members[^1];
        Run(simulation, 60, () => { coward.Condition.ChangeMorale(-100); });
        Assert.Equal(Spirit.Broken, coward.Condition.Spirit);
        Assert.False(squad.Tactics.HasWorkWaiting);
        Assert.Contains(squad.Members, man => man != coward && man.Action is DigAction);
        Assert.Null(squad.Tactics.WorkOf(coward));
    }

    [Fact]
    public void Shots_that_hit_nobody_and_come_from_nowhere_do_not_stop_the_work_for_good()
    {
        var simulation = new Simulation(new GameMap(200, 60), 3);
        var squad = simulation.AddSquad(0, SquadType.Mortar, new(40, 30), 0);
        simulation.Submit(0, new FortifyCommand([squad.Id], WorkKind.Trench, new(40, 24), new(40, 36)));
        Run(simulation, 5);
        var working = 0;
        Run(simulation, 120, () =>
        {
            if (simulation.Tick % (5 * Simulation.TicksPerSecond) == 0) squad.NoteIncoming();
            if (!squad.Tactics.HasWorkWaiting) working++;
        });
        Assert.True(working > 80 * Simulation.TicksPerSecond, $"At work for only {working / Simulation.TicksPerSecond} s of 120.");
    }

    [Fact]
    public void Driven_from_its_work_the_squad_goes_back_to_it_when_the_fight_is_over()
    {
        var done = 0;
        for (uint seed = 1; seed <= 10; seed++)
        {
            var simulation = new Simulation(new GameMap(200, 60), seed);
            var squad = simulation.AddSquad(0, SquadType.Rifle, new(40, 30), 0);
            simulation.Submit(0, new FortifyCommand([squad.Id], WorkKind.Trench, new(40, 24), new(40, 36)));
            Run(simulation, 10);

            // A machine gun at close range: nobody works under that.
            var gun = simulation.AddSquad(1, SquadType.MachineGun, new(100, 30), MathF.PI);
            Run(simulation, 30);
            foreach (var man in gun.Members) simulation.World.Combat.Strike(man, Wound.Dead);
            Run(simulation, 300);
            var left = squad.Members.Count(man => man.Condition is { IsConscious: true, Wound: < Wound.Severe });
            // Finished, or still at it with the few who are left.
            if (left == 0 || (Dug(simulation.Map).Count >= 13 && squad.Tactics.Drill != Drill.Build)
                || (left <= 3 && squad.Tactics.Drill == Drill.Build && squad.Members.Any(man => man.Action is DigAction))) done++;
        }
        Assert.True(done >= 8, $"The trench was finished in only {done} of 10.");
    }

    [Fact]
    public void A_new_order_ends_the_work_for_good()
    {
        var simulation = new Simulation(new GameMap(200, 60), 4);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(40, 30), 0);
        simulation.Submit(0, new FortifyCommand([squad.Id], WorkKind.Trench, new(40, 24), new(40, 36)));
        Run(simulation, 10);
        simulation.Submit(0, new MoveCommand([squad.Id], new Order(new(70, 30), null, null, null, null, null)));
        Run(simulation, 90);
        Assert.NotEqual(Drill.Build, squad.Tactics.Drill);
        Assert.DoesNotContain(Dug(simulation.Map), cell => cell.X is 40 or 41);
        Assert.All(squad.Members, man => Assert.True(man.Position.X > 60, $"Stayed behind at {man.Position}"));
    }

    [Fact]
    public void Told_to_dig_right_after_a_fight_the_squad_does_it()
    {
        var simulation = new Simulation(new GameMap(160, 60), 4);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(40, 30), 0);
        // The last shots have just fallen, and a man has gone off to cover.
        squad.NoteIncoming();
        Run(simulation, 1);
        simulation.Submit(0, new FortifyCommand([squad.Id], WorkKind.Foxhole, new(60, 30), new(60, 30)));
        Run(simulation, 5);
        Assert.Equal(Drill.Build, squad.Tactics.Drill);
        var stray = squad.Members[^1];
        stray.Receive(new(45, 45), 0);
        Run(simulation, 120);
        Assert.Equal(squad.Members.Count, Dug(simulation.Map).Count);
        Assert.All(squad.Members, man => Assert.True(simulation.Map.DugAt((int)MathF.Floor(man.Position.X), (int)MathF.Floor(man.Position.Y)) > 0));
    }

    [Fact]
    public void An_enemy_in_view_is_seen_digging_and_nothing_more_is_told_of_him()
    {
        var simulation = new Simulation(new GameMap(160, 60), 4);
        var diggers = simulation.AddSquad(0, SquadType.Rifle, new(40, 30), 0);
        var watchers = simulation.AddSquad(1, SquadType.Rifle, new(100, 30), MathF.PI);
        // Nobody fires, so that the spades stay in the hands.
        simulation.Submit(0, new ConductCommand([diggers.Id], FireRule: FireRule.Hold));
        simulation.Submit(1, new ConductCommand([watchers.Id], FireRule: FireRule.Hold));
        simulation.Submit(0, new FortifyCommand([diggers.Id], WorkKind.Foxhole, new(40, 30), new(40, 30)));
        var seenDigging = 0;
        Run(simulation, 40, () =>
        {
            foreach (var man in simulation.TakeSnapshot(1).Soldiers.Where(man => man.Player == 0))
            {
                Assert.Null(man.Details);
                if (man.Gesture == Gesture.Digging) seenDigging++;
            }
        });
        Assert.True(seenDigging > 0);
        // His own side sees the same of him.
        Assert.All(simulation.TakeSnapshot(0).Soldiers.Where(man => man.Player == 0),
            man => Assert.Equal(man.Details!.Action == ActionKind.Dig, man.Gesture == Gesture.Digging));
    }

    /// <summary>
    /// A rifle squad that two squads attack across open ground. It has had two and a half minutes
    /// before, to dig what it is told, or nothing.
    /// </summary>
    private static Simulation Position(uint seed, WorkKind? work)
    {
        var simulation = new Simulation(new GameMap(160, 60), seed);
        var defenders = simulation.AddSquad(1, SquadType.Rifle, new(120, 30), MathF.PI);
        if (work == WorkKind.Trench) simulation.Submit(1, new FortifyCommand([defenders.Id], WorkKind.Trench, new(120, 24), new(120, 36)));
        if (work == WorkKind.Foxhole) simulation.Submit(1, new FortifyCommand([defenders.Id], WorkKind.Foxhole, new(120, 20), new(120, 40)));
        Run(simulation, 150);
        int[] attackers = [simulation.AddSquad(0, SquadType.Rifle, new(15, 16), 0).Id, simulation.AddSquad(0, SquadType.Rifle, new(15, 30), 0).Id];
        simulation.Submit(0, new MoveCommand(attackers, new Order(new(120, 30), 0, Formation.Line, Approach.Careful)));
        return simulation;
    }

    private static int Held(WorkKind? work)
    {
        var held = 0;
        Parallel.For(0, Runs, seed =>
        {
            var simulation = Position((uint)seed + 1, work);
            Run(simulation, 300);
            var steady = simulation.Soldiers.Count(man => man.Squad.Player == 1 && man.Condition is { IsConscious: true, Spirit: not Spirit.Broken });
            var enemiesClose = simulation.Soldiers.Count(man => man.Squad.Player == 0 && man.Condition.IsConscious && man.Position.X > 105);
            if (steady >= 3 && enemiesClose == 0) Interlocked.Increment(ref held);
        });
        return held;
    }

    [Fact]
    public void A_trench_turns_a_fight_that_is_lost_without_it()
    {
        int open = Held(null), trench = Held(WorkKind.Trench), holes = Held(WorkKind.Foxhole);
        var result = $"Of {Runs} positions held: {open} in the open, {trench} in a trench, {holes} in holes.";
        // Twice as many attackers win in the open. Dug in, the defenders mostly hold.
        Assert.True(open < Runs / 2, result);
        Assert.True(trench > Runs / 2 && trench >= open + Runs / 4, result);
        Assert.True(holes > Runs / 2 && holes >= open + Runs / 4, result);
    }
}
