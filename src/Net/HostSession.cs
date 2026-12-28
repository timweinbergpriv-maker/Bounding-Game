using Bounding.Sim;

namespace Bounding.Net;

public enum HostState : byte
{
    /// <summary>A place is still free. The match stands still until it is taken.</summary>
    WaitingForPlayers,
    Running,
}

/// <param name="TicksPerSnapshot">1 sends the state 20 times a second, 2 sends it 10 times.</param>
/// <param name="MostCommandsPerSecond">More than this from one client is dropped.</param>
/// <param name="GreetingSeconds">Who has not introduced himself by then is disconnected.</param>
public sealed record HostOptions(int TicksPerSnapshot = 1, int MostCommandsPerSecond = 30, double GreetingSeconds = 5);

/// <summary>
/// The host's side of a network match. It runs the one and only simulation, takes the commands
/// of the clients and sends each of them what his own men see, and nothing else.
/// </summary>
public sealed class HostSession : IGameSession, IDisposable
{
    /// <summary>How far back a snapshot may lie to still serve as a baseline, on both sides.</summary>
    internal const int HistoryTicks = 64;

    /// <summary>Events that could not be delivered for this long are given up.</summary>
    internal const int EventTicks = 2 * Simulation.TicksPerSecond;

    private const int MaxStepsPerFrame = 5;

    private readonly Simulation _simulation;
    private readonly ITransport _transport;
    private readonly HostOptions _options;
    private readonly MatchSetup _setup;
    private readonly Dictionary<int, Guest> _guests = [];
    private readonly ByteWriter _writer = new();
    private readonly ByteWriter _scratch = new();
    private double _elapsed;

    public HostSession(MatchSetup setup, ITransport transport, int player = 0, HostOptions? options = null)
    {
        _setup = setup;
        _simulation = setup.CreateSimulation();
        _transport = transport;
        _options = options ?? new HostOptions();
        Player = player;
        Previous = Current = _simulation.TakeSnapshot(player);
        transport.Connected += peer => _guests[peer] = new Guest(peer) { CommandAllowance = _options.MostCommandsPerSecond };
        transport.Disconnected += (peer, _) => _guests.Remove(peer);
        transport.Received += Receive;
    }

    public event Action<Snapshot>? Ticked;

    public int Player { get; }
    public GameMap Map => _simulation.Map;
    public Snapshot Previous { get; private set; }
    public Snapshot Current { get; private set; }
    public float Blend => (float)(_elapsed / Simulation.TickSeconds);

    public HostState State => _guests.Values.Count(guest => guest.Player >= 0) == _setup.Players - 1
        ? HostState.Running
        : HostState.WaitingForPlayers;

    public Traffic Sent { get; } = new();
    public Traffic Received { get; } = new();

    /// <summary>For tests, which compare what a client is shown with what really happens.</summary>
    internal Simulation Simulation => _simulation;

    /// <summary>The longest way to a client and back in milliseconds, or -1 without clients.</summary>
    public int RoundTripMs => _guests.Values.Where(guest => guest.Player >= 0)
        .Select(guest => _transport.RoundTripMs(guest.Peer)).DefaultIfEmpty(-1).Max();

    public void Send(Command command) => _simulation.Submit(Player, command);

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
            _elapsed = 0;
            _transport.Flush();
            return;
        }

        // After a long hitch the match falls behind instead of freezing the picture.
        _elapsed = Math.Min(_elapsed + seconds, MaxStepsPerFrame * Simulation.TickSeconds);
        while (_elapsed >= Simulation.TickSeconds)
        {
            _elapsed -= Simulation.TickSeconds;
            _simulation.Step();
            Previous = Current;
            Current = _simulation.TakeSnapshot(Player);
            Ticked?.Invoke(Current);
            foreach (var guest in _guests.Values)
                if (guest.Player >= 0) Report(guest);
        }
        _transport.Flush();
    }

    public void Dispose() => _transport.Dispose();

    /// <summary>Notes what happened for this client in the present tick and sends the state when it is due.</summary>
    private void Report(Guest guest)
    {
        // Each client is shown the match through the eyes of his own men. This is the one place
        // where the state leaves the host, so nothing a player must not know can get out.
        var snapshot = _simulation.TakeSnapshot(guest.Player);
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
        _writer.Byte((byte)MessageType.Snapshot);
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
                    // Whether the squads are his own is checked by the simulation.
                    _simulation.Submit(guest.Player, command);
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
        var taken = _guests.Values.Select(other => other.Player).Append(Player).ToHashSet();
        var free = Enumerable.Range(0, _setup.Players).Where(player => !taken.Contains(player)).ToList();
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
            new Welcome(guest.Player, _setup.Map, Simulation.TicksPerSecond, _options.TicksPerSnapshot).Write(_writer);
        }
        Transmit(guest, _writer.Written, Delivery.Reliable);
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
        public List<WireSnapshot> Sent { get; } = [];
        public List<WireEvent> Events { get; } = [];
        public TextTable Texts { get; } = new();
        public uint PieceNumber;
    }
}
