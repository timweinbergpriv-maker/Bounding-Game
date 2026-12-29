using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using LiteNetLib;
using LiteNetLib.Layers;

namespace Bounding.Net;

/// <summary>What the transport knows about its own address on the internet.</summary>
public enum AddressSearch : byte
{
    /// <summary>Nobody was asked.</summary>
    None,
    Asking,
    Known,

    /// <summary>No server answered: there is no way out, or something blocks it.</summary>
    Failed,
}

/// <summary>Messages over UDP, with LiteNetLib doing the connection and the reliable part.</summary>
public sealed class UdpTransport : ITransport
{
    private const string Key = "Bounding";

    /// <summary>Seconds between two knocks at a door, and between two questions to a server that stays silent.</summary>
    private const double KnockEvery = 0.3;

    /// <summary>Routers forget a way through after half a minute without traffic at the earliest. Asking again keeps it.</summary>
    private const double AskEvery = 15;
    private const double AnswerWithin = 3;

    /// <summary>
    /// How long both sides keep calling each other after the line broke. Long enough for a router
    /// that starts anew, short enough that nobody waits in front of a match that will not come back.
    /// </summary>
    public const double RejoinSeconds = 120;

    private static readonly byte[] KnockMessage = "Bounding"u8.ToArray();

    private readonly EventBasedNetListener _listener = new();
    private readonly Servers _servers = new();
    private readonly NetManager _manager;
    private readonly Dictionary<int, NetPeer> _peers = [];
    private readonly List<NetPeer> _attempts = [];
    private readonly List<IPEndPoint> _ways = [];
    private readonly List<(IPEndPoint To, double Until)> _knocks = [];
    private readonly Dictionary<IPEndPoint, IPEndPoint> _seenBy = [];
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly int _mostPeers;
    private readonly bool _joins;
    private Task<IPEndPoint[]>? _lookup;
    private IPEndPoint[]? _asked;
    private DisconnectCause _worstFailure = DisconnectCause.Unreachable;
    private double _nextKnock;
    private double _nextQuestion;
    private double _askedSince;
    private bool _failedToConnect;

    private UdpTransport(int mostPeers, bool joins)
    {
        _mostPeers = mostPeers;
        _joins = joins;
        _manager = new NetManager(_listener, _servers) { AutoRecycle = true };
        _listener.ConnectionRequestEvent += request =>
        {
            if (_manager.ConnectedPeersCount < _mostPeers) request.AcceptIfKey(Key);
            else request.Reject();
        };
        _listener.PeerConnectedEvent += peer =>
        {
            _peers[peer.Id] = peer;
            _knocks.RemoveAll(knock => knock.To.Address.Equals(peer.Address) && knock.To.Port == peer.Port);
            if (_joins)
            {
                // The way that worked is the first to try should the line break.
                var way = new IPEndPoint(peer.Address, peer.Port);
                _ways.Remove(way);
                _ways.Insert(0, way);
                // One way in is enough. The others are given up without a word.
                _attempts.Remove(peer);
                var others = _attempts.ToList();
                _attempts.Clear();
                foreach (var other in others) _manager.DisconnectPeerForce(other);
            }
            Connected?.Invoke(peer.Id);
        };
        _listener.PeerDisconnectedEvent += (peer, info) =>
        {
            var cause = info.Reason switch
            {
                DisconnectReason.Timeout => DisconnectCause.TimedOut,
                DisconnectReason.ConnectionRejected or DisconnectReason.InvalidProtocol => DisconnectCause.Refused,
                DisconnectReason.ConnectionFailed or DisconnectReason.HostUnreachable or DisconnectReason.NetworkUnreachable
                    or DisconnectReason.UnknownHost => DisconnectCause.Unreachable,
                _ => DisconnectCause.Closed,
            };
            // A name nobody knows ends here without a peer.
            var id = peer?.Id ?? 0;
            if (_peers.Remove(id) || !_joins)
            {
                // He did not say goodbye, so he may try to come back. A router in front of this game
                // only lets him in again while this game keeps calling at his door.
                if (!_joins && cause == DisconnectCause.TimedOut && peer is not null) Knock([new IPEndPoint(peer.Address, peer.Port)], RejoinSeconds);
                Disconnected?.Invoke(id, cause);
                return;
            }
            // One of several ways in has failed. Only when the last one has, there is something to tell.
            if (cause == DisconnectCause.Refused) _worstFailure = cause;
            if (peer is null) _attempts.Clear();
            else if (!_attempts.Remove(peer)) return;
            if (_attempts.Count == 0) Disconnected?.Invoke(id, _worstFailure);
        };
        _listener.NetworkReceiveEvent += (peer, reader, _, method) => Received?.Invoke(peer.Id, reader.GetRemainingBytesSpan(),
            method == DeliveryMethod.ReliableOrdered ? Delivery.Reliable : Delivery.Unreliable);
    }

