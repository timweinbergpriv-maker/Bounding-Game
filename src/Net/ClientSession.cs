using Bounding.Sim;

namespace Bounding.Net;

public enum ClientState : byte
{
    Connecting,
    Joined,
    Lost,
}

public enum ClientProblem : byte
{
    None,

    /// <summary>Nobody answered at that address.</summary>
    Unreachable,

    /// <summary>The host runs another version of the game.</summary>
    OtherVersion,

    /// <summary>Every place in the match is taken.</summary>
    Full,

    /// <summary>The connection broke off during the match.</summary>
    ConnectionLost,
}

/// <param name="DelayTicks">How far the picture runs behind the host. 0 picks two snapshots and a tick.</param>
public sealed record ClientOptions(int DelayTicks = 0);

/// <summary>
/// A client's side of a network match. It has no simulation: it shows what the host reports
/// and sends the player's commands there.
/// </summary>
public sealed class ClientSession : IGameSession, IDisposable
{
    private readonly ITransport _transport;
    private readonly ClientOptions _options;
    private readonly TextTable _texts = new();
    private readonly PieceCollector _pieces = new();
    private readonly List<WireSnapshot> _kept = [];
    private readonly List<WireEvent> _events = [];
    private readonly ByteWriter _writer = new();
    private Welcome? _welcome;
    private GameMap? _map;
    private WreckState[] _wrecks = [];
    private Playback? _playback;
    private int _host = -1;
    private int _newestTick = -1;
    private int _eventsThrough = -1;

    public ClientSession(ITransport transport, ClientOptions? options = null)
    {
        _transport = transport;
        _options = options ?? new ClientOptions();
        transport.Connected += Greet;
        transport.Disconnected += (_, cause) => Lose(
            cause == DisconnectCause.Refused ? ClientProblem.OtherVersion
            : State == ClientState.Connecting ? ClientProblem.Unreachable
            : ClientProblem.ConnectionLost);
        transport.Received += Receive;
    }

    public event Action<Snapshot>? Ticked;

    public ClientState State { get; private set; }
    public ClientProblem Problem { get; private set; }

    /// <summary>True once the match can be shown. Before that, only the state and the problem may be asked for.</summary>
    public bool IsReady => _playback?.Current is not null;

    public int Player => (_welcome ?? throw NotReady()).Player;
    public GameMap Map => _map ?? throw NotReady();
    public Snapshot Previous => _playback?.Previous ?? throw NotReady();
    public Snapshot Current => _playback?.Current ?? throw NotReady();
    public float Blend => _playback?.Blend ?? 0;

    public Traffic Sent { get; } = new();
    public Traffic Received { get; } = new();

    /// <summary>The way to the host and back in milliseconds, or -1 when unknown.</summary>
    public int RoundTripMs => _host < 0 ? -1 : _transport.RoundTripMs(_host);

    /// <summary>How far the picture is behind the newest state received, in seconds.</summary>
    public double PictureDelaySeconds => _playback is null || _welcome is null ? 0 : _playback.Delay / _welcome.TicksPerSecond;

    public void Send(Command command)
    {
        if (State != ClientState.Joined) return;
        _writer.Clear();
        try
        {
            CommandWire.Write(_writer, command);
        }
        catch (ArgumentException)
        {
            // A number that is none. The host would refuse it anyway.
            return;
        }
        Transmit(_writer.Written, Delivery.Reliable);
    }

    public void Advance(double seconds)
    {
        _transport.Poll();
        Sent.Pass(seconds);
        Received.Pass(seconds);
        _playback?.Advance(seconds, Ticked);
        ShowWrecks();
        _transport.Flush();
    }

    public void Dispose() => _transport.Dispose();

    /// <summary>Ruins and holes in walls have to be in the map here as well, for lines of sight, ways and heights.</summary>
    private void ShowWrecks()
    {
        if (_map is null || _playback?.Current is not { } current || current.Wrecks == _wrecks) return;
        foreach (var wreck in current.Wrecks.Except(_wrecks)) _map.Show(wreck);
        _wrecks = current.Wrecks;
    }

    private static InvalidOperationException NotReady() => new("The match has not arrived yet.");

