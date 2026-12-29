using System.Numerics;
using System.Text;
using Bounding.Sim;
using Xunit.Abstractions;

namespace Bounding.Net.Tests;

public class SessionTests(ITestOutputHelper output)
{
    private const int MenPerSide = 49;

    private static double ShownTick(ClientSession client) =>
        client.Previous.Tick + client.Blend * (client.Current.Tick - client.Previous.Tick);

    private static List<SimEvent> TruthEvents(Table table, int throughTick) =>
        [.. table.Truth.Where(entry => entry.Key <= throughTick).OrderBy(entry => entry.Key).SelectMany(entry => entry.Value.Events)];

    [Fact]
    public void The_match_stands_still_until_the_second_player_has_joined()
    {
        using var table = new Table();
        table.Host.Send(new MoveCommand(table.SquadsOf(0), new Order(new Vector2(60, 100))));
        table.Run(2);
        Assert.Equal(HostState.WaitingForPlayers, table.Host.State);
        Assert.Equal(0, table.Host.Current.Tick);

        var client = table.Join();
        Assert.False(client.IsReady);
        Assert.Throws<InvalidOperationException>(() => client.Map);
        table.Run(2);
        Assert.Equal(HostState.Running, table.Host.State);
        Assert.Equal(ClientState.Joined, client.State);
        Assert.True(client.IsReady);
        Assert.Equal(1, client.Player);
        Assert.Equal(table.Host.Map.Width, client.Map.Width);
        Assert.InRange(table.Host.Current.Tick, 38, 40);
    }

    [Fact]
    public void At_the_start_each_player_is_sent_his_own_men_and_nothing_of_the_enemy()
    {
        using var table = new Table();
        var client = table.Join();
        table.Run(3);
        Assert.Equal(MenPerSide, client.Current.Soldiers.Length);
        Assert.All(client.Current.Soldiers, soldier => Assert.Equal(1, soldier.Player));
        Assert.All(client.Current.Soldiers, soldier => Assert.NotNull(soldier.Details));
        Assert.All(client.Current.Squads, squad => Assert.Equal(1, squad.Player));
        Assert.Empty(client.Current.Suspicions);
        Assert.All(table.Host.Current.Soldiers, soldier => Assert.Equal(0, soldier.Player));
    }

