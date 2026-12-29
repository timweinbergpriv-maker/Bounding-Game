using System;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Has a match recorded and writes the recording once, when the match is left or watched again.</summary>
public sealed class RecordingKeeper
{
    /// <summary>What is shorter was only looked into.</summary>
    private const int LeastTicks = 30 * Simulation.TicksPerSecond;

    /// <summary>What follows the decision belongs to the match, but not the time the player spends on the final figures.</summary>
    private const int TicksAfterEnd = 5 * Simulation.TicksPerSecond;

    private readonly IRecordable _match;
    private readonly IGameSession _session;
    private MatchRecording? _whole;
    private RecordedGame? _written;
    private int _decidedAt = -1;

    /// <param name="session">Has to be <see cref="IRecordable"/>.</param>
    public RecordingKeeper(IGameSession session)
    {
        (_session, _match) = (session, (IRecordable)session);
        _match.Record();
    }

    /// <summary>To be called for every picture.</summary>
    public void Update()
    {
        if (_session.Current.Operation is not { Winner: >= 0 })
        {
            // Not decided yet, or the player goes on although it was.
            (_whole, _decidedAt) = (null, -1);
            return;
        }
        if (_whole is not null) return;
        if (_decidedAt < 0) _decidedAt = _session.Current.Tick;
        if (_session.Current.Tick >= _decidedAt + TicksAfterEnd) _whole = _match.TakeRecording(DateTime.Now);
    }

    /// <summary>The recording as a file. Null if there is none, or none worth it.</summary>
    /// <param name="isWanted">The player has asked for it, however short it is.</param>
    public RecordedGame? Write(bool isWanted = false)
    {
        if (_written is not null) return _written;
        var recording = _whole ?? _match.TakeRecording(DateTime.Now);
        if (recording is null || (!isWanted && recording.Info.Ticks < LeastTicks)) return null;
        return _written = ReplayFiles.Write(recording);
    }

    /// <summary>Like <see cref="Write"/>, for a match that is being left. A failure must not hold the player up.</summary>
    public void WriteAtLast()
    {
        try
        {
            Write();
        }
        catch (Exception problem)
        {
            GD.PushWarning($"Aufzeichnung: {problem}");
        }
    }
}
