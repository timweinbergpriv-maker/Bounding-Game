using System.Numerics;
using Bounding.Sim;

namespace Bounding.Net;

public enum ClientState : byte
{
    Connecting,
    Joined,

    /// <summary>The line broke during the match, and the game is calling the host again. The picture stands still.</summary>
    Rejoining,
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

    /// <summary>The connection broke off during the match and did not come back.</summary>
    ConnectionLost,

    /// <summary>The host ended the match or closed his game.</summary>
    HostLeft,
}

/// <param name="DelayTicks">How far the picture runs behind the host. 0 picks two snapshots and a tick.</param>
/// <param name="Name">What this player calls himself towards the others. May be empty.</param>
public sealed record ClientOptions(int DelayTicks = 0, string Name = "");

/// <summary>
/// A client's side of a network match. It has no simulation: it shows what the host reports
/// and sends the player's commands there.
/// </summary>
public sealed class ClientSession : IGameSession, IRematch, IPlayOn, ISharedLead, ITeamTalk, IDisposable
{
    private readonly ITransport _transport;
    private readonly ClientOptions _options;
    private TextTable _texts = new();
    private PieceCollector _pieces = new();
    private readonly List<WireSnapshot> _kept = [];
    private readonly List<WireEvent> _events = [];
    private readonly ByteWriter _writer = new();
    private readonly TalkLog _talk = new();
    private readonly string _name;
    private Welcome? _welcome;

    /// <summary>The match the picture shows. It lags behind <see cref="_welcome"/> until the first snapshot of a new match is in.</summary>
    private int _shownMatch;
    private GameMap? _map;
    private WreckState[] _wrecks = [];
    private Playback? _playback;
    private int _host = -1;
    private int _newestTick = -1;
    private int _eventsThrough = -1;

    /// <summary>The squads this player leads, or null where he leads every squad of his side.</summary>
    private HashSet<int>? _led;

    public ClientSession(ITransport transport, ClientOptions? options = null)
    {
        _transport = transport;
        _options = options ?? new ClientOptions();
        _name = Member.Clean(_options.Name);
        transport.Connected += Greet;
        transport.Disconnected += Part;
        transport.Received += Receive;
    }

    public event Action<Snapshot>? Ticked;
    public event Action? Restarted;
    public event Action? LeadChanged;

    public ClientState State { get; private set; }
    public ClientProblem Problem { get; private set; }

    /// <summary>True once the match can be shown. Before that, only the state and the problem may be asked for.</summary>
    public bool IsReady => _playback?.Current is not null;

    /// <remarks>The same player in every match on this line: the host keeps the places.</remarks>
    public int Player => (_welcome ?? throw NotReady()).Player;
    public GameMap Map => _map ?? throw NotReady();
    public Snapshot Previous => _playback?.Previous ?? throw NotReady();
    public Snapshot Current => _playback?.Current ?? throw NotReady();
    public float Blend => _playback?.Blend ?? 0;

    public bool WantsRematch { get; private set; }
    public bool OtherWantsRematch { get; private set; }
    public bool CanRematch => State == ClientState.Joined;

    public bool WantsToPlayOn { get; private set; }
    public bool OthersWantToPlayOn { get; private set; }
    public bool CanPlayOn => State == ClientState.Joined && _playback?.Current?.Operation is { Winner: >= 0, Defence: null };

    public bool IsShared => _led is not null;

    public bool Leads(int squad) => _led?.Contains(squad) ?? true;

    public void HandOver(int[] squads)
    {
        if (State != ClientState.Joined || _led is null) return;
        int[] own = [.. squads.Where(_led.Contains).Distinct().Take(HostSession.MostSquadsInMessage)];
        if (own.Length == 0) return;
        _writer.Clear();
        _writer.Byte((byte)MessageType.HandOver);
        _writer.UInt(own.Length);
        foreach (var squad in own) _writer.UInt(squad);
        Transmit(_writer.Written, Delivery.Reliable);
    }

    /// <summary>Who is in the match, once the host has said so.</summary>
    public Places? Places { get; private set; }

    /// <summary>True while this player may still go over to the other side: before the match begins, if a place is free there.</summary>
    public bool CanChangeSide => State == ClientState.Joined && IsReady && Current.Tick == 0
        && Places is { IsRunning: false } places && places.People[1 - Player] < places.Room[1 - Player];

