using System.Numerics;
using Bounding.Sim;
using Xunit.Abstractions;

namespace Bounding.Tests;

/// <summary>Missions drawn on the map: the squads around take them on and work out the rest among themselves.</summary>
public class DrawnMissionTests(ITestOutputHelper output)
{
    private const int Runs = 100;

    private static void Run(Simulation simulation, float seconds)
    {
        for (var i = 0; i < seconds * Simulation.TicksPerSecond; i++) simulation.Step();
    }

    private static bool IsBeaten(Squad squad) => squad.Fit.All(m => m.Condition.Spirit == Spirit.Broken);

    private static MissionState Only(Simulation simulation, int player = 0) => Assert.Single(simulation.TakeSnapshot(player).Missions);

    private static MissionRole RoleOf(MissionState mission, Squad squad) => mission.Tasks.Single(task => task.SquadId == squad.Id).Role;

    /// <summary>The squad was told to look that way and does, though some of its men always watch the sides and the rear.</summary>
    private static bool LooksTo(Squad squad, float facing) =>
        MathF.Abs(DrawnMission.Turn(squad.OrderFacing, facing)) < 0.3f && squad.Fit.Any(man => MathF.Abs(DrawnMission.Turn(man.Facing, facing)) < 1.2f);

    private static float DistanceToLine(Vector2 point, Vector2 from, Vector2 to)
    {
        var along = Math.Clamp(Vector2.Dot(point - from, to - from) / Vector2.DistanceSquared(from, to), 0, 1);
        return Vector2.Distance(point, Vector2.Lerp(from, to, along));
    }

    /// <summary>An open field with four rifle squads, a machine gun and medics waiting on the left.</summary>
    private static (Simulation Simulation, Squad[] Rifles, Squad Gun, Squad Medics) Field(uint seed = 1)
    {
        var simulation = new Simulation(new GameMap(240, 140), seed);
        Squad[] rifles = [.. Enumerable.Range(0, 4).Select(i => simulation.AddSquad(0, SquadType.Rifle, new(40, 30 + i * 18), 0))];
        var gun = simulation.AddSquad(0, SquadType.MachineGun, new(30, 60), 0);
        var medics = simulation.AddSquad(0, SquadType.Medic, new(30, 80), 0);
        return (simulation, rifles, gun, medics);
    }

    private static readonly Vector2 LineStart = new(100, 35), LineEnd = new(108, 95);

    [Fact]
    public void Free_squads_around_take_on_a_line_and_stand_along_it_facing_away_from_where_they_came()
    {
        var (simulation, rifles, gun, medics) = Field();
        simulation.Submit(0, new SetMissionCommand([], 1, MissionKind.HoldLine, [LineStart, LineEnd]));
        Run(simulation, 100);

        var mission = Only(simulation);
        Assert.Equal("Linie steht", mission.Status);
        Assert.Equal([LineStart, LineEnd], mission.Points);
        // Nobody was named, and the line is too short for everyone: the gun and two rifle squads hold it.
        var holders = mission.Tasks.Where(task => task.Role == MissionRole.Hold).ToList();
        Assert.Equal(3, holders.Count);
        Assert.Equal(MissionRole.Hold, RoleOf(mission, gun));
        Assert.Equal(MissionRole.Aid, RoleOf(mission, medics));
        Assert.Equal(2, rifles.Count(squad => mission.Tasks.All(task => task.SquadId != squad.Id)));
        foreach (var task in holders)
        {
            var squad = simulation.Squads[task.SquadId];
            Assert.True(DistanceToLine(DrawnMission.CentreOf(squad), LineStart, LineEnd) < 6, $"Squad {squad.Id} stands {DistanceToLine(DrawnMission.CentreOf(squad), LineStart, LineEnd):0} m off the line.");
            Assert.True(LooksTo(squad, mission.Facing), $"Squad {squad.Id} looks the wrong way.");
        }
        // They share the line instead of standing in a heap.
        var along = holders.Select(task => Vector2.Dot(task.Place - LineStart, Vector2.Normalize(LineEnd - LineStart))).Order().ToList();
        Assert.True(along[1] - along[0] > 12 && along[2] - along[1] > 12, $"Places along the line: {string.Join(", ", along.Select(a => a.ToString("0")))}");
        // The front is the side they did not come from, and the medics wait behind it.
        Assert.True(MathF.Cos(mission.Facing) > 0.9f, $"Facing {mission.Facing:0.00}");
        Assert.True(DrawnMission.CentreOf(medics).X < 95);
    }