    public event Action<int>? Connected;
    public event Action<int, DisconnectCause>? Disconnected;
    public event MessageHandler? Received;

    /// <summary>The port in use, which differs from the one asked for when that was 0.</summary>
    public int Port => _manager.LocalPort;

    public AddressSearch Search { get; private set; }

    /// <summary>Where the internet sees what leaves this port, once a server has told.</summary>
    public IPEndPoint? PublicEndPoint { get; private set; }

    /// <summary>
    /// False if the router gives this port another number for every destination. Then the other
    /// player cannot know where to call, and only he can be the one who is called.
    /// </summary>
    public bool KeepsPort { get; private set; } = true;

    /// <summary>True while <see cref="Knock"/> is still at it.</summary>
    public bool IsKnocking => _knocks.Count > 0;

    /// <summary>
    /// True if the internet sees this port under its own number, and under the same one from everywhere. That is
    /// how an ordinary home router does it, and two games that call each other over IPv4 get through there.
    /// </summary>
    public bool IsPlainlyReached => PublicEndPoint is { } seen && KeepsPort && seen.Port == Port;

    /// <summary>Every way this game may be reached by, as far as known by now, to pass on to the other player.</summary>
    /// <param name="answerTo">The invitation this is the answer to. Without one it is an invitation itself.</param>
    public Invite Describe(Invite? answerTo = null)
    {
        IPEndPoint? Here(IPAddress? address) => address is null ? null : new IPEndPoint(address, Port);
        // The IPv6 address makes a code three times as long. So it only goes in where it may be needed: into an
        // invitation when IPv4 alone looks doubtful here, and into an answer when the host has given his.
        var withGlobal = answerTo is null ? !IsPlainlyReached : answerTo.Global is not null;
        return new Invite(PublicEndPoint, Here(Addresses.InHomeNetwork()), withGlobal ? Here(Addresses.TowardsInternet()) : null, answerTo is not null);
    }

    /// <summary>Waits for clients on the given port. Port 0 takes any free one.</summary>
    public static UdpTransport Host(int port = Protocol.DefaultPort, int mostPeers = 8)
    {
        var transport = new UdpTransport(mostPeers, joins: false);
        if (!transport._manager.Start(port))
        {
            transport.Dispose();
            throw new PortInUseException(port);
        }
        return transport;
    }

    /// <summary>Connects to a host. Whether that worked is told by the events.</summary>
    public static UdpTransport Join(string address, int port = Protocol.DefaultPort)
    {
        var transport = new UdpTransport(mostPeers: 0, joins: true);
        try
        {
            if (!transport._manager.Start()) throw new InvalidOperationException("No free port.");
            if (transport._manager.Connect(address, port, Key) is { } attempt)
            {
                transport._attempts.Add(attempt);
                transport._ways.Add(new IPEndPoint(attempt.Address, attempt.Port));
            }
        }
        catch (Exception problem) when (problem is SocketException or ArgumentException or InvalidOperationException)
        {
            // An address that does not exist. Said with the first Poll, like every other failure.
            transport._failedToConnect = true;
        }
        return transport;
    }

