using System.Numerics;
using Bounding.Sim;

namespace Bounding.Net;

public enum HostState : byte
{
    /// <summary>A place is still free. The match stands still until it is taken.</summary>
    WaitingForPlayers,
    Running,
}

/// <summary>Why a place in the match is empty.</summary>
public enum Absence : byte
{
    /// <summary>Nobody has been there yet.</summary>
    NotYetThere,

    /// <summary>The player left, or his game was closed.</summary>
    Left,

    /// <summary>The line to him broke. His game may still be running and try to come back.</summary>
    LineBroke,
}

/// <param name="TicksPerSnapshot">1 sends the state 20 times a second, 2 sends it 10 times.</param>
/// <param name="MostCommandsPerSecond">More than this from one client is dropped.</param>
/// <param name="GreetingSeconds">Who has not introduced himself by then is disconnected.</param>
/// <param name="Name">What the host calls himself towards the others. May be empty.</param>
public sealed record HostOptions(int TicksPerSnapshot = 1, int MostCommandsPerSecond = 30, double GreetingSeconds = 5, string Name = "");

/// <summary>
/// The host's side of a network match. It runs the one and only simulation, takes the commands
/// of the clients and sends each of them what his own men see, and nothing else.
/// </summary>
public sealed class HostSession : IGameSession, IRematch, IPlayOn, IRecordable, ISharedLead, ITeamTalk, IDisposable
{
    /// <summary>How far back a snapshot may lie to still serve as a baseline, on both sides.</summary>
    internal const int HistoryTicks = 64;

    /// <summary>Events that could not be delivered for this long are given up.</summary>
    internal const int EventTicks = 2 * Simulation.TicksPerSecond;

    private readonly ITransport _transport;
    private readonly HostOptions _options;
    private const int HostSeat = 0;

    /// <summary>How many lines and pointed out places someone may send in one go, and how many more each second after that.</summary>
    internal const int MostTalkAtOnce = 6;
    private const double TalkPerSecond = 1;
    private readonly TalkLog _talk = new();

    /// <summary>More squads than a side can ever have. A message that claims more is not ours.</summary>
    internal const int MostSquadsInMessage = 4096;

    private readonly Func<Simulation, IBot[]>? _opponents;
    private Simulation _simulation;
    private SimulationLoop _loop;

    /// <summary>For each side that two people can lead together, who leads which of its squads.</summary>
    private readonly LeadBook?[] _books = new LeadBook?[2];
    private readonly bool[] _wasShared = new bool[2];

    /// <summary>For each side, whether a person leads it. Read by the computer players, which think on another thread.</summary>
    private readonly bool[] _isLed = new bool[2];
    private Places? _told;
    private bool _playsAlone;

    /// <summary>How many have to be in the match again for it to go on by itself, after someone went missing. 0 if it waits for nobody.</summary>
    private int _awaited;
    private MatchSetup _setup;
    private int _match;
    private bool _runsInBackground;
    private readonly Dictionary<int, Guest> _guests = [];
    private readonly ByteWriter _writer = new();
    private readonly ByteWriter _scratch = new();

    /// <param name="opponents">
    /// The computer players of a match, which think here on the host. Asked once for every match, as they
    /// remember what they are up to.
    /// </param>
    public HostSession(MatchSetup setup, ITransport transport, int player = 0, HostOptions? options = null, Func<Simulation, IBot[]>? opponents = null)
    {
        if (!setup.Led.Contains(player)) throw new ArgumentException("The host has to lead a side of his own match.", nameof(player));
        _setup = setup;
        _simulation = setup.CreateSimulation();
        _transport = transport;
        _options = options ?? new HostOptions();
        _opponents = opponents;
        Player = player;
        Self = new Member(player, HostSeat, Member.Clean(_options.Name));
        _loop = NewLoop();
        Previous = Current = _loop.Current(player);
        transport.Connected += peer => _guests[peer] = new Guest(peer) { CommandAllowance = _options.MostCommandsPerSecond, TalkAllowance = MostTalkAtOnce };
        transport.Disconnected += (peer, cause) =>
        {
            if (!_guests.Remove(peer, out var guest) || guest.Player < 0) return;
            Missing = cause == DisconnectCause.TimedOut ? Absence.LineBroke : Absence.Left;
            // Among several the match holds for whoever went missing, until he is back or the host says to go on without him.
            if (!_setup.Pairs || !_playsAlone) return;
            _playsAlone = false;
            _awaited = Players.Count() + 1;
        };
        transport.Received += Receive;
    }