    [Fact]
    public void When_a_squad_of_the_line_is_lost_another_one_is_called_and_the_line_closes()
    {
        var (simulation, rifles, gun, _) = Field();
        simulation.Submit(0, new SetMissionCommand([], 1, MissionKind.HoldLine, [LineStart, LineEnd]));
        Run(simulation, 100);
        var before = Only(simulation);
        var spare = rifles.Where(squad => before.Tasks.All(task => task.SquadId != squad.Id)).ToList();
        var lost = rifles.First(squad => !spare.Contains(squad));

        foreach (var man in lost.Members.ToList()) simulation.World.Combat.Strike(man, Wound.Dead);
        Run(simulation, 100);

        var after = Only(simulation);
        Assert.DoesNotContain(after.Tasks, task => task.SquadId == lost.Id);
        var called = Assert.Single(spare, squad => after.Tasks.Any(task => task.SquadId == squad.Id));
        Assert.Equal(MissionRole.Hold, RoleOf(after, called));
        Assert.Equal(MissionRole.Hold, RoleOf(after, gun));
        Assert.Equal("Linie steht", after.Status);
        Assert.True(DistanceToLine(DrawnMission.CentreOf(called), LineStart, LineEnd) < 6);
    }

    [Fact]
    public void A_direct_order_takes_a_squad_out_of_its_mission_until_the_player_sends_it_back()
    {
        var (simulation, rifles, _, _) = Field();
        simulation.Submit(0, new SetMissionCommand([], 1, MissionKind.HoldLine, [LineStart, LineEnd]));
        Run(simulation, 30);
        var mine = rifles.First(squad => Only(simulation).Tasks.Any(task => task.SquadId == squad.Id));

        simulation.Submit(0, new MoveCommand([mine.Id], new Order(new(60, 120), null, Formation.Line, Approach.Fast)));
        Run(simulation, 90);
        // It went where it was told, stays there, and somebody else took its place in the line.
        Assert.DoesNotContain(Only(simulation).Tasks, task => task.SquadId == mine.Id);
        Assert.True(Vector2.Distance(DrawnMission.CentreOf(mine), new(60, 120)) < 8);
        Assert.Equal(3, Only(simulation).Tasks.Count(task => task.Role == MissionRole.Hold));

        simulation.Submit(0, new JoinMissionCommand([mine.Id], 1));
        Run(simulation, 2);
        Assert.Contains(Only(simulation).Tasks, task => task.SquadId == mine.Id);
    }

    [Fact]
    public void A_mission_can_be_redrawn_and_removed()
    {
        var (simulation, _, _, _) = Field();
        simulation.Submit(0, new SetMissionCommand([], 1, MissionKind.HoldLine, [LineStart, LineEnd]));
        Run(simulation, 100);

        // The same mission, drawn anew further on.
        Vector2 from = new(150, 40), to = new(150, 100);
        simulation.Submit(0, new SetMissionCommand([], 1, MissionKind.HoldLine, [from, to]));
        Run(simulation, 100);
        var moved = Only(simulation);
        Assert.Equal("Linie steht", moved.Status);
        var holders = moved.Tasks.Where(task => task.Role == MissionRole.Hold).Select(task => simulation.Squads[task.SquadId]).ToList();
        Assert.All(holders, squad => Assert.True(DistanceToLine(DrawnMission.CentreOf(squad), from, to) < 6));

        // Turned round, the same line looks the other way, and so do the men.
        simulation.Submit(0, new SetMissionCommand([], 1, MissionKind.HoldLine, [from, to], 0, moved.Facing + MathF.PI));
        Run(simulation, 60);
        var turned = Only(simulation);
        Assert.True(MathF.Abs(DrawnMission.Turn(turned.Facing, moved.Facing + MathF.PI)) < 0.01f, $"Facing {turned.Facing:0.00} after {moved.Facing:0.00}");
        Assert.All(holders, squad => Assert.True(LooksTo(squad, turned.Facing)));

        // Another kind under the same number takes its place and keeps the squads.
        simulation.Submit(0, new SetMissionCommand([], 1, MissionKind.SecureArea, [new(150, 70)], 25));
        Run(simulation, 1);
        var area = Only(simulation);
        Assert.Equal(MissionKind.SecureArea, area.Kind);
        Assert.All(holders, squad => Assert.Contains(area.Tasks, task => task.SquadId == squad.Id));

        simulation.Submit(0, new RemoveMissionCommand(1));
        Run(simulation, 3);
        Assert.Empty(simulation.TakeSnapshot(0).Missions);
        Assert.All(holders, squad => Assert.All(squad.Fit, man => Assert.True(man.Velocity.Length() < 0.1f)));
        var places = holders.Select(DrawnMission.CentreOf).ToList();
        Run(simulation, 30);
        Assert.Equal(places, holders.Select(DrawnMission.CentreOf));
    }