    /// <summary>Connects to a host that may be reached in several ways, and takes the first that answers.</summary>
    /// <param name="patience">
    /// How long to keep calling. A host behind a router only hears the call after he has called
    /// back himself, and for that a person has to pass on an answer first.
    /// </param>
    public static UdpTransport Join(IEnumerable<IPEndPoint> ways, TimeSpan patience)
    {
        var transport = new UdpTransport(mostPeers: 0, joins: true);
        transport._manager.MaxConnectAttempts = Math.Max(1, (int)(patience.TotalMilliseconds / transport._manager.ReconnectDelay));
        try
        {
            // From the port of the game if it is free: then the answer to an invitation is as short as the invitation.
            if (!transport._manager.Start(Protocol.DefaultPort) && !transport._manager.Start()) throw new InvalidOperationException("No free port.");
            transport._ways.AddRange(ways.Distinct());
            foreach (var way in transport._ways)
                if (transport._manager.Connect(way, Key) is { } attempt) transport._attempts.Add(attempt);
        }
        catch (Exception problem) when (problem is SocketException or ArgumentException or InvalidOperationException)
        {
            // One way that this computer cannot even try, such as IPv6 without IPv6. The others still count.
        }
        if (transport._attempts.Count == 0) transport._failedToConnect = true;
        return transport;
    }

    /// <summary>
    /// Calls the host again from the same port, so that the routers on the way still know this game.
    /// The way that worked last is tried along with all others.
    /// </summary>
    public bool Rejoin()
    {
        if (!_joins || _peers.Count > 0 || _attempts.Count > 0 || _ways.Count == 0) return false;
        _manager.MaxConnectAttempts = Math.Max(1, (int)(RejoinSeconds * 1000 / _manager.ReconnectDelay));
        _worstFailure = DisconnectCause.Unreachable;
        foreach (var way in _ways)
        {
            try
            {
                if (_manager.Connect(way, Key) is { } attempt) _attempts.Add(attempt);
            }
            catch (Exception problem) when (problem is SocketException or ArgumentException or InvalidOperationException)
            {
                // A way this computer cannot try any more, such as one over a network that is gone.
            }
        }
        return _attempts.Count > 0;
    }

    /// <summary>
    /// Asks public servers where the internet sees this port, and keeps asking so that the router
    /// keeps the way open. The answer comes with a later <see cref="Poll"/>.
    /// </summary>
    /// <param name="servers">For tests. Otherwise the servers of <see cref="Stun.Servers"/>.</param>
    public void AskForAddress(IEnumerable<IPEndPoint>? servers = null)
    {
        if (Search != AddressSearch.None) return;
        Search = AddressSearch.Asking;
        _lookup = servers is not null ? Task.FromResult(servers.ToArray()) : Task.Run(LookUp);
    }

    /// <summary>
    /// Calls at these addresses for a while. Nobody there has to answer: it makes the own router
    /// expect an answer from there, so the other player's call gets through.
    /// </summary>
    public void Knock(IEnumerable<IPEndPoint> doors, double seconds = 30)
    {
        var until = _clock.Elapsed.TotalSeconds + seconds;
        foreach (var door in doors.Distinct())
        {
            _knocks.RemoveAll(knock => knock.To.Equals(door));
            _knocks.Add((door, until));
        }
        _nextKnock = 0;
    }

    public void Poll()
    {
        if (_failedToConnect)
        {
            _failedToConnect = false;
            Disconnected?.Invoke(0, DisconnectCause.Unreachable);
        }
        var now = _clock.Elapsed.TotalSeconds;
        Ask(now);
        if (_knocks.Count > 0 && now >= _nextKnock)
        {
            _nextKnock = now + KnockEvery;
            _knocks.RemoveAll(knock => knock.Until < now);
            foreach (var (door, _) in _knocks) TrySend(KnockMessage, door);
        }
        _manager.PollEvents();
    }

    public void Send(int peer, ReadOnlySpan<byte> message, Delivery delivery)
    {
        if (_peers.TryGetValue(peer, out var to))
            to.Send(message, delivery == Delivery.Reliable ? DeliveryMethod.ReliableOrdered : DeliveryMethod.Unreliable);
    }

    public void Flush() => _manager.TriggerUpdate();

    public void Disconnect(int peer)
    {
        if (_peers.TryGetValue(peer, out var to)) _manager.DisconnectPeer(to);
    }

    public int MaxUnreliableSize(int peer) =>
        _peers.TryGetValue(peer, out var to) ? to.GetMaxSinglePacketSize(DeliveryMethod.Unreliable) : 0;