    public event Action<Snapshot>? Ticked;
    public event Action? Restarted;

    public int Player { get; }
    public GameMap Map => _loop.Map;
    public Snapshot Previous { get; private set; }
    public Snapshot Current { get; private set; }
    public float Blend => _loop.Blend;

    public HostState State => (_setup.Pairs ? PlaysAlone : Players.Count() == _setup.People - 1 || (PlaysAlone && _setup.Together))
        ? HostState.Running
        : HostState.WaitingForPlayers;

    /// <summary>
    /// The host goes on with whoever is there. Together against the computer that is without the other
    /// player, who can still join later and then finds the match as it is. Two against two only begins
    /// with it, and it ends when someone goes missing. It makes no difference in a match of one against one.
    /// </summary>
    public bool PlaysAlone
    {
        get => _playsAlone;
        set => (_playsAlone, _awaited) = (value, 0);
    }

    public bool IsShared => IsSharedOn(Player);

    public bool Leads(int squad) => !IsShared || _books[Player]!.Leads(HostSeat, squad);

    public void HandOver(int[] squads)
    {
        if (IsShared && _books[Player]!.HandOver(HostSeat, squads)) AnnounceLead(Player);
    }

    public event Action? LeadChanged;

    /// <summary>True while somebody else is in the match.</summary>
    public bool HasGuest => Players.Any();

    /// <summary>Who is in the match and how many more could be.</summary>
    public Places Places => new(State == HostState.Running, [PeopleOn(0), PeopleOn(1)], [_setup.PlacesOn(0), _setup.PlacesOn(1)],
        [Self, .. Players.OrderBy(guest => guest.Player).ThenBy(guest => guest.Seat).Select(guest => guest.Member)]);

    public Member Self { get; }

    public IReadOnlyList<Member> Members => Places.Members;

    public IReadOnlyList<Talk> Lines => _talk.Lines;

    public void Say(string text, bool toAll)
    {
        if (Talk.Clean(text) is { Length: > 0 } line) Pass(new Talk(Self, toAll, line));
    }

    public void Point(Vector2 place)
    {
        if (TalkLog.IsPlace(place)) Pass(Self, place);
    }

    public event Action<Talk>? Said;
    public event Action<Member, Vector2>? Pointed;

    private int PeopleOn(int side) => (side == Player ? 1 : 0) + Players.Count(guest => guest.Player == side);

    private bool IsSharedOn(int side) => _books[side] is not null && PeopleOn(side) == 2;

    /// <summary>Why the match waits, while it does.</summary>
    public Absence Missing { get; private set; }

    public bool WantsRematch { get; private set; }
    public bool OtherWantsRematch => Players.Any(guest => guest.WantsRematch);
    public bool CanRematch => State == HostState.Running && HasGuest;

    public bool WantsToPlayOn { get; private set; }
    public bool OthersWantToPlayOn => Players.Any(guest => guest.WantsToPlayOn);
    public bool CanPlayOn => State == HostState.Running && IsDecided;

    /// <summary>True for an operation that has a winner and could still go on.</summary>
    private bool IsDecided => Current.Operation is { Winner: >= 0, Defence: null };

    public Traffic Sent { get; } = new();
    public Traffic Received { get; } = new();

    private IEnumerable<Guest> Players => _guests.Values.Where(guest => guest.Player >= 0);

    /// <summary>For tests, which compare what a client is shown with what really happens.</summary>
    internal Simulation Simulation => _simulation;