    [Fact]
    public void An_area_is_secured_all_round()
    {
        var (simulation, _, gun, medics) = Field();
        Vector2 centre = new(120, 70);
        simulation.Submit(0, new SetMissionCommand([], 3, MissionKind.SecureArea, [centre], 25));
        Run(simulation, 120);

        var mission = Only(simulation);
        Assert.Equal("Bereich gesichert", mission.Status);
        var ring = mission.Tasks.Where(task => task.Role == MissionRole.Hold).ToList();
        Assert.True(ring.Count >= 3, $"{ring.Count} squads on the ring.");
        Assert.Equal(MissionRole.Hold, RoleOf(mission, gun));
        Assert.Equal(MissionRole.Aid, RoleOf(mission, medics));
        Assert.True(Vector2.Distance(DrawnMission.CentreOf(medics), centre) < 8);
        foreach (var task in ring)
        {
            var squad = simulation.Squads[task.SquadId];
            var out_ = DrawnMission.CentreOf(squad) - centre;
            Assert.InRange(out_.Length(), 10, 25);
            Assert.True(LooksTo(squad, Formations.Facing(out_)), $"Squad {squad.Id} does not look outwards.");
        }
        // No side is left open: the largest gap between two neighbours on the ring is well below a half circle.
        var bearings = ring.Select(task => MathF.Atan2(task.Place.Y - centre.Y, task.Place.X - centre.X)).Order().ToList();
        var widest = bearings.Select((bearing, i) => i == 0 ? bearing + MathF.Tau - bearings[^1] : bearing - bearings[i - 1]).Max();
        Assert.True(widest < MathF.PI * 0.8f, $"Widest gap {float.RadiansToDegrees(widest):0} degrees.");
    }

    /// <summary>A rifle squad and a machine gun behind a wall, and three rifle squads, a machine gun and medics who are to take the place.</summary>
    private static (Simulation Simulation, Squad[] Defenders) Wall(uint seed, MissionKind? mission)
    {
        var map = new GameMap(220, 140);
        map.Fill(146, 56, 1, 28, Terrain.LowWall);
        map.Fill(60, 95, 110, 1, Terrain.Hedge);
        map.AddBuilding(new Building(152, 66, 8, 8, 4));
        var simulation = new Simulation(map, seed);
        SquadType[] types = [SquadType.Rifle, SquadType.MachineGun, SquadType.Rifle, SquadType.Medic, SquadType.Rifle];
        for (var i = 0; i < types.Length; i++) simulation.AddSquad(0, types[i], new(40, 44 + i * 14), 0);
        Squad[] defenders = [simulation.AddSquad(1, SquadType.Rifle, new(149, 64), MathF.PI), simulation.AddSquad(1, SquadType.MachineGun, new(149, 78), MathF.PI)];
        if (mission is { } kind) simulation.Submit(0, new SetMissionCommand([], 1, kind, [new(150, 70)], kind == MissionKind.Attack ? 14 : 22));
        else simulation.Submit(0, new MoveCommand([0, 1, 2, 3, 4], new Order(new(150, 70), 0, Formation.Line)));
        return (simulation, defenders);
    }

    private (int Won, float OwnLosses, int GunStormed) Fight(MissionKind? mission)
    {
        int won = 0, lost = 0, gunStormed = 0;
        Parallel.For(1, Runs + 1, seed =>
        {
            var (simulation, defenders) = Wall((uint)seed, mission);
            var gun = simulation.Squads.Single(squad => squad.Player == 0 && squad.Type == SquadType.MachineGun);
            var hasStormed = false;
            for (var tick = 0; tick < 420 * Simulation.TicksPerSecond && !defenders.All(IsBeaten); tick++)
            {
                simulation.Step();
                hasStormed |= gun.Tactics.Drill == Drill.Assault;
            }
            if (defenders.All(IsBeaten)) Interlocked.Increment(ref won);
            if (hasStormed) Interlocked.Increment(ref gunStormed);
            Interlocked.Add(ref lost, simulation.Soldiers.Count(s => s.Squad.Player == 0 && !s.Condition.IsConscious));
        });
        output.WriteLine($"{mission?.ToString() ?? "Move"}: won {won}, own losses {lost / (float)Runs:0.0}, gun stormed {gunStormed}");
        return (won, lost / (float)Runs, gunStormed);
    }

