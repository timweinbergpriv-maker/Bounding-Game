using LiteNetLib;

namespace Bounding.Net;

/// <summary>Messages over UDP, with LiteNetLib doing the connection and the reliable part.</summary>
public sealed class UdpTransport : ITransport
{
    private const string Key = "Bounding";

    private readonly EventBasedNetListener _listener = new();
    private readonly NetManager _manager;
    private readonly Dictionary<int, NetPeer> _peers = [];
    private readonly int _mostPeers;
    private bool _failedToConnect;

    private UdpTransport(int mostPeers)
    {
        _mostPeers = mostPeers;
        _manager = new NetManager(_listener) { AutoRecycle = true };
        _listener.ConnectionRequestEvent += request =>
        {
            if (_manager.ConnectedPeersCount < _mostPeers) request.AcceptIfKey(Key);
            else request.Reject();
        };
        _listener.PeerConnectedEvent += peer =>
        {
            _peers[peer.Id] = peer;
            Connected?.Invoke(peer.Id);
        };
        _listener.PeerDisconnectedEvent += (peer, info) =>
        {
            // A name nobody knows ends here without a peer.
            var id = peer?.Id ?? 0;
            _peers.Remove(id);
            Disconnected?.Invoke(id, info.Reason switch
            {
                DisconnectReason.Timeout => DisconnectCause.TimedOut,
                DisconnectReason.ConnectionRejected or DisconnectReason.InvalidProtocol => DisconnectCause.Refused,
                DisconnectReason.ConnectionFailed or DisconnectReason.HostUnreachable or DisconnectReason.NetworkUnreachable
                    or DisconnectReason.UnknownHost => DisconnectCause.Unreachable,
                _ => DisconnectCause.Closed,
            });
        };
        _listener.NetworkReceiveEvent += (peer, reader, _, method) => Received?.Invoke(peer.Id, reader.GetRemainingBytesSpan(),
            method == DeliveryMethod.ReliableOrdered ? Delivery.Reliable : Delivery.Unreliable);
    }

    public event Action<int>? Connected;
    public event Action<int, DisconnectCause>? Disconnected;
    public event MessageHandler? Received;

    /// <summary>The port in use, which differs from the one asked for when that was 0.</summary>
    public int Port => _manager.LocalPort;

    /// <summary>Waits for clients on the given port. Port 0 takes any free one.</summary>
    public static UdpTransport Host(int port = Protocol.DefaultPort, int mostPeers = 8)
    {
        var transport = new UdpTransport(mostPeers);
        if (!transport._manager.Start(port))
        {
            transport.Dispose();
            throw new InvalidOperationException($"Port {port} is in use.");
        }
        return transport;
    }

    /// <summary>Connects to a host. Whether that worked is told by the events.</summary>
    public static UdpTransport Join(string address, int port = Protocol.DefaultPort)
    {
        var transport = new UdpTransport(mostPeers: 0);
        try
        {
            if (!transport._manager.Start()) throw new InvalidOperationException("No free port.");
            transport._manager.Connect(address, port, Key);
        }
        catch (Exception problem) when (problem is System.Net.Sockets.SocketException or ArgumentException or InvalidOperationException)
        {
            // An address that does not exist. Said with the first Poll, like every other failure.
            transport._failedToConnect = true;
        }
        return transport;
    }

    public void Poll()
    {
        if (_failedToConnect)
        {
            _failedToConnect = false;
            Disconnected?.Invoke(0, DisconnectCause.Unreachable);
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
}
