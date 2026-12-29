using System.IO.Compression;

namespace Bounding.Sim;

/// <summary>
/// Plays a recording ahead of the player on a thread of its own and keeps the state of the match every half minute or so, so
/// that any moment can be reached quickly. On the way it compares the match with the recording: where they part,
/// for example because the rules have changed since, the recording ends.
/// </summary>
public sealed class ReplayReel : IDisposable
{
    private const int TicksPerFrame = 30 * Simulation.TicksPerSecond;

    /// <summary>On the largest maps a state takes about five megabytes.</summary>
    private const long MostBytes = 128L << 20;

    private readonly CancellationTokenSource _stop = new();
    private readonly List<(int Tick, byte[] State)> _frames = [];
    private readonly long _mostBytes;
    private readonly Thread _worker;
    private volatile int _reached;
    private volatile int _lastTick;
    private volatile bool _hasParted;

    /// <summary>Throws a <see cref="SaveException"/> when this version of the game cannot show even the beginning.</summary>
    public ReplayReel(MatchRecording recording) : this(recording, MostBytes)
    {
    }

    internal ReplayReel(MatchRecording recording, long mostBytes)
    {
        _mostBytes = mostBytes;
        Recording = recording;
        _reached = FirstTick;
        _lastTick = recording.Info.LastTick;
        var simulation = SavedMatch.Guard(() =>
        {
            var start = Continue(FirstTick, recording.Start);
            if (start.Tick != FirstTick) throw new InvalidDataException("Der Anfang passt nicht zum Kopf.");
            return start;
        });
        if (recording.Checks.Count == 0 || simulation.StateHash() != recording.Checks[0]) throw new SaveException(SaveProblem.OtherVersion);
        _worker = new Thread(() => RunAhead(simulation)) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Replay" };
        _worker.Start();
    }

    public MatchRecording Recording { get; }

    public int FirstTick => Recording.Info.FirstTick;

    internal int[] Frames
    {
        get
        {
            lock (_frames) return [.. _frames.Select(frame => frame.Tick)];
        }
    }

    /// <summary>The last moment that can be shown. It comes earlier than recorded if <see cref="HasParted"/>.</summary>
    public int LastTick => _lastTick;

    /// <summary>Up to here everything is worked out, so that a jump is short.</summary>
    public int Reached => _reached;

    /// <summary>True if the match took another course than recorded. The recording then comes from another version of the game.</summary>
    public bool HasParted => _hasParted;

    /// <summary>The match at a moment, ready to go on from there. It takes a while and may be called on any thread.</summary>
    public ReplaySession Open(int tick, bool seesAll = false, CancellationToken cancel = default)
    {
        tick = Math.Clamp(tick, FirstTick, LastTick);
        (int Tick, byte[] State)? frame;
        lock (_frames) frame = _frames.Exists(frame => frame.Tick <= tick) ? _frames.FindLast(frame => frame.Tick <= tick) : null;
        var simulation = frame is { } near ? Continue(near.Tick, Unpack(near.State)) : Continue(FirstTick, Recording.Start);
        while (simulation.Tick < tick)
        {
            cancel.ThrowIfCancellationRequested();
            simulation.Step();
        }
        return new ReplaySession(this, simulation, seesAll);
    }

    public void Dispose()
    {
        _stop.Cancel();
        _worker.Join();
    }

    private Simulation Continue(int tick, byte[] state)
    {
        using var stream = new MemoryStream(state, writable: false);
        var simulation = SavedMatch.Restore(stream, hasLayout: true).Simulation;
        simulation.PlayBack(new CommandFeed(Recording.Commands, tick));
        return simulation;
    }