    [Fact]
    public void An_attack_with_fire_support_takes_a_wall_at_lower_cost_than_everybody_walking_up_to_it()
    {
        var plain = Fight(null);
        var attack = Fight(MissionKind.Attack);
        Assert.True(attack.Won >= 0.95 * Runs, $"The attack took the wall in {attack.Won} of {Runs} battles.");
        Assert.True(attack.OwnLosses < plain.OwnLosses, $"Losses with the mission {attack.OwnLosses:0.0}, without {plain.OwnLosses:0.0}.");
        Assert.Equal(0, attack.GunStormed);
    }

    [Fact]
    public void An_area_with_the_enemy_in_it_is_cleared_first()
    {
        var area = Fight(MissionKind.SecureArea);
        Assert.True(area.Won >= 0.9 * Runs, $"The area was cleared in {area.Won} of {Runs} battles.");
        Assert.Equal(0, area.GunStormed);
    }

    [Fact]
    public void After_the_attack_the_squads_secure_what_they_took()
    {
        var (simulation, defenders) = Wall(2, MissionKind.Attack);
        var statuses = new List<string>();
        for (var tick = 0; tick < 400 * Simulation.TicksPerSecond; tick++)
        {
            simulation.Step();
            if (Only(simulation).Status is { } status && statuses.LastOrDefault() != status) statuses.Add(status);
        }
        output.WriteLine(string.Join(" / ", statuses));
        Assert.All(defenders, squad => Assert.True(IsBeaten(squad)));
        Assert.Contains("Stürmt das Ziel", statuses);
        Assert.Equal("Ziel genommen", statuses[^1]);
        var mission = Only(simulation);
        foreach (var task in mission.Tasks)
            Assert.True(Vector2.Distance(DrawnMission.CentreOf(simulation.Squads[task.SquadId]), new(150, 70)) < 20, $"Squad {task.SquadId} is not at the objective.");
    }

    [Fact]
    public void A_line_holds_against_an_attack()
    {
        int held = 0, noticed = 0;
        Parallel.For(1, Runs + 1, seed =>
        {
            var (simulation, _, _, _) = Field((uint)seed);
            simulation.Submit(0, new SetMissionCommand([], 1, MissionKind.HoldLine, [LineStart, LineEnd]));
            Squad[] attackers = [simulation.AddSquad(1, SquadType.Rifle, new(215, 55), MathF.PI), simulation.AddSquad(1, SquadType.Rifle, new(215, 80), MathF.PI)];
            Run(simulation, 70);
            simulation.Submit(1, new MoveCommand([.. attackers.Select(squad => squad.Id)], new Order(new(60, 65), MathF.PI, Formation.Line)));
            var hasNoticed = false;
            for (var tick = 0; tick < 300 * Simulation.TicksPerSecond; tick++)
            {
                simulation.Step();
                hasNoticed |= Only(simulation).Status is "Im Gefecht" or "Linie unter Druck";
            }
            if (hasNoticed) Interlocked.Increment(ref noticed);
            // Held: nobody of the enemy got past the line, and it is still manned.
            var isManned = Only(simulation).Tasks.Any(task => task.Role == MissionRole.Hold);
            var isBroken = attackers.Any(squad => squad.Fit.Any(man => man.Position.X < 95 && man.Condition.Spirit != Spirit.Broken));
            if (isManned && !isBroken) Interlocked.Increment(ref held);
        });
        output.WriteLine($"held {held}, noticed {noticed}");
        Assert.True(noticed >= 0.95 * Runs, $"The line reported the enemy in {noticed} of {Runs} battles.");
        Assert.True(held >= 0.85 * Runs, $"The line held in {held} of {Runs} battles.");
    }

    [Fact]
    public void A_mission_only_knows_what_its_leaders_know_and_only_its_owner_sees_it()
    {
        var (simulation, _) = Wall(3, MissionKind.Attack);
        Run(simulation, 5);
        Assert.Empty(simulation.TakeSnapshot(1).Missions);
        Assert.Single(simulation.TakeSnapshot(0).Missions);
        // Nobody has seen the enemy yet, so the squads go into position first instead of storming blindly.
        Assert.All(simulation.Squads.Where(squad => squad.Player == 0), squad => Assert.NotEqual(Drill.Assault, squad.Tactics.Drill));
    }

