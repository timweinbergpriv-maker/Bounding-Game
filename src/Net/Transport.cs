namespace Bounding.Net;

public enum Delivery : byte
{
    /// <summary>Arrives, and in the order sent. For what must not be lost: commands, the greeting.</summary>
    Reliable,

    /// <summary>May be lost, doubled or overtaken, but never waits for anything. For snapshots.</summary>
    Unreliable,
}

public enum DisconnectCause : byte
{
    Closed,
    TimedOut,
    Unreachable,
    Refused,
}

public delegate void MessageHandler(int peer, ReadOnlySpan<byte> message, Delivery delivery);

/// <summary>
/// Carries whole messages between this computer and its peers. Sessions only talk to this, so
/// the way the bytes travel (UDP now, Steam later, memory in tests) can change without them.
/// </summary>
public interface ITransport : IDisposable
{
    /// <summary>All three are raised from within <see cref="Poll"/>, never from another thread.</summary>
    event Action<int>? Connected;
    event Action<int, DisconnectCause>? Disconnected;
    event MessageHandler? Received;

    /// <summary>Hands out everything that arrived since the last call.</summary>
    void Poll();

    void Send(int peer, ReadOnlySpan<byte> message, Delivery delivery);

    /// <summary>Sends what is waiting now instead of with the next regular round.</summary>
    void Flush();

    void Disconnect(int peer);

    /// <summary>
    /// For the side that joined: calls the host again after the line to him broke. How that went is told
    /// by the events, like the first time. False if this line has no way to try.
    /// </summary>
    bool Rejoin() => false;

    /// <summary>The largest unreliable message that fits into one packet to this peer.</summary>
    int MaxUnreliableSize(int peer);

    /// <summary>Time for the way there and back in milliseconds, or -1 when unknown.</summary>
    int RoundTripMs(int peer);
}
