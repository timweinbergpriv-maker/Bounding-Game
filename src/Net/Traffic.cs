namespace Bounding.Net;

/// <summary>Counts the bytes of one direction and says how many went through per second lately.</summary>
public sealed class Traffic
{
    private long _bytes;
    private double _seconds;

    public long TotalBytes { get; private set; }
    public double BytesPerSecond { get; private set; }

    internal void Count(int bytes)
    {
        _bytes += bytes;
        TotalBytes += bytes;
    }

    internal void Pass(double seconds)
    {
        _seconds += seconds;
        if (_seconds < 1) return;
        BytesPerSecond = _bytes / _seconds;
        _bytes = 0;
        _seconds = 0;
    }
}