    /// <summary>Asks the host for a place on the other side. If he gives it, the match comes anew, seen from there.</summary>
    public void ChangeSide()
    {
        if (!CanChangeSide) return;
        _writer.Clear();
        _writer.Byte((byte)MessageType.ChangeSide);
        Transmit(_writer.Written, Delivery.Reliable);
    }

    public Member Self => new(_welcome?.Player ?? 0, Places?.Seat ?? 0, _name);

    public IReadOnlyList<Member> Members => Places is { Members.Length: > 0 } places ? places.Members : [Self];

    public IReadOnlyList<Talk> Lines => _talk.Lines;

    /// <remarks>The line shows up here once the host has passed it on.</remarks>
    public void Say(string text, bool toAll)
    {
        if (State != ClientState.Joined || Talk.Clean(text) is not { Length: > 0 } line) return;
        _writer.Clear();
        TalkLog.WriteSay(_writer, line, toAll);
        Transmit(_writer.Written, Delivery.Reliable);
    }

    public void Point(Vector2 place)
    {
        if (State != ClientState.Joined || !TalkLog.IsPlace(place)) return;
        _writer.Clear();
        TalkLog.WritePoint(_writer, place);
        Transmit(_writer.Written, Delivery.Reliable);
    }

    public event Action<Talk>? Said;
    public event Action<Member, Vector2>? Pointed;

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
        // The host forgets the wishes as soon as the match goes on. What the others want he tells himself.
        if (!CanPlayOn) WantsToPlayOn = false;
        ShowMap();
        _transport.Flush();
    }

    public void AskForRematch() => Wish(true);

    public void TakeBackRematch() => Wish(false);

    public void AskToPlayOn() => WishToPlayOn(true);

    public void TakeBackPlayOn() => WishToPlayOn(false);

    public void Dispose() => _transport.Dispose();

    private void WishToPlayOn(bool wants)
    {
        if (!CanPlayOn || WantsToPlayOn == wants) return;
        WantsToPlayOn = wants;
        _writer.Clear();
        _writer.Byte((byte)MessageType.PlayOn);
        _writer.Byte((byte)(wants ? 1 : 0));
        Transmit(_writer.Written, Delivery.Reliable);
    }

    private void Wish(bool wants)
    {
        if (State != ClientState.Joined || WantsRematch == wants) return;
        WantsRematch = wants;
        _writer.Clear();
        _writer.Byte((byte)MessageType.Rematch);
        _writer.Byte((byte)(wants ? 1 : 0));
        Transmit(_writer.Written, Delivery.Reliable);
    }

    /// <summary>The weather, ruins and holes in walls have to be in the map here as well, for lines of sight, ways and heights.</summary>
    private void ShowMap()
    {
        if (_map is null || _playback?.Current is not { } current) return;
        if (_map.Weather != current.Weather) _map.Show(current.Weather);
        if (current.Wrecks == _wrecks) return;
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

    private void Part(int peer, DisconnectCause cause)
    {
        _host = -1;
        switch (State)
        {
            case ClientState.Connecting:
                Lose(cause == DisconnectCause.Refused ? ClientProblem.OtherVersion : ClientProblem.Unreachable);
                break;
            // A host who goes says so. Silence means the line, and that may come back.
            case ClientState.Joined when cause == DisconnectCause.TimedOut && _transport.Rejoin():
                State = ClientState.Rejoining;
                (WantsRematch, OtherWantsRematch) = (false, false);
                (WantsToPlayOn, OthersWantToPlayOn) = (false, false);
                break;
            case ClientState.Joined:
                Lose(cause == DisconnectCause.TimedOut ? ClientProblem.ConnectionLost : ClientProblem.HostLeft);
                break;
            case ClientState.Rejoining:
                Lose(cause == DisconnectCause.Refused ? ClientProblem.OtherVersion : ClientProblem.ConnectionLost);
                break;
        }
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
                case MessageType.Welcome when delivery == Delivery.Reliable:
                    Join(Welcome.Read(ref reader));
                    break;
                case MessageType.Refusal when State != ClientState.Joined && delivery == Delivery.Reliable:
                    // Coming back to a host who has taken someone else meanwhile ends the same way.
                    Lose(reader.Byte() == (byte)Refusal.Full ? ClientProblem.Full : ClientProblem.OtherVersion);
                    _transport.Disconnect(_host);
                    break;
                case MessageType.RematchWish when delivery == Delivery.Reliable:
                    OtherWantsRematch = reader.Byte() != 0;
                    break;
                case MessageType.PlayOnWish when delivery == Delivery.Reliable:
                    OthersWantToPlayOn = reader.Byte() != 0;
                    break;
                case MessageType.Places when delivery == Delivery.Reliable:
                    Places = Places.Read(ref reader);
                    break;
                case MessageType.Said when delivery == Delivery.Reliable:
                    var talk = new Talk(TalkLog.ReadMember(ref reader), reader.Flag(), TalkLog.ReadText(ref reader));
                    reader.End();
                    if (talk.Text.Length == 0) break;
                    _talk.Add(talk);
                    Said?.Invoke(talk);
                    break;
                case MessageType.Pointed when delivery == Delivery.Reliable:
                    var from = TalkLog.ReadMember(ref reader);
                    var place = TalkLog.ReadPlace(ref reader);
                    reader.End();
                    if (TalkLog.IsPlace(place)) Pointed?.Invoke(from, place);
                    break;
                case MessageType.Lead when delivery == Delivery.Reliable:
                    var isShared = reader.Byte() != 0;
                    var led = new HashSet<int>();
                    for (var count = reader.UInt(HostSession.MostSquadsInMessage); count > 0; count--) led.Add(reader.UInt(int.MaxValue));
                    reader.End();
                    _led = isShared ? led : null;
                    LeadChanged?.Invoke();
                    break;
                case MessageType.Text when delivery == Delivery.Reliable:
                    var number = reader.UInt(TextTable.Limit);
                    _texts.Learn(number, reader.Text(4 * TextTable.LongestText));
                    break;
                case MessageType.Snapshot or MessageType.SnapshotOdd:
                    // A straggler of the match before travels under the other type.
                    if (message[0] == (byte?)_welcome?.SnapshotType) Show(reader.Rest());
                    break;
                case MessageType.Piece:
                    if (_pieces.Add(reader.Rest()) is { Length: > 0 } whole && whole[0] == (byte?)_welcome?.SnapshotType) Show(whole.AsSpan(1));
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
        var isSameMatch = _welcome is { } before && before.Match == welcome.Match && before.Map == welcome.Map && before.Conditions == welcome.Conditions && before.Player == welcome.Player;
        // A host only knows what he has told on this line: his numbers for texts and his snapshots begin anew.
        (_texts, _pieces) = (new TextTable(), new PieceCollector());
        _kept.Clear();
        (WantsRematch, OtherWantsRematch) = (false, false);
        (WantsToPlayOn, OthersWantToPlayOn) = (false, false);
        // The host says anew which squads are led from here, if he shares them out at all.
        _led = null;
        State = ClientState.Joined;
        // A host only knows who has just come in by what he is told on this line.
        if (_name.Length > 0)
        {
            _writer.Clear();
            _writer.Byte((byte)MessageType.Name);
            _writer.Text(_name);
            Transmit(_writer.Written, Delivery.Reliable);
        }
        if (_welcome is null)
        {
            _welcome = welcome;
            _shownMatch = welcome.Match;
            Begin();
            return;
        }
        _welcome = welcome;
        if (isSameMatch)
        {
            // Back in the match that was running: the picture goes on where it stood.
            _playback?.Forgive();
            return;
        }
        // Another match. The old one stays in the picture until the first snapshot of the new one is in.
        (_newestTick, _eventsThrough) = (-1, -1);
    }

    private void Begin()
    {
        var welcome = _welcome!;
        _map = MatchSetup.CreateMap(welcome.Map, welcome.Conditions);
        _map.KeepRoads();
        _wrecks = [];
        var delay = _options.DelayTicks > 0 ? _options.DelayTicks : 2 * welcome.TicksPerSnapshot + 1;
        _playback = new Playback(welcome.TicksPerSecond, welcome.TicksPerSnapshot, delay);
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
        if (_shownMatch != _welcome!.Match)
        {
            _shownMatch = _welcome.Match;
            Begin();
            _playback.Add(snapshot);
            // So that the new match can be asked for at once, like a session that has just become ready.
            _playback.Advance(0, null);
            // Whoever listened did so to the old match. The view is made anew and listens again.
            var restarted = Restarted;
            (Ticked, Restarted, LeadChanged, Said, Pointed) = (null, null, null, null, null);
            restarted?.Invoke();
        }
        else
        {
            _playback.Add(snapshot);
        }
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