    [Fact]
    public void Missions_are_part_of_the_replay_and_what_is_not_valid_is_ignored()
    {
        var original = VillageMatch.Create(7);
        original.Submit(0, new SetMissionCommand([], 1, MissionKind.HoldLine, [new(60, 60), new(70, 100), new(60, 140)]));
        original.Submit(1, new SetMissionCommand([], 1, MissionKind.SecureArea, [new(120, 100)], 30));
        Run(original, 20);
        var own = original.Squads.Where(squad => squad.Player == 0).Select(squad => squad.Id).ToList();
        original.Submit(0, new SetMissionCommand([own[0]], 2, MissionKind.Attack, [new(100, 100)]));
        original.Submit(0, new JoinMissionCommand([own[1]], 2));
        Run(original, 40);
        original.Submit(0, new RemoveMissionCommand(1));
        // None of these may do anything or end up in the replay.
        original.Submit(0, new SetMissionCommand([], -1, MissionKind.Attack, [new(100, 100)]));
        original.Submit(0, new SetMissionCommand([], 5, MissionKind.Attack, []));
        original.Submit(0, new SetMissionCommand([], 5, MissionKind.HoldLine, [new(10, 10)]));
        original.Submit(0, new SetMissionCommand([], 5, MissionKind.SecureArea, [new(float.NaN, 10)]));
        original.Submit(0, new SetMissionCommand([], 5, (MissionKind)9, [new(10, 10)]));
        original.Submit(0, new RemoveMissionCommand(77));
        original.Submit(0, new JoinMissionCommand([own[0]], 77));
        Run(original, 20);

        Assert.Equal(5, original.TakeReplay().Commands.Count);
        Assert.Equal(MissionKind.Attack, Only(original).Kind);
        var replayed = Replay.FromJson(original.TakeReplay().ToJson()).Play(VillageMatch.Create);
        Assert.Equal(original.Tick, replayed.Tick);
        Assert.Equal(original.StateHash(), replayed.StateHash());
    }

    [Fact]
    public void A_saved_match_with_missions_goes_on_like_the_original()
    {
        var simulation = VillageMatch.Create(3);
        var original = new LocalSession(simulation, 0, new GarrisonBot(1, simulation.Map));
        original.Send(new SetMissionCommand([], 1, MissionKind.HoldLine, [new(60, 70), new(62, 130)]));
        original.Send(new SetMissionCommand([], 2, MissionKind.Attack, [new(100, 100)], 15));
        for (var step = 0; step < 12; step++)
        {
            for (var i = 0; i < 311; i++) original.Advance(Simulation.TickSeconds);
            if (step == 6) original.Send(new SetMissionCommand([], 3, MissionKind.SecureArea, [new(90, 60)], 25));
            using var file = new MemoryStream();
            original.Save(file, "Test", new DateTime(2026, 12, 28, 14, 5, 0), "Kamera");
            var loaded = LocalSession.Load(new MemoryStream(file.ToArray())).Session;
            Assert.Equal(Describe(original.Current), Describe(loaded.Current));
            for (var tick = 0; tick < 100; tick++)
            {
                original.Advance(Simulation.TickSeconds);
                loaded.Advance(Simulation.TickSeconds);
                Assert.True(Describe(original.Current) == Describe(loaded.Current), $"Different {tick + 1} ticks after the save at step {step}.");
            }
        }
        Assert.NotEmpty(original.Current.Missions);
        Assert.True(StateSchema.Match.Problems.Count == 0, string.Join('\n', StateSchema.Match.Problems));
    }

    private static string Describe(Snapshot snapshot) =>
        System.Text.Json.JsonSerializer.Serialize(snapshot with { Events = [] }, new System.Text.Json.JsonSerializerOptions { IncludeFields = true });

    [Fact]
    public void A_squad_told_to_storm_before_it_ever_had_a_way_to_go_carries_on()
    {
        Parallel.For(1, 41, seed =>
        {
            var simulation = new Simulation(new GameMap(160, 60), (uint)seed);
            var squad = simulation.AddSquad(0, SquadType.Rifle, new(26, 30), 0);
            simulation.AddSquad(0, SquadType.Rifle, new(26, 45), 0);
            simulation.AddSquad(1, SquadType.MachineGun, new(130, 30), MathF.PI);
            simulation.Submit(0, new ActCommand([squad.Id], Deed.Storm, new(130, 30)));
            Run(simulation, 200);
        });
    }
}