    private void RunAhead(Simulation simulation)
    {
        try
        {
            var spacing = TicksPerFrame;
            while (simulation.Tick < Recording.Info.LastTick && !_stop.IsCancellationRequested)
            {
                simulation.Step();
                var passed = simulation.Tick - FirstTick;
                if (passed % MatchRecording.TicksPerCheck == 0)
                {
                    var check = passed / MatchRecording.TicksPerCheck;
                    if (check < Recording.Checks.Count && simulation.StateHash() != Recording.Checks[check])
                    {
                        Part(simulation.Tick - MatchRecording.TicksPerCheck);
                        return;
                    }
                }
                if (passed % spacing == 0)
                {
                    var frame = (simulation.Tick, Pack(SavedMatch.State(simulation, Recording.Info.Player, [], null)));
                    if (Keep(frame, spacing)) spacing *= 2;
                }
                _reached = simulation.Tick;
            }
        }
        catch (Exception)
        {
            // Only a match that has gone astray can fail where the recorded one did not.
            Part(_reached - (_reached - FirstTick) % MatchRecording.TicksPerCheck);
        }
    }

    /// <summary>In a long match on a large map every other state goes to make room. True if so.</summary>
    private bool Keep((int Tick, byte[] State) frame, int spacing)
    {
        lock (_frames)
        {
            _frames.Add(frame);
            if (_frames.Sum(kept => (long)kept.State.Length) <= _mostBytes) return false;
            _frames.RemoveAll(kept => (kept.Tick - FirstTick) % (2 * spacing) != 0);
            return true;
        }
    }

    private void Part(int lastTick)
    {
        _lastTick = lastTick;
        _reached = Math.Min(_reached, lastTick);
        _hasParted = true;
    }

    private static byte[] Pack(byte[] state)
    {
        using var packed = new MemoryStream();
        using (var packer = new DeflateStream(packed, CompressionLevel.Fastest, leaveOpen: true)) packer.Write(state);
        return packed.ToArray();
    }

    private static byte[] Unpack(byte[] packed)
    {
        using var unpacker = new DeflateStream(new MemoryStream(packed), CompressionMode.Decompress);
        using var state = new MemoryStream();
        unpacker.CopyTo(state);
        return state.ToArray();
    }
}

/// <summary>A recorded match for the view. It runs like any other one, but nobody can change it any more.</summary>
public sealed class ReplaySession : IGameSession
{
    /// <summary>One for the step that may already be worked out with the old choice, and one to show the new one.</summary>
    private const int StepsToChange = 2;

    private readonly SimulationLoop _loop;
    private readonly Simulation _simulation;
    private bool _seesAll;
    private int _owed;

    internal ReplaySession(ReplayReel reel, Simulation simulation, bool seesAll)
    {
        _simulation = simulation;
        simulation.ShowsAll = _seesAll = seesAll;
        Reel = reel;
        Player = reel.Recording.Info.Player;
        _loop = new SimulationLoop(simulation, [Player]);
        Previous = Current = _loop.Current(Player);
    }

    public event Action<Snapshot>? Ticked;

    public ReplayReel Reel { get; }
    public int Player { get; }
    public GameMap Map => _loop.Map;
    public Snapshot Previous { get; private set; }
    public Snapshot Current { get; private set; }
    public float Blend => IsOver ? 1 : _loop.Blend;

    public bool CanCommand => false;

    /// <summary>Takes effect with the next steps, for which <see cref="Refresh"/> sees to it in a match that is held.</summary>
    public bool SeesAll
    {
        get => _seesAll;
        set
        {
            if (_seesAll == value) return;
            _simulation.ShowsAll = _seesAll = value;
            _owed = StepsToChange;
        }
    }

    public bool IsOver => Current.Tick >= Reel.LastTick;

    public void RunInBackground() => _loop.RunInBackground();

    /// <summary>What has happened has happened.</summary>
    public void Send(Command command)
    {
    }

    /// <summary>To be called instead of <see cref="Advance"/> while the match is held: lets it go just far enough to show a change.</summary>
    public void Refresh()
    {
        if (_owed > 0) Advance(Simulation.TickSeconds);
    }

    public void Advance(double seconds)
    {
        if (IsOver)
        {
            if (_owed == 0) return;
            // Time stands still at the end, so the same moment is shown again.
            _owed = 0;
            _loop.Settle();
            Previous = Current = _simulation.TakePicture(Player) with { Tick = Current.Tick, Events = [] };
            return;
        }
        _loop.Advance(seconds, () =>
        {
            if (IsOver) return;
            if (_owed > 0) _owed--;
            (Previous, Current) = (Current, _loop.Current(Player));
            Ticked?.Invoke(Current);
        });
    }
}
