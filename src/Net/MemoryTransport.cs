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

    /// <summary>While true nobody gets through to the host, as if his line were dead.</summary>
    public bool IsDown { get; set; }

    public ITransport Host => _host;

    /// <summary>A new client, connected to the host. Its only peer, the host, has the number 0.</summary>
    public ITransport Join()
    {
        var client = new End(this) { Joins = true };
        Connect(client);
        return client;
    }

    /// <summary>The line between this client and the host breaks without a word, as when a cable is pulled.</summary>
    public void Cut(ITransport client) => ((End)client).Break(0, DisconnectCause.TimedOut);

    private void Connect(End client)
    {
        var number = ++_clients;
        client.Link(0, _host, number);
        _host.Link(number, client, 0);
    }

    private sealed class End(MemoryNetwork network) : ITransport
    {
        private readonly Dictionary<int, (End End, int Me)> _peers = [];
        private readonly Queue<Action> _inbox = new();

        public event Action<int>? Connected;
        public event Action<int, DisconnectCause>? Disconnected;
        public event MessageHandler? Received;

        public bool Joins { get; init; }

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

        /// <summary>Both ends notice by themselves that the other one is gone.</summary>
        public void Break(int peer, DisconnectCause cause)
        {
            if (!_peers.Remove(peer, out var other)) return;
            _inbox.Enqueue(() => Disconnected?.Invoke(peer, cause));
            other.End._inbox.Enqueue(() =>
            {
                if (other.End._peers.Remove(other.Me)) other.End.Disconnected?.Invoke(other.Me, cause);
            });
        }

        public bool Rejoin()
        {
            if (!Joins || _peers.Count > 0) return false;
            if (network.IsDown) _inbox.Enqueue(() => Disconnected?.Invoke(0, DisconnectCause.Unreachable));
            else network.Connect(this);
            return true;
        }

        public int MaxUnreliableSize(int peer) => network.MaxUnreliableSize;

        public int RoundTripMs(int peer) => 0;

        public void Dispose()
        {
            foreach (var peer in _peers.Keys.ToList()) Disconnect(peer);
        }
    }
}
