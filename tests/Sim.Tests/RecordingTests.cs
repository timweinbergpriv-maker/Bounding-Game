using System.Numerics;
using System.Text.Json;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>A recorded match shows exactly what happened, from any moment on.</summary>
public class RecordingTests
{
    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true };

    private static string Describe(Snapshot snapshot) =>
        JsonSerializer.Serialize(snapshot with { Events = [] }, Json) + JsonSerializer.Serialize(snapshot.Events.Cast<object>(), Json);

    private static void Run(IGameSession session, int ticks)
    {
        for (var i = 0; i < ticks; i++) session.Advance(Simulation.TickSeconds);
    }

    private static MatchRecording Rewrite(MatchRecording recording)
    {
        using var file = new MemoryStream();
        recording.Write(file);
        file.Position = 0;
        return MatchRecording.Read(file);
    }

    private static void WaitFor(Func<bool> done) => Assert.True(SpinWait.SpinUntil(done, TimeSpan.FromMinutes(2)));

    /// <summary>A battle with orders, some of which nobody can follow. Notes what the player saw at the given ticks.</summary>
    private static (MatchRecording Recording, Dictionary<int, string> Seen) Battle(int ticks, bool inBackground = false)
    {
        var simulation = VillageMatch.Create(7);
        var session = new LocalSession(simulation, 0, new GarrisonBot(1, simulation.Map));
        if (inBackground) session.RunInBackground();
        session.Record();
        int[] own = [.. simulation.Squads.Where(squad => squad.Player == 0).Select(squad => squad.Id)];
        session.Send(new MoveCommand(own, new Order(new(100, 100), 0, Formation.Line, Approach.Fast)));
        var seen = new Dictionary<int, string>();
        session.Ticked += now => { if (now.Tick % 250 == 0) seen[now.Tick] = Describe(now); };
        for (var step = 0; session.Current.Tick < ticks; step++)
        {
            Run(session, 100);
            var squad = session.Current.Squads.First(squad => squad.Id == own[step % own.Length]);
            session.Send(new ActCommand([squad.Id], (Deed)(step % Enum.GetValues<Deed>().Length), new Vector2(110, 90 + step % 7)));
        }
        return (session.TakeRecording(new DateTime(2026, 12, 29), "Ansicht")!, seen);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_replay_shows_the_same_match(bool inBackground)
    {
        var (recording, seen) = Battle(3000, inBackground);
        Assert.Equal("Ansicht", recording.Info.View);
        using var reel = new ReplayReel(Rewrite(recording));
        var replay = reel.Open(0);
        var compared = 0;
        replay.Ticked += now =>
        {
            if (!seen.TryGetValue(now.Tick, out var expected)) return;
            Assert.True(expected == Describe(now), $"Tick {now.Tick}");
            compared++;
        };
        Run(replay, 4000);
        Assert.True(replay.IsOver);
        Assert.Equal(recording.Info.LastTick, replay.Current.Tick);
        Assert.Equal(seen.Count, compared);
        WaitFor(() => reel.Reached == recording.Info.LastTick);
        Assert.False(reel.HasParted);
    }

    [Fact]
    public void Any_moment_can_be_opened()
    {
        var (recording, seen) = Battle(3000);
        using var reel = new ReplayReel(Rewrite(recording));
        WaitFor(() => reel.Reached >= 2000);
        foreach (var tick in new[] { 1750, 250, 2500, 1250 }) Assert.True(seen[tick] == Describe(Forget(reel.Open(tick - 1))), $"Tick {tick}");

        static Snapshot Forget(ReplaySession session)
        {
            Run(session, 1);
            return session.Current;
        }
    }

    [Fact]
    public void The_states_kept_for_jumps_stay_within_a_limit()
    {
        var (recording, seen) = Battle(4000);
        // No room for more than one: the spacing doubles each time a second one comes.
        using var reel = new ReplayReel(recording, mostBytes: 1);
        WaitFor(() => reel.Reached == recording.Info.LastTick);
        Assert.True(reel.Frames.Length <= 1, string.Join(' ', reel.Frames));
        var replay = reel.Open(3499);
        Run(replay, 1);
        Assert.Equal(seen[3500], Describe(replay.Current));
    }

    [Fact]
    public void A_match_that_was_loaded_is_recorded_from_there_on()
    {
        var simulation = VillageMatch.Create(5);
        var first = new LocalSession(simulation, 0, new GarrisonBot(1, simulation.Map));
        Run(first, 300);
        // Given while the match is held. It is in the saved state and must not count twice.
        first.Send(new MoveCommand([simulation.Squads[0].Id], new Order(new(90, 90))));
        using var file = new MemoryStream();
        first.Save(file, "", DateTime.UnixEpoch);
        file.Position = 0;
        var session = LocalSession.Load(file).Session;
        session.Record();
        Run(session, 500);

        var recording = session.TakeRecording(DateTime.UnixEpoch)!;
        Assert.Equal((300, 800), (recording.Info.FirstTick, recording.Info.LastTick));
        Assert.Single(recording.Commands, issued => issued.Player == 0);
        using var reel = new ReplayReel(recording);
        var replay = reel.Open(0);
        Run(replay, 500);
        Assert.Equal(Describe(session.Current), Describe(replay.Current));
    }

    [Fact]
    public void Both_sides_can_be_shown_without_changing_the_match()
    {
        var (recording, seen) = Battle(1000);
        using var reel = new ReplayReel(recording);
        var replay = reel.Open(500, seesAll: true);
        replay.RunInBackground();
        var enemies = replay.Current.Soldiers.Count(soldier => soldier.Player == 1);
        Assert.Equal(VillageMatch.Create(7).Soldiers.Count(soldier => soldier.Squad.Player == 1), enemies);
        Run(replay, 100);

        // While it is held, just enough time passes to show the change.
        replay.SeesAll = false;
        for (var i = 0; i < 20; i++) replay.Refresh();
        Assert.InRange(replay.Current.Tick, 601, 602);
        Assert.True(replay.Current.Soldiers.Count(soldier => soldier.Player == 1) < enemies);
        Run(replay, 750 - replay.Current.Tick);
        Assert.Equal(seen[750], Describe(replay.Current));

        // At the end nothing moves on, but the choice still counts.
        Run(replay, 400);
        Assert.True(replay.IsOver);
        replay.SeesAll = true;
        replay.Refresh();
        Assert.Equal((1000, enemies), (replay.Current.Tick, replay.Current.Soldiers.Count(soldier => soldier.Player == 1)));
        Assert.Equal(reel.LastTick, reel.Open(5000).Current.Tick);
    }

    [Fact]
    public void A_recording_ends_where_the_match_would_take_another_course()
    {
        var (recording, _) = Battle(1500);
        // As after a change of the rules: from the fifth check on everything comes differently.
        var checks = recording.Checks.Select((check, i) => i < 5 ? check : check + 1).ToList();
        using var reel = new ReplayReel(new MatchRecording(recording.Info, recording.Start, recording.Commands, checks));
        WaitFor(() => reel.HasParted);
        Assert.Equal(4 * MatchRecording.TicksPerCheck, reel.LastTick);
        var replay = reel.Open(int.MaxValue);
        Assert.True(replay.IsOver);
        Assert.Equal(reel.LastTick, replay.Current.Tick);
    }

    [Fact]
    public void What_cannot_be_shown_is_refused_with_the_reason()
    {
        var (recording, _) = Battle(100);
        var changed = new MatchRecording(recording.Info, recording.Start, recording.Commands, [1UL]);
        Assert.Equal(SaveProblem.OtherVersion, Assert.Throws<SaveException>(() => new ReplayReel(changed)).Problem);

        using var file = new MemoryStream();
        recording.Write(file);
        var bytes = file.ToArray();
        // A single bit in packed data may be without consequence.
        for (var i = 20; i < 40; i++) bytes[^i] ^= 0xff;
        Assert.Equal(SaveProblem.Damaged, Assert.Throws<SaveException>(() => MatchRecording.Read(new MemoryStream(bytes))).Problem);
        Assert.Equal(SaveProblem.Damaged, Assert.Throws<SaveException>(() => MatchRecording.ReadInfo(new MemoryStream([1, 2, 3]))).Problem);
    }

    [Fact]
    public void An_operation_with_two_computer_players_can_be_watched_again()
    {
        var map = MapGenerator.Create(MapSettings.Default with { Size = MapSize.Small, Seed = 3 });
        var simulation = new Simulation(map, 3);
        simulation.BeginOperation();
        var session = new LocalSession(simulation, 0, new OperationBot(0, map), new OperationBot(1, map));
        session.Record();
        Run(session, 6000);
        var recording = session.TakeRecording(DateTime.UnixEpoch)!;
        Assert.Contains(recording.Commands, issued => issued.Command is RecruitCommand or BuildCommand);
        using var reel = new ReplayReel(Rewrite(recording));
        var replay = reel.Open(5000);
        Run(replay, 1000);
        Assert.Equal(Describe(session.Current), Describe(replay.Current));
        WaitFor(() => reel.Reached == 6000);
        Assert.False(reel.HasParted);
    }
}