    /// <summary>The longest way to a client and back in milliseconds, or -1 without clients.</summary>
    public int RoundTripMs => _guests.Values.Where(guest => guest.Player >= 0)
        .Select(guest => _transport.RoundTripMs(guest.Peer)).DefaultIfEmpty(-1).Max();

    public void Send(Command command) => Submit(Player, HostSeat, command);

    /// <summary>Passes a command on to the simulation, as far as its sender leads the squads it is for.</summary>
    private void Submit(int side, int seat, Command command)
    {
        // One player alone must not take the end of a match away from the others. They agree on it with their wishes.
        if (command is PlayOnCommand) return;
        // Who is alone on his side leads all of it. The book still notes who ordered what.
        var allowed = _books[side]?.Allow(seat, command);
        if (!IsSharedOn(side)) allowed = command;
        if (allowed is not null) _loop.Submit(side, allowed);
    }

    /// <summary>Works out the steps on another thread from now on. To be called before the view is made.</summary>
    public void RunInBackground()
    {
        _runsInBackground = true;
        _loop.RunInBackground();
    }

    public void Record() => _simulation.Record(Player, _loop);

    public MatchRecording? TakeRecording(DateTime now, string view = "") => _simulation.TakeRecording(Player, _loop, now, view);

    public void AskForRematch() => Wish(true);

    public void TakeBackRematch() => Wish(false);

    public void AskToPlayOn() => WantsToPlayOn = CanPlayOn;

    public void TakeBackPlayOn() => WantsToPlayOn = false;

    public void Advance(double seconds)
    {
        _transport.Poll();
        Sent.Pass(seconds);
        Received.Pass(seconds);
        foreach (var guest in _guests.Values.ToList())
        {
            guest.Age += seconds;
            guest.CommandAllowance = Math.Min(guest.CommandAllowance + seconds * _options.MostCommandsPerSecond, _options.MostCommandsPerSecond);
            guest.TalkAllowance = Math.Min(guest.TalkAllowance + seconds * TalkPerSecond, MostTalkAtOnce);
            if (guest.Player < 0 && guest.Age > _options.GreetingSeconds) Drop(guest);
            // Who has just joined gets the state as it is, also while the match stands still.
            else if (guest.Player >= 0 && guest.IsNew) Report(guest);
        }

        if (_awaited > 0 && Players.Count() >= _awaited) PlaysAlone = true;
        for (var side = 0; side < _isLed.Length; side++) Volatile.Write(ref _isLed[side], PeopleOn(side) > 0);
        TellPlaces();
        if (State != HostState.Running)
        {
            _loop.Rest();
            _transport.Flush();
            return;
        }
        if (WantsRematch && Players.Any() && Players.All(guest => guest.WantsRematch))
        {
            Restart();
            _transport.Flush();
            return;
        }
        AgreeOnPlayingOn();

        _loop.Advance(seconds, () =>
        {
            (Previous, Current) = (Current, _loop.Current(Player));
            NoteLead();
            Ticked?.Invoke(Current);
            foreach (var guest in _guests.Values)
                if (guest.Player >= 0) Report(guest);
        });
        _transport.Flush();
    }

    public void Dispose() => _transport.Dispose();

