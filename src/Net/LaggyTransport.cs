using System.Diagnostics;

namespace Bounding.Net;

/// <summary>How bad a simulated line is. Applied to what arrives, so both ends should use it.</summary>
public sealed record LineQuality(double DelaySeconds = 0, double JitterSeconds = 0, double Loss = 0)
{
    public bool IsPerfect => DelaySeconds <= 0 && JitterSeconds <= 0 && Loss <= 0;
}

/// <summary>
/// Makes any transport behave like a bad line: what arrives is held back for a while, unreliable
/// messages get lost or overtake each other, reliable ones wait for a lost one to be sent again.
/// So a match over the internet can be tried on one computer.
/// </summary>
public sealed class LaggyTransport : ITransport
{
    private readonly ITransport _inner;
    private readonly LineQuality _quality;
    private readonly Func<double> _now;
    private readonly Random _random;
    private readonly PriorityQueue<(int Peer, byte[] Message, Delivery Delivery), (double Due, long Order)> _held = new();
    private readonly Dictionary<int, double> _lastReliable = [];
    private long _order;

    /// <param name="now">The time in seconds. Tests pass their own clock.</param>
    public LaggyTransport(ITransport inner, LineQuality quality, Func<double>? now = null, int seed = 1)
    {
        _inner = inner;
        _quality = quality;
        _random = new Random(seed);
        if (now is null)
        {
            var watch = Stopwatch.StartNew();
            now = () => watch.Elapsed.TotalSeconds;
        }
        _now = now;
        _inner.Connected += peer => Connected?.Invoke(peer);
        _inner.Disconnected += (peer, cause) =>
        {
            _lastReliable.Remove(peer);
            // What was still on its way is from a line that is no more. A later one may get the same number.
            var rest = _held.UnorderedItems.Where(held => held.Element.Peer != peer).ToList();
            _held.Clear();
            _held.EnqueueRange(rest);
            Disconnected?.Invoke(peer, cause);
        };
        _inner.Received += Hold;
    }

    public event Action<int>? Connected;
    public event Action<int, DisconnectCause>? Disconnected;
    public event MessageHandler? Received;

    public void Poll()
    {
        _inner.Poll();
        var now = _now();
        while (_held.TryPeek(out var next, out var when) && when.Due <= now)
        {
            _held.Dequeue();
            Received?.Invoke(next.Peer, next.Message, next.Delivery);
        }
    }

    public void Send(int peer, ReadOnlySpan<byte> message, Delivery delivery) => _inner.Send(peer, message, delivery);

    public void Flush() => _inner.Flush();

    public void Disconnect(int peer) => _inner.Disconnect(peer);

    public bool Rejoin() => _inner.Rejoin();

    public int MaxUnreliableSize(int peer) => _inner.MaxUnreliableSize(peer);

    public int RoundTripMs(int peer) => _inner.RoundTripMs(peer) is var inner and >= 0
        ? inner + (int)(2000 * _quality.DelaySeconds)
        : -1;

    public void Dispose() => _inner.Dispose();

    private void Hold(int peer, ReadOnlySpan<byte> message, Delivery delivery)
    {
        var now = _now();
        var isLost = _random.NextDouble() < _quality.Loss;
        double due;
        if (delivery == Delivery.Reliable)
        {
            // A lost reliable message is sent again, and everything after it has to wait for it.
            due = now + _quality.DelaySeconds + (isLost ? Math.Max(0.1, 2 * _quality.DelaySeconds) : 0);
            due = Math.Max(due, _lastReliable.GetValueOrDefault(peer));
            _lastReliable[peer] = due;
        }
        else
        {
            if (isLost) return;
            due = now + _quality.DelaySeconds + _random.NextDouble() * _quality.JitterSeconds;
        }
        _held.Enqueue((peer, message.ToArray(), delivery), (due, _order++));
    }
}
