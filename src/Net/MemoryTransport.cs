namespace Bounding.Net;

/// <summary>
/// A network inside one program, without loss or delay: one host and any number of clients.
/// For tests, and for trying things out without sockets.
/// </summary>
public sealed class MemoryNetwork
{
    private readonly End _host;
    private int _clients;

    public MemoryNetwork(int maxUnreliableSize = 1200)
    {
        MaxUnreliableSize = maxUnreliableSize;
        _host = new End(this);
    }

    public int MaxUnreliableSize { get; }

    public ITransport Host => _host;

    /// <summary>A new client, connected to the host. Its only peer, the host, has the number 0.</summary>
    public ITransport Join()
    {
        var client = new End(this);
        var number = ++_clients;
        client.Link(0, _host, number);
        _host.Link(number, client, 0);
        return client;
    }

    private sealed class End(MemoryNetwork network) : ITransport
    {
        private readonly Dictionary<int, (End End, int Me)> _peers = [];
        private readonly Queue<Action> _inbox = new();

        public event Action<int>? Connected;
        public event Action<int, DisconnectCause>? Disconnected;
        public event MessageHandler? Received;

        public void Link(int number, End other, int me)
        {
            _peers[number] = (other, me);
            _inbox.Enqueue(() => Connected?.Invoke(number));
        }

        public void Poll()
        {
            // Only what is here now: an answer given meanwhile is for the other side's next turn.
            for (var count = _inbox.Count; count > 0; count--) _inbox.Dequeue()();
        }

        public void Send(int peer, ReadOnlySpan<byte> message, Delivery delivery)
        {
            if (!_peers.TryGetValue(peer, out var other)) return;
            if (delivery == Delivery.Unreliable && message.Length > network.MaxUnreliableSize)
                throw new ArgumentException("Message too large for one packet.");
            var copy = message.ToArray();
            other.End._inbox.Enqueue(() =>
            {
                if (other.End._peers.ContainsKey(other.Me)) other.End.Received?.Invoke(other.Me, copy, delivery);
            });
        }

        public void Flush()
        {
        }

        public void Disconnect(int peer)
        {
            if (!_peers.Remove(peer, out var other)) return;
            other.End._inbox.Enqueue(() =>
            {
                if (other.End._peers.Remove(other.Me)) other.End.Disconnected?.Invoke(other.Me, DisconnectCause.Closed);
            });
        }

        public int MaxUnreliableSize(int peer) => network.MaxUnreliableSize;

        public int RoundTripMs(int peer) => 0;

        public void Dispose()
        {
            foreach (var peer in _peers.Keys.ToList()) Disconnect(peer);
        }
    }
}