    /// <summary>Notes what happened for this client in the present tick and sends the state when it is due.</summary>
    private void Report(Guest guest)
    {
        // Each client is shown the match through the eyes of his own men. This is the one place
        // where the state leaves the host, so nothing a player must not know can get out.
        var snapshot = _loop.Current(guest.Player);
        WireForm.ToWire(snapshot, guest.Events, guest.Texts);
        if (!guest.IsNew && snapshot.Tick % _options.TicksPerSnapshot != 0) return;

        var wire = WireForm.ToWire(snapshot, guest.Texts);
        foreach (var (number, text) in guest.Texts.Unannounced)
        {
            _writer.Clear();
            _writer.Byte((byte)MessageType.Text);
            _writer.UInt(number);
            _writer.Text(text);
            Transmit(guest, _writer.Written, Delivery.Reliable);
        }
        guest.Texts.Unannounced.Clear();

        guest.Sent.RemoveAll(sent => sent.Tick < wire.Tick - HistoryTicks);
        var baseline = guest.Sent.FindLast(sent => sent.Tick == guest.Confirmed);
        // The client has every event up to the snapshot he confirmed. The rest goes along again
        // until it is confirmed, so that a lost packet costs no shot.
        guest.Events.RemoveAll(simEvent => simEvent.Tick <= Math.Max(guest.Confirmed, wire.Tick - EventTicks));

        _writer.Clear();
        _writer.Byte((byte)Welcome.SnapshotTypeOf(_match + guest.Round));
        SnapshotCodec.Write(_writer, wire, baseline, guest.Events);
        Pieces.Send(_transport, guest.Peer, _writer.Written, ref guest.PieceNumber, _scratch, Sent);
        guest.Sent.Add(wire);
        guest.IsNew = false;
    }

    private void Receive(int peer, ReadOnlySpan<byte> message, Delivery delivery)
    {
        if (!_guests.TryGetValue(peer, out var guest)) return;
        Received.Count(message.Length);
        try
        {
            var reader = new ByteReader(message);
            switch ((MessageType)reader.Byte())
            {
                case MessageType.Hello when guest.Player < 0 && delivery == Delivery.Reliable:
                    var version = reader.UInt(int.MaxValue);
                    reader.End();
                    Greet(guest, version);
                    break;
                case MessageType.Name when guest.Player >= 0 && delivery == Delivery.Reliable:
                    var name = Member.Clean(reader.Text(4 * Member.LongestName));
                    reader.End();
                    if (guest.TalkAllowance < 1) break;
                    guest.TalkAllowance--;
                    // Everyone hears of it with the places, which are told anew when they read differently.
                    guest.Name = name;
                    break;
                case MessageType.Command when guest.Player >= 0 && delivery == Delivery.Reliable:
                    var command = CommandWire.Read(reader.Rest());
                    if (guest.CommandAllowance < 1) break;
                    guest.CommandAllowance--;
                    // Whether the squads are of his side is checked by the simulation.
                    Submit(guest.Player, guest.Seat, command);
                    break;
                case MessageType.HandOver when guest.Player >= 0 && delivery == Delivery.Reliable && _books[guest.Player] is not null:
                    var given = new int[reader.UInt(MostSquadsInMessage)];
                    for (var i = 0; i < given.Length; i++) given[i] = reader.UInt(int.MaxValue);
                    reader.End();
                    if (IsSharedOn(guest.Player) && _books[guest.Player]!.HandOver(guest.Seat, given)) AnnounceLead(guest.Player);
                    break;
                case MessageType.Say when guest.Player >= 0 && delivery == Delivery.Reliable:
                    var toAll = reader.Flag();
                    var line = TalkLog.ReadText(ref reader);
                    reader.End();
                    if (line.Length == 0 || guest.TalkAllowance < 1) break;
                    guest.TalkAllowance--;
                    Pass(new Talk(guest.Member, toAll, line));
                    break;
                case MessageType.Point when guest.Player >= 0 && delivery == Delivery.Reliable:
                    var place = TalkLog.ReadPlace(ref reader);
                    reader.End();
                    if (!TalkLog.IsPlace(place) || guest.TalkAllowance < 1) break;
                    guest.TalkAllowance--;
                    Pass(guest.Member, place);
                    break;
                case MessageType.ChangeSide when guest.Player >= 0 && delivery == Delivery.Reliable:
                    reader.End();
                    ChangeSide(guest);
                    break;
                case MessageType.Rematch when guest.Player >= 0 && delivery == Delivery.Reliable:
                    guest.WantsRematch = reader.Byte() != 0;
                    reader.End();
                    break;
                case MessageType.PlayOn when guest.Player >= 0 && delivery == Delivery.Reliable:
                    // Asked for after the match went on already, it is too late to count.
                    guest.WantsToPlayOn = reader.Byte() != 0 && CanPlayOn;
                    reader.End();
                    break;
                case MessageType.Received when guest.Player >= 0:
                    var confirmed = reader.UInt(int.MaxValue) - 1;
                    reader.End();
                    Confirm(guest, confirmed);
                    break;
                default:
                    throw new WireException("Message out of place.");
            }
        }
        catch (WireException)
        {
            // Not our protocol, or someone is trying something.
            Drop(guest);
        }
    }

