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
public sealed record HostOptions(int TicksPerSnapshot = 1, int MostCommandsPerSecond = 30, double GreetingSeconds = 5);

/// <summary>
/// The host's side of a network match. It runs the one and only simulation, takes the commands
/// of the clients and sends each of them what his own men see, and nothing else.
/// </summary>
public sealed class HostSession : IGameSession, IRematch, IRecordable, ISharedLead, IDisposable
{
    /// <summary>How far back a snapshot may lie to still serve as a baseline, on both sides.</summary>
    internal const int HistoryTicks = 64;

    /// <summary>Events that could not be delivered for this long are given up.</summary>
    internal const int EventTicks = 2 * Simulation.TicksPerSecond;

    private readonly ITransport _transport;
    private readonly HostOptions _options;
    private const int HostSeat = 0;
    private const int GuestSeat = 1;

    /// <summary>More squads than a side can ever have. A message that claims more is not ours.</summary>
    internal const int MostSquadsInMessage = 4096;

    private readonly Func<Simulation, IBot[]>? _opponents;
    private Simulation _simulation;
    private SimulationLoop _loop;

    /// <summary>Who leads which squad, if two people lead one side together.</summary>
    private LeadBook? _book;
    private bool _wasShared;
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
        _loop = NewLoop();
        Previous = Current = _loop.Current(player);
        transport.Connected += peer => _guests[peer] = new Guest(peer) { CommandAllowance = _options.MostCommandsPerSecond };
        transport.Disconnected += (peer, cause) =>
        {
            if (_guests.Remove(peer, out var guest) && guest.Player >= 0)
                Missing = cause == DisconnectCause.TimedOut ? Absence.LineBroke : Absence.Left;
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

    public HostState State => Players.Count() == _setup.People - 1 || (PlaysAlone && _setup.Together)
        ? HostState.Running
        : HostState.WaitingForPlayers;

    /// <summary>
    /// In a match together against the computer the host may go on without the other player, who can
    /// still join later and then finds the match as it is. It makes no difference in a match against each other.
    /// </summary>
    public bool PlaysAlone { get; set; }

    public bool IsShared => _book is not null && HasGuest;

    public bool Leads(int squad) => !IsShared || _book!.Leads(HostSeat, squad);

    public void HandOver(int[] squads)
    {
        if (IsShared && _book!.HandOver(HostSeat, squads)) AnnounceLead();
    }

    public event Action? LeadChanged;

    /// <summary>True while somebody else is in the match.</summary>
    public bool HasGuest => Players.Any();

    /// <summary>Why the match waits, while it does.</summary>
    public Absence Missing { get; private set; }

    public bool WantsRematch { get; private set; }
    public bool OtherWantsRematch => Players.Any(guest => guest.WantsRematch);
    public bool CanRematch => State == HostState.Running && HasGuest;

    public Traffic Sent { get; } = new();
    public Traffic Received { get; } = new();

    private IEnumerable<Guest> Players => _guests.Values.Where(guest => guest.Player >= 0);

    /// <summary>For tests, which compare what a client is shown with what really happens.</summary>
    internal Simulation Simulation => _simulation;

    /// <summary>The longest way to a client and back in milliseconds, or -1 without clients.</summary>
    public int RoundTripMs => _guests.Values.Where(guest => guest.Player >= 0)
        .Select(guest => _transport.RoundTripMs(guest.Peer)).DefaultIfEmpty(-1).Max();

    public void Send(Command command) => Submit(HostSeat, command);

    /// <summary>Passes a command on to the simulation, as far as its sender leads the squads it is for.</summary>
    private void Submit(int seat, Command command)
    {
        // While the host is alone, everything is his to lead. The book still notes who ordered what.
        var allowed = _book?.Allow(seat, command);
        if (_book is null || !HasGuest) allowed = command;
        if (allowed is not null) _loop.Submit(Player, allowed);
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

    public void Advance(double seconds)
    {
        _transport.Poll();
        Sent.Pass(seconds);
        Received.Pass(seconds);
        foreach (var guest in _guests.Values.ToList())
        {
            guest.Age += seconds;
            guest.CommandAllowance = Math.Min(guest.CommandAllowance + seconds * _options.MostCommandsPerSecond, _options.MostCommandsPerSecond);
            if (guest.Player < 0 && guest.Age > _options.GreetingSeconds) Drop(guest);
            // Who has just joined gets the state as it is, also while the match stands still.
            else if (guest.Player >= 0 && guest.IsNew) Report(guest);
        }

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
        _writer.Byte((byte)Welcome.SnapshotTypeOf(_match));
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
                case MessageType.Command when guest.Player >= 0 && delivery == Delivery.Reliable:
                    var command = CommandWire.Read(reader.Rest());
                    if (guest.CommandAllowance < 1) break;
                    guest.CommandAllowance--;
                    // Whether the squads are of his side is checked by the simulation.
                    if (_book is null) _loop.Submit(guest.Player, command);
                    else Submit(GuestSeat, command);
                    break;
                case MessageType.HandOver when guest.Player >= 0 && delivery == Delivery.Reliable && _book is not null:
                    var given = new int[reader.UInt(MostSquadsInMessage)];
                    for (var i = 0; i < given.Length; i++) given[i] = reader.UInt(int.MaxValue);
                    reader.End();
                    if (_book.HandOver(GuestSeat, given)) AnnounceLead();
                    break;
                case MessageType.Rematch when guest.Player >= 0 && delivery == Delivery.Reliable:
                    guest.WantsRematch = reader.Byte() != 0;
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
        // Together everyone leads the side of the host. Against each other everyone gets a side of his own.
        var taken = _guests.Values.Select(other => other.Player).Append(Player).ToHashSet();
        var free = Players.Count() >= _setup.People - 1 ? []
            : _setup.Together ? [Player]
            : _setup.Led.Where(player => !taken.Contains(player)).ToList();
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
            guest.Player = free[0];
            Missing = Absence.NotYetThere;
            WriteWelcome(guest);
        }
        Transmit(guest, _writer.Written, Delivery.Reliable);
        // Someone who comes back has to hear again what was said while he was away.
        if (refusal == Refusal.None && WantsRematch) Tell(guest);
    }

    private void WriteWelcome(Guest guest) =>
        new Welcome(guest.Player, _setup.Map, _setup.Conditions, Simulation.TicksPerSecond, _options.TicksPerSnapshot, _match).Write(_writer);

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
        _book = _setup.Together ? new LeadBook(Player) : null;
        return new(_simulation, _setup.Led, _opponents?.Invoke(_simulation) ?? []);
    }

