using Bounding.Sim;

namespace Bounding.Net;

/// <summary>
/// Plays the snapshots of the host a little behind time. Packets arrive unevenly and some not
/// at all; with a short reserve the picture still moves evenly from one snapshot to the next.
/// </summary>
internal sealed class Playback(int ticksPerSecond, int ticksPerSnapshot, int delayTicks)
{
    /// <summary>The reserve grows with the line's worst hiccup, but never beyond this many seconds.</summary>
    private const double LongestDelay = 0.5;

    /// <summary>Seconds after which a hiccup counts only half as much.</summary>
    private const double HiccupHalfLife = 20;

    /// <summary>Share of the gap to where the clock should be that is made up per tick.</summary>
    private const double Gain = 0.05;

    /// <summary>The clock runs at most this much faster or slower to make up a gap.</summary>
    private const double MostDrift = 0.1;

    private readonly Queue<Snapshot> _waiting = new();
    private double _clock;
    private double _sinceNewest;
    private double _worstGap;
    private int _newestTick;

    public Snapshot? Previous { get; private set; }
    public Snapshot? Current { get; private set; }
    public float Blend { get; private set; }

    /// <summary>How many ticks the picture is behind the newest snapshot.</summary>
    public double Delay => Current is null ? 0 : _newestTick - _clock;

    /// <summary>Takes a snapshot that is newer than every one before.</summary>
    public void Add(Snapshot snapshot)
    {
        // The longest wait for a snapshot lately tells how much reserve this line needs.
        if (Current is not null) _worstGap = Math.Max(_worstGap, _sinceNewest);
        _waiting.Enqueue(snapshot);
        _newestTick = snapshot.Tick;
        _sinceNewest = 0;
    }

    /// <summary>The wait for the next snapshot does not count as a hiccup of the line, for a line that was down altogether.</summary>
    public void Forgive() => _sinceNewest = 0;

    /// <summary>Moves the clock on. Every snapshot that comes into use is reported once, in order.</summary>
    public void Advance(double seconds, Action<Snapshot>? ticked)
    {
        if (Current is null)
        {
            if (!_waiting.TryDequeue(out var first)) return;
            Previous = Current = first;
            _clock = first.Tick;
            ticked?.Invoke(first);
        }

        // The host has moved on since the newest snapshot arrived, but no further than to the next one.
        _sinceNewest += seconds;
        var hostTick = _newestTick + Math.Min(_sinceNewest * ticksPerSecond, ticksPerSnapshot);
        _worstGap *= Math.Pow(0.5, seconds / HiccupHalfLife);
        var delay = Math.Clamp(_worstGap * ticksPerSecond + 1, delayTicks, LongestDelay * ticksPerSecond);
        var gap = hostTick - delay - _clock;
        if (gap > ticksPerSecond) _clock += gap;
        else _clock += seconds * ticksPerSecond * (1 + Math.Clamp(gap * Gain, -MostDrift, MostDrift));

        while (_clock >= Current.Tick && _waiting.TryDequeue(out var next))
        {
            Previous = Current;
            Current = next;
            ticked?.Invoke(next);
        }
        // Nothing newer has arrived: the picture stands still instead of guessing.
        if (_clock > Current.Tick) _clock = Current.Tick;
        var span = Current.Tick - Previous!.Tick;
        Blend = span == 0 ? 1 : (float)Math.Clamp((_clock - Previous.Tick) / span, 0, 1);
    }
}