    private void Greet(Guest guest, int version)
    {
        // He goes where fewer people are, and to the host if that is the same on both sides. So the first
        // is the opponent of the host where there are two sides to choose from.
        var free = _setup.Led.Where(side => PeopleOn(side) < _setup.PlacesOn(side)).OrderBy(PeopleOn).ThenBy(side => side == Player ? 0 : 1).ToList();
        var refusal = version != Protocol.Version ? Refusal.OtherVersion : free.Count == 0 ? Refusal.Full : Refusal.None;
        _writer.Clear();
        if (refusal != Refusal.None)
        {
            // He stays connected just long enough to read why, then the greeting time runs out.
            _writer.Byte((byte)MessageType.Refusal);
            _writer.Byte((byte)refusal);
        }
        else
        {
            Seat(guest, free[0]);
            Missing = Absence.NotYetThere;
            WriteWelcome(guest);
        }
        Transmit(guest, _writer.Written, Delivery.Reliable);
        // Someone who comes back has to hear again what was said while he was away.
        if (refusal == Refusal.None && WantsRematch) Tell(guest);
    }

    private void WriteWelcome(Guest guest) =>
        new Welcome(guest.Player, _setup.Map, _setup.Conditions, Simulation.TicksPerSecond, _options.TicksPerSnapshot, _match + guest.Round).Write(_writer);

    /// <summary>Gives him a side and the lowest seat that is free on it. On the host's own side the first seat is the host's.</summary>
    private void Seat(Guest guest, int side)
    {
        var taken = Players.Where(other => other != guest && other.Player == side).Select(other => other.Seat).ToHashSet();
        if (side == Player) taken.Add(HostSeat);
        (guest.Player, guest.Seat) = (side, Enumerable.Range(0, 2).First(seat => !taken.Contains(seat)));
    }

    /// <summary>
    /// Moves him to the other side, while the match has not begun and there is room. To his game that
    /// is another match: what he saw so far was the view of the side he leaves.
    /// </summary>
    private void ChangeSide(Guest guest)
    {
        var other = 1 - guest.Player;
        if (State == HostState.Running || Current.Tick > 0 || PeopleOn(other) >= _setup.PlacesOn(other)) return;
        Seat(guest, other);
        guest.Round++;
        guest.BeginAnew();
        _writer.Clear();
        WriteWelcome(guest);
        Transmit(guest, _writer.Written, Delivery.Reliable);
    }

    /// <summary>Hands a line on to everyone who may read it, the one who wrote it included.</summary>
    private void Pass(Talk talk)
    {
        foreach (var guest in Players.Where(guest => talk.IsToAll || guest.Player == talk.From.Side))
        {
            _writer.Clear();
            TalkLog.Write(_writer, talk);
            Transmit(guest, _writer.Written, Delivery.Reliable);
        }
        if (!talk.IsToAll && talk.From.Side != Player) return;
        _talk.Add(talk);
        Said?.Invoke(talk);
    }

    /// <summary>Shows a place to everyone on the side of who pointed it out, himself included.</summary>
    private void Pass(Member from, Vector2 place)
    {
        foreach (var guest in Players.Where(guest => guest.Player == from.Side))
        {
            _writer.Clear();
            TalkLog.Write(_writer, from, place);
            Transmit(guest, _writer.Written, Delivery.Reliable);
        }
        if (from.Side == Player) Pointed?.Invoke(from, place);
    }