    private void Greet(int host)
    {
        _host = host;
        _writer.Clear();
        _writer.Byte((byte)MessageType.Hello);
        _writer.UInt(Protocol.Version);
        Transmit(_writer.Written, Delivery.Reliable);
    }

    private void Lose(ClientProblem problem)
    {
        if (State == ClientState.Lost) return;
        State = ClientState.Lost;
        Problem = problem;
    }

    private void Receive(int peer, ReadOnlySpan<byte> message, Delivery delivery)
    {
        if (peer != _host || message.IsEmpty) return;
        Received.Count(message.Length);
        try
        {
            var reader = new ByteReader(message);
            switch ((MessageType)reader.Byte())
            {
                case MessageType.Welcome when _welcome is null && delivery == Delivery.Reliable:
                    Join(Welcome.Read(ref reader));
                    break;
                case MessageType.Refusal when _welcome is null && delivery == Delivery.Reliable:
                    Lose(reader.Byte() == (byte)Refusal.Full ? ClientProblem.Full : ClientProblem.OtherVersion);
                    _transport.Disconnect(_host);
                    break;
                case MessageType.Text when delivery == Delivery.Reliable:
                    var number = reader.UInt(TextTable.Limit);
                    _texts.Learn(number, reader.Text(4 * TextTable.LongestText));
                    break;
                case MessageType.Snapshot:
                    Show(reader.Rest());
                    break;
                case MessageType.Piece:
                    if (_pieces.Add(reader.Rest()) is { Length: > 0 } whole && whole[0] == (byte)MessageType.Snapshot) Show(whole.AsSpan(1));
                    break;
            }
        }
        catch (WireException)
        {
            // A message that got garbled is as good as lost. The next snapshot makes up for it.
        }
    }

    private void Join(Welcome welcome)
    {
        if (welcome.TicksPerSecond != Simulation.TicksPerSecond || !MatchSetup.Knows(welcome.Map) || !welcome.Conditions.IsKnown)
        {
            Lose(ClientProblem.OtherVersion);
            _transport.Disconnect(_host);
            return;
        }
        _welcome = welcome;
        _map = MatchSetup.CreateMap(welcome.Map, welcome.Conditions);
        var delay = _options.DelayTicks > 0 ? _options.DelayTicks : 2 * welcome.TicksPerSnapshot + 1;
        _playback = new Playback(welcome.TicksPerSecond, welcome.TicksPerSnapshot, delay);
        State = ClientState.Joined;
    }

    private void Show(ReadOnlySpan<byte> bytes)
    {
        if (_playback is null) return;
        var (tick, baselineTick) = SnapshotCodec.Peek(bytes);
        if (tick <= _newestTick) return;

        WireSnapshot? baseline = null;
        if (baselineTick >= 0)
        {
            baseline = _kept.FindLast(kept => kept.Tick == baselineTick);
            if (baseline is null)
            {
                // Should not happen, as the host only builds on what was confirmed. Ask for a whole one.
                Confirm(-1);
                return;
            }
        }

        _events.Clear();
        var wire = SnapshotCodec.Read(bytes, baseline, _events);
        // Events go along until confirmed, so most have been seen before.
        var fresh = _events.Where(simEvent => simEvent.Tick > _eventsThrough);
        // A text of this snapshot is still on its way. The next snapshot will do, and brings the events again.
        if (!WireForm.HasAllTexts(wire, fresh, _texts)) return;
        var snapshot = WireForm.ToSnapshot(wire, fresh, _texts);

        _newestTick = _eventsThrough = tick;
        _kept.RemoveAll(kept => kept.Tick < tick - HostSession.HistoryTicks);
        _kept.Add(wire);
        _playback.Add(snapshot);
        Confirm(tick);
    }

    private void Confirm(int tick)
    {
        _writer.Clear();
        _writer.Byte((byte)MessageType.Received);
        _writer.UInt(tick + 1);
        Transmit(_writer.Written, Delivery.Unreliable);
    }

    private void Transmit(ReadOnlySpan<byte> message, Delivery delivery)
    {
        if (_host < 0) return;
        Sent.Count(message.Length);
        _transport.Send(_host, message, delivery);
    }
}