    [Fact]
    public void A_host_that_works_in_the_background_sends_the_same_match()
    {
        // Pictures as long as a step wait for it, so both hosts are at the same tick after each of them.
        List<Snapshot> plain = Play(inBackground: false), background = Play(inBackground: true);
        Assert.Equal(plain.Count, background.Count);
        foreach (var (expected, shown) in plain.Zip(background))
        {
            Table.AssertSameState(expected, shown);
            Assert.Equal(expected.Events, shown.Events);
        }

        static List<Snapshot> Play(bool inBackground)
        {
            using var table = new Table();
            if (inBackground) table.Host.RunInBackground();
            var client = table.Join();
            var shown = new List<Snapshot>();
            client.Ticked += shown.Add;
            for (var i = 0; i < 600; i++)
            {
                // A command counts one step later in the background.
                if (i == (inBackground ? 20 : 21)) table.StartBattle();
                table.Host.Advance(Simulation.TickSeconds);
                client.Advance(Simulation.TickSeconds);
            }
            return shown;
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Through_a_whole_battle_the_client_is_shown_exactly_what_his_men_see(int ticksPerSnapshot)
    {
        using var table = new Table(options: new HostOptions(ticksPerSnapshot));
        var client = table.Join();
        var shown = new List<Snapshot>();
        client.Ticked += shown.Add;
        table.Run(1);
        table.StartBattle();
        table.Run(80);

        Assert.InRange(shown.Count, 1500 / ticksPerSnapshot, 1620 / ticksPerSnapshot + 1);
        foreach (var snapshot in shown) Table.AssertSameState(table.Truth[snapshot.Tick], snapshot);
        // Every shot and casualty his men noticed, once and in order, and none they did not.
        Assert.Equal(TruthEvents(table, shown[^1].Tick), shown.SelectMany(snapshot => snapshot.Events));

        // The test is only worth something if there was a battle to be seen, and fog to hide in.
        var enemiesInView = shown.Select(snapshot => snapshot.Soldiers.Count(soldier => soldier.Player == 0)).ToList();
        Assert.True(enemiesInView.Max() > 5, "No enemy ever came into view.");
        Assert.True(enemiesInView.Count(inView => inView > 0 && inView < MenPerSide) > 200, "There was never a part of the enemy hidden.");
        Assert.Contains(shown, snapshot => snapshot.Suspicions.Length > 0);
        Assert.True(shown.Sum(snapshot => snapshot.Events.OfType<ShotEvent>().Count()) > 200);
        Assert.Contains(shown, snapshot => snapshot.Events.OfType<ShotEvent>().Any(shot => shot.SoldierId < 0));
        Assert.Contains(shown, snapshot => snapshot.Events.OfType<CasualtyEvent>().Any());
        Assert.Contains(shown, snapshot => snapshot.Events.OfType<CallEvent>().Any());
        Assert.All(shown.SelectMany(snapshot => snapshot.Soldiers).Where(soldier => soldier.Player == 0), enemy => Assert.Null(enemy.Details));
        // What a squad means to do is for its own player only.
        Assert.All(shown.SelectMany(snapshot => snapshot.Squads).Where(squad => squad.Player == 0), enemy => Assert.Null(enemy.Plan));
        Assert.Contains(shown.SelectMany(snapshot => snapshot.Squads), squad => squad.Plan is { Way.Length: > 1 });
    }

    [Fact]
    public void A_client_commands_his_own_squads_and_nobody_elses()
    {
        using var table = new Table();
        var client = table.Join();
        table.Run(1);
        var startY = client.Current.Soldiers.Average(soldier => soldier.Position.Y);

        client.Send(new MoveCommand(table.SquadsOf(0), new Order(new Vector2(50, 50), null, Formation.Line, Approach.Fast)));
        client.Send(new StopCommand([999, -1]));
        client.Send(new MoveCommand(table.SquadsOf(1), new Order(new Vector2(float.NaN, 0))));
        // Along his own edge of the map, where the host's men cannot see it and react.
        client.Send(new MoveCommand(table.SquadsOf(1), new Order(new Vector2(188, 30), 3, Formation.Column, Approach.Fast, Freedom.Tight, FireRule.Hold)));
        table.Run(10);

        var executed = Assert.Single(table.Host.Simulation.TakeReplay().Commands);
        Assert.Equal(1, executed.Player);
        var move = Assert.IsType<MoveCommand>(executed.Command);
        Assert.Equal(table.SquadsOf(1), move.SquadIds);
        Assert.Equal(new Order(new Vector2(188, 30), 3, Formation.Column, Approach.Fast, Freedom.Tight, FireRule.Hold), move.Order);

        // The host's squads were not sent to where the client wanted them. Where a man of theirs
        // goes on his own while they fight is his affair.
        Assert.All(table.Host.Simulation.Squads.Where(squad => squad.Player == 0),
            squad => Assert.True(squad.Order is not { } order || Vector2.Distance(order.Target, new Vector2(50, 50)) > 20));
        Assert.True(client.Current.Soldiers.Average(soldier => soldier.Position.Y) < startY - 10, "The client's men did not set off.");
        // His own squads: one of the host's that his men have come to see keeps its own formation.
        Assert.All(client.Current.Squads.Where(squad => squad.Player == 1), squad => Assert.Equal(Formation.Column, squad.Formation));
    }

    [Fact]
    public void The_host_can_watch_the_match_again()
    {
        using var table = new Table();
        table.Host.Record();
        var client = table.Join();
        table.Run(1);
        client.Send(new MoveCommand(table.SquadsOf(1), new Order(new Vector2(188, 30))));
        table.Host.Send(new MoveCommand(table.SquadsOf(0), new Order(new Vector2(50, 50))));
        table.Run(10);

        var recording = table.Host.TakeRecording(DateTime.UnixEpoch)!;
        using var reel = new ReplayReel(recording);
        var replay = reel.Open(int.MaxValue, seesAll: true);
        Assert.Equal(table.Host.Current.Tick, replay.Current.Tick);
        Assert.Equal(
            table.Host.Simulation.Soldiers.Select(soldier => (soldier.Id, soldier.Position)),
            replay.Current.Soldiers.OrderBy(soldier => soldier.Id).Select(soldier => (soldier.Id, soldier.Position)));
    }

    [Fact]
    public void A_direct_order_of_the_client_reaches_the_host()
    {
        using var table = new Table();
        var client = table.Join();
        table.Run(1);
        var squad = table.SquadsOf(1)[..1];

        client.Send(new ActCommand(squad, Deed.Smoke, new Vector2(150, 100)));
        client.Send(new ActCommand(table.SquadsOf(0)[..1], Deed.Smoke, new Vector2(50, 100)));
        table.Run(1);

        var executed = Assert.Single(table.Host.Simulation.TakeReplay().Commands);
        Assert.Equal(1, executed.Player);
        var act = Assert.IsType<ActCommand>(executed.Command);
        Assert.Equal(squad, act.SquadIds);
        Assert.Equal((Deed.Smoke, new Vector2(150, 100)), (act.Deed, act.Target));
    }

    [Fact]
    public void In_an_operation_the_client_builds_at_his_base_and_sees_his_lorries_come_in()
    {
        using var table = new Table(mode: GameMode.Operation);
        var client = table.Join();
        table.Run(1);

        var own = client.Current.Operation!;
        // Where the enemy's base is, both know from the start.
        Assert.Equal([0, 1], own.Structures.Select(structure => structure.Player).Order());
        Assert.All(own.Structures, structure => Assert.Equal(StructureKind.Base, structure.Kind));
        var home = own.Structures.Single(structure => structure.Player == 1);
        Assert.Equal([SquadType.Rifle, SquadType.Engineer], client.Current.Squads.Select(squad => squad.Type));

        // He takes the first free place around his base, as the placing with the mouse would.
        var simulation = table.Host.Simulation;
        var middle = new Vector2(home.X + home.Width / 2f, home.Z + home.Depth / 2f);
        var place = Enumerable.Range(4, 20).SelectMany(ring => Enumerable.Range(0, 20).Select(turn => middle + ring * 2 * Formations.Direction(turn * 0.3f)))
            .First(spot => simulation.CanBuild(1, StructureKind.Barracks, spot));
        var engineers = client.Current.Squads.Single(squad => squad.Type == SquadType.Engineer).Id;
        client.Send(new BuildCommand([engineers], StructureKind.Barracks, place));
        // The enemy may not build for him.
        table.Host.Send(new BuildCommand([engineers], StructureKind.Armoury, place + new Vector2(0, 12)));
        table.Run(2);

        Assert.Contains(client.Current.Operation!.Structures, structure => structure is { Kind: StructureKind.Barracks, Player: 1 });
        Assert.DoesNotContain(client.Current.Operation!.Structures, structure => structure.Kind == StructureKind.Armoury);
        Assert.DoesNotContain(table.Host.Current.Operation!.Structures, structure => structure is { Player: 1, Kind: not StructureKind.Base });
        Assert.True(client.Current.Operation!.Supply < own.Supply);

        // After half a minute the first lorry is on its way to him, and his supply grows when it is there.
        var before = client.Current.Operation!.Supply;
        var seen = false;
        table.Run(40, () => seen |= client.Current.Operation!.Trucks.Any(truck => truck.Player == 1));
        Assert.True(seen);
        Assert.DoesNotContain(table.Host.Current.Operation!.Trucks, truck => truck.Player == 1);
        Assert.True(client.Current.Operation!.Supply > before);
    }

    [Fact]
    public void A_mission_of_the_client_is_taken_on_by_his_squads_and_only_he_sees_it()
    {
        using var table = new Table();
        var client = table.Join();
        table.Run(1);

        client.Send(new SetMissionCommand([], 3, MissionKind.SecureArea, [new Vector2(170, 100)], 20));
        table.Run(3);

        var mission = Assert.Single(client.Current.Missions);
        Assert.Equal((3, MissionKind.SecureArea, 20f), (mission.Id, mission.Kind, mission.Radius));
        Assert.Equal(new Vector2(170, 100), Assert.Single(mission.Points));
        Assert.NotEmpty(mission.Tasks);
        Assert.NotNull(mission.Status);
        Assert.All(mission.Tasks, task => Assert.Contains(task.SquadId, table.SquadsOf(1)));
        Assert.Empty(table.Host.Current.Missions);

        // He changes it and takes it back again.
        client.Send(new SetMissionCommand([], 3, MissionKind.SecureArea, [new Vector2(160, 90)], 30));
        table.Run(1);
        Assert.Equal(new Vector2(160, 90), Assert.Single(client.Current.Missions).Points[0]);
        client.Send(new RemoveMissionCommand(3));
        table.Run(1);
        Assert.Empty(client.Current.Missions);
    }

    [Fact]
    public void Over_a_bad_line_nothing_is_lost_and_the_picture_runs_evenly()
    {
        // 150 ms there and back, packets up to 30 ms late, one in twenty lost, and packets so
        // small that whole snapshots have to travel in pieces.
        using var table = new Table(new LineQuality(0.075, 0.03, 0.05), packetSize: 300);
        var client = table.Join();
        var shown = new List<Snapshot>();
        client.Ticked += shown.Add;
        table.Run(2);
        Assert.True(client.IsReady);
        table.StartBattle();

        var last = ShownTick(client);
        double fastest = 0, longestDelay = 0;
        int frames = 0, stalled = 0;
        table.Run(80, () =>
        {
            var now = ShownTick(client);
            var speed = (now - last) / (Table.Frame * Simulation.TicksPerSecond);
            last = now;
            Assert.True(speed >= 0, "The picture ran backwards.");
            if (++frames < 240) return;
            if (speed < 0.5) stalled++;
            fastest = Math.Max(fastest, speed);
            longestDelay = Math.Max(longestDelay, client.PictureDelaySeconds);
        });
        output.WriteLine($"Shown {shown.Count} of {table.Host.Current.Tick} ticks, {stalled} of {frames} frames stalled, speed up to {fastest:0.00}, delay up to {longestDelay * 1000:0} ms.");

        // A snapshot in two pieces gets through nine times in ten on this line, one in three pieces
        // less often. How many pieces it takes depends on how much is going on in the battle.
        Assert.True(shown.Count > 0.85 * table.Host.Current.Tick, $"Only {shown.Count} snapshots of {table.Host.Current.Tick} arrived.");
        foreach (var snapshot in shown) Table.AssertSameState(table.Truth[snapshot.Tick], snapshot);
        Assert.Equal(TruthEvents(table, shown[^1].Tick), shown.SelectMany(snapshot => snapshot.Events));
        Assert.True(shown.Sum(snapshot => snapshot.Events.Length) > 200);

        // The picture hardly ever stops, and stays close behind the host.
        // The busier the battle, the more often a snapshot loses one of its pieces on this line.
        Assert.True(stalled < frames / 250, $"The picture stalled in {stalled} of {frames} frames.");
        Assert.True(fastest < 1.5, $"The picture sped up to {fastest:0.00} of its speed.");
        Assert.True(longestDelay < 0.45, $"The picture fell {longestDelay:0.00} s behind.");
        Assert.InRange(table.Host.Current.Tick - client.Current.Tick, 0, 10);
    }

    [Fact]
    public void A_host_of_another_version_is_told_apart_from_a_full_one()
    {
        foreach (var (refusal, problem) in new[] { (Refusal.OtherVersion, ClientProblem.OtherVersion), (Refusal.Full, ClientProblem.Full) })
        {
            var network = new MemoryNetwork();
            var host = network.Host;
            host.Received += (peer, _, _) => host.Send(peer, [(byte)MessageType.Refusal, (byte)refusal], Delivery.Reliable);
            using var client = new ClientSession(network.Join());
            for (var i = 0; i < 5; i++)
            {
                host.Poll();
                client.Advance(Table.Frame);
            }
            Assert.Equal(ClientState.Lost, client.State);
            Assert.Equal(problem, client.Problem);
            Assert.False(client.IsReady);
        }
    }

    [Fact]
    public void A_client_of_another_version_is_turned_away()
    {
        using var table = new Table();
        var stranger = table.JoinRaw();
        byte[]? answer = null;
        var wasDropped = false;
        stranger.Received += (_, message, _) => answer = message.ToArray();
        stranger.Disconnected += (_, _) => wasDropped = true;
        stranger.Send(0, [(byte)MessageType.Hello, Protocol.Version + 1], Delivery.Reliable);
        table.Run(0.1);
        stranger.Poll();
        Assert.Equal<byte>([(byte)MessageType.Refusal, (byte)Refusal.OtherVersion], answer ?? []);
        Assert.Equal(HostState.WaitingForPlayers, table.Host.State);

        table.Run(6);
        stranger.Poll();
        Assert.True(wasDropped, "Who was refused should not stay connected for ever.");
    }

    [Fact]
    public void A_third_player_finds_the_match_full()
    {
        using var table = new Table();
        var first = table.Join();
        table.Run(1);
        var third = table.Join();
        table.Run(1);
        Assert.Equal(ClientState.Lost, third.State);
        Assert.Equal(ClientProblem.Full, third.Problem);
        Assert.Equal(ClientState.Joined, first.State);
        Assert.Equal(HostState.Running, table.Host.State);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\u00ff\u0001\u0002")]
    [InlineData("\u0013snapshot from a client")]
    [InlineData("\u0002{\"type\":\"move\",\"SquadIds\":null}")]
    [InlineData("\u0002{\"type\":\"fly\",\"SquadIds\":[1]}")]
    [InlineData("\u0002{\"SquadIds\":[1]}")]
    [InlineData("\u0002[[[[[[[[[[")]
    [InlineData("\u0003")]
    [InlineData("\u0001\u0001\u0001")]
    public void Garbage_gets_its_sender_dropped_and_harms_nobody_else(string garbage)
    {
        using var table = new Table();
        var stranger = table.JoinRaw();
        var wasDropped = false;
        stranger.Disconnected += (_, _) => wasDropped = true;
        // He introduces himself properly and takes the free place, then starts talking nonsense.
        stranger.Send(0, [(byte)MessageType.Hello, Protocol.Version], Delivery.Reliable);
        table.Run(0.5);
        Assert.Equal(HostState.Running, table.Host.State);
        stranger.Send(0, Encoding.Latin1.GetBytes(garbage), Delivery.Reliable);
        table.Run(0.5);
        stranger.Poll();
        Assert.True(wasDropped);
        Assert.Equal(HostState.WaitingForPlayers, table.Host.State);

        // The place is free again for someone who means it.
        var client = table.Join();
        table.Run(1);
        Assert.True(client.IsReady);
        Assert.Equal(HostState.Running, table.Host.State);
    }

    [Theory]
    [InlineData("{\"type\":\"move\",\"SquadIds\":[11],\"Order\":null}")]
    [InlineData("{\"type\":\"move\",\"SquadIds\":[11,11,-5,70000],\"Order\":{\"Target\":{\"X\":1e30,\"Y\":-1e30},\"Formation\":77}}")]
    [InlineData("{\"type\":\"stop\",\"SquadIds\":[],\"More\":{\"a\":[1,2,3]}}")]
    public void A_command_that_is_readable_but_makes_no_sense_changes_nothing(string json)
    {
        using var table = new Table();
        var stranger = table.JoinRaw();
        var wasDropped = false;
        stranger.Disconnected += (_, _) => wasDropped = true;
        stranger.Send(0, [(byte)MessageType.Hello, Protocol.Version], Delivery.Reliable);
        table.Run(0.5);
        stranger.Send(0, [(byte)MessageType.Command, .. Encoding.UTF8.GetBytes(json)], Delivery.Reliable);
        table.Run(2);
        stranger.Poll();
        Assert.False(wasDropped);
        Assert.Empty(table.Host.Simulation.TakeReplay().Commands);
        Assert.Equal(HostState.Running, table.Host.State);
    }

    [Fact]
    public void A_flood_of_commands_is_cut_off()
    {
        using var table = new Table();
        var client = table.Join();
        table.Run(1);
        for (var i = 0; i < 2000; i++) client.Send(new StopCommand(table.SquadsOf(1)));
        client.Send(new MoveCommand(table.SquadsOf(1), new Order(new Vector2(150, 100))));
        table.Run(1);
        // Only as many as one second allows got through, and the order at the end of the flood did not.
        var executed = table.Host.Simulation.TakeReplay().Commands;
        Assert.InRange(executed.Count, 1, 30);
        Assert.All(executed, issued => Assert.IsType<StopCommand>(issued.Command));

        // After the flood he is listened to again.
        table.Run(2);
        client.Send(new MoveCommand(table.SquadsOf(1), new Order(new Vector2(150, 100))));
        table.Run(1);
        Assert.Single(table.Host.Simulation.TakeReplay().Commands, issued => issued.Command is MoveCommand);
    }

    [Fact]
    public void A_player_who_lost_his_connection_can_come_back_into_the_running_match()
    {
        using var table = new Table();
        var client = table.Join();
        table.Run(1);
        table.StartBattle();
        table.Run(20);

        client.Dispose();
        table.Clients.Clear();
        table.Run(0.1);
        Assert.Equal(HostState.WaitingForPlayers, table.Host.State);
        var tick = table.Host.Current.Tick;
        table.Run(3);
        Assert.Equal(tick, table.Host.Current.Tick);

        var back = table.Join();
        var shown = new List<Snapshot>();
        back.Ticked += shown.Add;
        table.Run(5);
        Assert.Equal(HostState.Running, table.Host.State);
        Assert.Equal(1, back.Player);
        Assert.True(shown.Count > 90);
        Assert.Equal(tick, shown[0].Tick);
        foreach (var snapshot in shown) Table.AssertSameState(table.Truth[snapshot.Tick], snapshot);
        // His men are where they had got to, not back at the start.
        Assert.True(back.Current.Soldiers.Average(soldier => soldier.Position.X) < 170);
    }

    [Fact]
    public void A_host_that_goes_away_is_noticed()
    {
        using var table = new Table();
        var client = table.Join();
        table.Run(1);
        table.Host.Dispose();
        client.Advance(Table.Frame);
        Assert.Equal(ClientState.Lost, client.State);
        Assert.Equal(ClientProblem.HostLeft, client.Problem);
        // What was last seen stays on the screen.
        Assert.True(client.IsReady);
        client.Advance(1);
        client.Send(new StopCommand([1]));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void A_battle_fits_through_a_thin_line(int ticksPerSnapshot)
    {
        using var table = new Table(options: new HostOptions(ticksPerSnapshot));
        var client = table.Join();
        table.Run(1);
        var joined = table.Host.Sent.TotalBytes;
        table.StartBattle();
        double peak = 0;
        table.Run(80, () => peak = Math.Max(peak, table.Host.Sent.BytesPerSecond));
        var average = (table.Host.Sent.TotalBytes - joined) / 80.0;
        output.WriteLine($"{20 / ticksPerSnapshot} snapshots per second: joining took {joined} bytes, "
            + $"the battle {average / 1000:0.0} kB/s on average and {peak / 1000:0.0} kB/s at most to the client, "
            + $"{client.Sent.TotalBytes / 81.0 / 1000:0.00} kB/s back.");
        Assert.True(average < 12_000, $"{average:0} bytes per second on average.");
        Assert.True(peak < 30_000, $"{peak:0} bytes per second at the peak.");
    }

    [Fact]
    public void A_guest_sees_a_house_fall_in_and_can_walk_over_its_rubble()
    {
        using var table = new Table();
        var guest = table.Join();
        table.Run(2);
        var simulation = table.Host.Simulation;
        var man = simulation.Squads.First(squad => squad.Player == 1).Centre;
        var house = simulation.Map.Buildings.MinBy(b => Vector2.Distance(man, new(b.X, b.Z)))!;
        simulation.AllowsTrials = true;
        for (var i = 0; i < 3; i++) simulation.Submit(0, new TrialShellCommand(new(house.X + house.Width / 2f, house.Z + house.Depth / 2f)));
        table.Clients[0].Send(new MoveCommand(table.SquadsOf(1), new Order(new(house.X - 6, house.Z + 2), null, Formation.Line, Approach.Fast)));
        table.Run(60);

        Assert.Contains(guest.Current.Wrecks, wreck => wreck is { Kind: WreckKind.House, Damage: 1 });
        var there = guest.Map.Buildings.Single(b => (b.X, b.Z) == (house.X, house.Z));
        Assert.Equal(HouseCondition.Ruin, there.Condition);
        Assert.True(guest.Map.IsPassable(house.X, house.Z));
    }
}