    /// <summary>Tells everyone who is in the match, whenever that has changed.</summary>
    private void TellPlaces()
    {
        var places = Places;
        var isNews = !places.Says(_told);
        _told = places;
        foreach (var guest in Players)
        {
            if (!isNews && !guest.NeedsPlaces) continue;
            guest.NeedsPlaces = false;
            _writer.Clear();
            (places with { Seat = guest.Seat }).Write(_writer);
            Transmit(guest, _writer.Written, Delivery.Reliable);
        }
    }

    /// <summary>Lets the decided match go on once everyone in it has asked for that, and tells each what the others want.</summary>
    private void AgreeOnPlayingOn()
    {
        // A wish only counts for the end it was made at.
        if (!IsDecided) ForgetPlayingOn();
        else if (WantsToPlayOn && Players.All(guest => guest.WantsToPlayOn))
        {
            _loop.Submit(Player, new PlayOnCommand());
            ForgetPlayingOn();
        }
        foreach (var guest in Players)
        {
            var others = WantsToPlayOn || Players.Any(other => other != guest && other.WantsToPlayOn);
            if (guest.KnowsOfPlayingOn == others) continue;
            guest.KnowsOfPlayingOn = others;
            _writer.Clear();
            _writer.Byte((byte)MessageType.PlayOnWish);
            _writer.Byte((byte)(others ? 1 : 0));
            Transmit(guest, _writer.Written, Delivery.Reliable);
        }
    }

    private void ForgetPlayingOn()
    {
        WantsToPlayOn = false;
        foreach (var guest in Players) guest.WantsToPlayOn = false;
    }

    private void Wish(bool wants)
    {
        if (WantsRematch == wants) return;
        WantsRematch = wants;
        foreach (var guest in Players) Tell(guest);
    }

    private void Tell(Guest guest)
    {
        _writer.Clear();
        _writer.Byte((byte)MessageType.RematchWish);
        _writer.Byte((byte)(WantsRematch ? 1 : 0));
        Transmit(guest, _writer.Written, Delivery.Reliable);
    }

    /// <summary>The same players and the same map again, with other luck.</summary>
    private SimulationLoop NewLoop()
    {
        for (var side = 0; side < _books.Length; side++)
            (_books[side], _wasShared[side]) = (_setup.PlacesOn(side) == 2 ? new LeadBook(side) : null, false);
        var bots = _opponents?.Invoke(_simulation) ?? [];
        // Two against two, the computer only stands in on a side that nobody leads.
        if (_setup.Pairs) bots = [.. bots.Select(bot => new StandIn(bot, () => !Volatile.Read(ref _isLed[bot.Player])))];
        return new(_simulation, _setup.Led, bots);
    }

    /// <summary>Keeps the books of who leads which squad up to date with the tick that has just been worked out.</summary>
    private void NoteLead()
    {
        for (var side = 0; side < _books.Length; side++)
        {
            if (_books[side] is not { } book) continue;
            var isShared = IsSharedOn(side);
            var present = side == Player ? HostSeat : Players.Where(guest => guest.Player == side).Select(guest => guest.Seat).DefaultIfEmpty(0).Min();
            var changed = book.Update(_loop.Current(side), isShared, present);
            // Who comes in and has nothing to lead gets his share of what is there.
            if (isShared && !_wasShared[side] && book.HasAny(0) != book.HasAny(1))
            {
                book.ShareOut();
                changed = true;
            }
            if (changed || isShared != _wasShared[side] || Players.Any(guest => guest.Player == side && guest.NeedsLead)) AnnounceLead(side);
        }
    }

    /// <summary>Tells those who joined on a side which squads they lead, and the view of the host that something has changed.</summary>
    private void AnnounceLead(int side)
    {
        var isShared = _wasShared[side] = IsSharedOn(side);
        foreach (var guest in Players.Where(guest => guest.Player == side))
        {
            var squads = _books[side]!.Of(guest.Seat);
            guest.NeedsLead = false;
            _writer.Clear();
            _writer.Byte((byte)MessageType.Lead);
            _writer.Byte((byte)(isShared ? 1 : 0));
            _writer.UInt(squads.Length);
            foreach (var squad in squads) _writer.UInt(squad);
            Transmit(guest, _writer.Written, Delivery.Reliable);
        }
        if (side == Player) LeadChanged?.Invoke();
    }