    public int RoundTripMs(int peer) => _peers.TryGetValue(peer, out var to) ? to.RoundTripTime : -1;

    public void Dispose() => _manager.Stop();

    private static IPEndPoint[] LookUp()
    {
        var found = new List<IPEndPoint>();
        foreach (var (name, port) in Stun.Servers)
        {
            try
            {
                // Home routers translate IPv4 only. IPv6 addresses are the same everywhere and need no asking.
                if (Dns.GetHostAddresses(name, AddressFamily.InterNetwork) is [var address, ..]) found.Add(new IPEndPoint(address, port));
            }
            catch (Exception problem) when (problem is SocketException or ArgumentException)
            {
                // No internet, or this server is gone. The other one will do.
            }
        }
        return [.. found];
    }

    private void Ask(double now)
    {
        if (_lookup is not { IsCompleted: true }) return;
        if (_asked is null)
        {
            _asked = _lookup.IsCompletedSuccessfully ? _lookup.Result : [];
            _askedSince = now;
            foreach (var server in _asked) _servers.Add(server);
        }
        while (_servers.Answers.TryDequeue(out var answer))
        {
            _seenBy[answer.Server] = answer.Seen;
            // The first server of the list counts, so that the address does not flip between two.
            PublicEndPoint = _asked.Where(_seenBy.ContainsKey).Select(server => _seenBy[server]).First();
            KeepsPort = _seenBy.Values.Distinct().Count() == 1;
            Search = AddressSearch.Known;
        }
        if (Search == AddressSearch.Asking && (_asked.Length == 0 || now - _askedSince > AnswerWithin)) Search = AddressSearch.Failed;
        if (now < _nextQuestion) return;
        // Until the answers are in, ask often: a question may get lost like any packet.
        _nextQuestion = now + (_seenBy.Count < _asked.Length && now - _askedSince < AnswerWithin ? KnockEvery : AskEvery);
        foreach (var server in _asked) TrySend(Stun.Ask(_servers.Expect(server)), server);
    }

    private void TrySend(byte[] message, IPEndPoint to)
    {
        try
        {
            _manager.SendUnconnectedMessage(message, to);
        }
        catch (SocketException)
        {
            // No way to there from here, such as an IPv6 address on a computer without IPv6.
        }
    }

    /// <summary>
    /// Lets questions to address servers out through the game's own port, and takes their answers
    /// out of what arrives there. Only the port the game plays on has the address that matters.
    /// </summary>
    private sealed class Servers() : PacketLayerBase(0)
    {
        private readonly ConcurrentDictionary<IPEndPoint, bool> _known = [];
        private readonly ConcurrentDictionary<string, IPEndPoint> _open = [];

        public ConcurrentQueue<(IPEndPoint Server, IPEndPoint Seen)> Answers { get; } = [];

        public void Add(IPEndPoint server) => _known[server] = true;

        /// <summary>The mark for the next question to this server.</summary>
        public byte[] Expect(IPEndPoint server)
        {
            // Questions that were never answered would pile up otherwise.
            if (_open.Count > 64) _open.Clear();
            var mark = RandomNumberGenerator.GetBytes(Stun.TransactionLength);
            _open[Convert.ToHexString(mark)] = server;
            return mark;
        }

        public override void ProcessInboundPacket(ref IPEndPoint endPoint, ref byte[] data, ref int length)
        {
            var packet = data.AsSpan(0, length);
            if (!Stun.IsAnswer(packet, out var mark) || !_open.TryRemove(Convert.ToHexString(mark), out var server)) return;
            if (Stun.ReadAddress(packet) is { } seen) Answers.Enqueue((server, seen));
            // Not for the game.
            length = 0;
        }

        public override void ProcessOutBoundPacket(ref IPEndPoint endPoint, ref byte[] data, ref int offset, ref int length)
        {
            // The game's library puts one byte of its own in front, which such a server would not understand.
            if (length < 2 || !_known.ContainsKey(endPoint)) return;
            offset++;
            length--;
        }
    }
}

/// <summary>Another program on this computer already has the port.</summary>
public sealed class PortInUseException(int port) : InvalidOperationException($"Port {port} is in use.")
{
    public int Port { get; } = port;
}