    /// <summary>Keeps the book of who leads which squad up to date with the tick that has just been worked out.</summary>
    private void NoteLead()
    {
        if (_book is null) return;
        var changed = _book.Update(Current, IsShared);
        // Who comes in and has nothing to lead gets his share of what is there.
        if (IsShared && !_book.HasAny(GuestSeat) && _book.HasAny(HostSeat))
        {
            _book.ShareOut();
            changed = true;
        }
        if (changed || IsShared != _wasShared || Players.Any(guest => guest.NeedsLead)) AnnounceLead();
    }

    /// <summary>Tells the other player which squads he leads, and the view of the host that something has changed.</summary>
    private void AnnounceLead()
    {
        _wasShared = IsShared;
        foreach (var guest in Players)
        {
            var squads = _book!.Of(GuestSeat);
            guest.NeedsLead = false;
            _writer.Clear();
            _writer.Byte((byte)MessageType.Lead);
            _writer.UInt(squads.Length);
            foreach (var squad in squads) _writer.UInt(squad);
            Transmit(guest, _writer.Written, Delivery.Reliable);
        }
        LeadChanged?.Invoke();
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
        (Ticked, Restarted, LeadChanged) = (null, null, null);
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

        /// <summary>-1 until he has introduced himself and got a place.</summary>
        public int Player { get; set; } = -1;

        public double Age { get; set; }
        public double CommandAllowance { get; set; }
        public bool IsNew { get; set; } = true;

        /// <summary>Tick of the newest snapshot that he said he has, or -1.</summary>
        public int Confirmed { get; set; } = -1;

        public int ConfirmableFrom { get; set; }
        public bool WantsRematch { get; set; }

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
            Sent.Clear();
            Events.Clear();
            Texts = new TextTable();
        }
    }
}