    private void Restart()
    {
        // A step that is still being worked out belongs to the old match and has to be over first.
        _loop.Settle();
        _match++;
        _setup = _setup with { Seed = unchecked(_setup.Seed * 747796405u + 2891336453u) };
        _simulation = _setup.CreateSimulation();
        _loop = NewLoop();
        if (_runsInBackground) _loop.RunInBackground();
        Previous = Current = _loop.Current(Player);
        WantsRematch = false;
        foreach (var guest in Players)
        {
            guest.BeginAnew();
            _writer.Clear();
            WriteWelcome(guest);
            Transmit(guest, _writer.Written, Delivery.Reliable);
        }
        // Whoever listened did so to the old match. The view is made anew and listens again.
        var restarted = Restarted;
        (Ticked, Restarted, LeadChanged, Said, Pointed) = (null, null, null, null, null);
        restarted?.Invoke();
    }

    private static void Confirm(Guest guest, int tick)
    {
        if (tick < 0)
        {
            // The client has lost the thread: start over with a whole snapshot, and take no
            // confirmation that was already on its way.
            guest.Confirmed = -1;
            guest.ConfirmableFrom = guest.Sent.Count == 0 ? 0 : guest.Sent[^1].Tick + 1;
        }
        else if (tick > guest.Confirmed && tick >= guest.ConfirmableFrom && guest.Sent.Exists(sent => sent.Tick == tick))
        {
            guest.Confirmed = tick;
        }
    }

    private void Drop(Guest guest)
    {
        _guests.Remove(guest.Peer);
        _transport.Disconnect(guest.Peer);
    }

    private void Transmit(Guest guest, ReadOnlySpan<byte> message, Delivery delivery)
    {
        Sent.Count(message.Length);
        _transport.Send(guest.Peer, message, delivery);
    }

    private sealed class Guest(int peer)
    {
        public int Peer { get; } = peer;

        /// <summary>The side he leads, or -1 until he has introduced himself and got a place.</summary>
        public int Player { get; set; } = -1;

        /// <summary>0 for the first on his side, 1 for the one who leads it with him.</summary>
        public int Seat { get; set; }

        /// <summary>What he calls himself. May be empty.</summary>
        public string Name { get; set; } = "";

        public Member Member => new(Player, Seat, Name);

        /// <summary>How many lines and pointed out places he may still send just now.</summary>
        public double TalkAllowance { get; set; }

        /// <summary>How often he has changed sides. Each time is like another match to his game.</summary>
        public int Round { get; set; }

        /// <summary>True until he has been told who is in the match.</summary>
        public bool NeedsPlaces { get; set; } = true;

        public double Age { get; set; }
        public double CommandAllowance { get; set; }
        public bool IsNew { get; set; } = true;

        /// <summary>Tick of the newest snapshot that he said he has, or -1.</summary>
        public int Confirmed { get; set; } = -1;

        public int ConfirmableFrom { get; set; }
        public bool WantsRematch { get; set; }
        public bool WantsToPlayOn { get; set; }

        /// <summary>What he was last told about the others wanting to go on with the decided match.</summary>
        public bool KnowsOfPlayingOn { get; set; }

        /// <summary>True until he has been told which squads he leads, on this line and in this match.</summary>
        public bool NeedsLead { get; set; } = true;
        public List<WireSnapshot> Sent { get; } = [];
        public List<WireEvent> Events { get; } = [];
        public TextTable Texts { get; private set; } = new();
        public uint PieceNumber;

        /// <summary>Forgets everything about the match that is over. The line and its piece numbers stay.</summary>
        public void BeginAnew()
        {
            (IsNew, Confirmed, ConfirmableFrom, WantsRematch, NeedsLead) = (true, -1, 0, false, true);
            (WantsToPlayOn, KnowsOfPlayingOn) = (false, false);
            Sent.Clear();
            Events.Clear();
            Texts = new TextTable();
        }
    }
}
