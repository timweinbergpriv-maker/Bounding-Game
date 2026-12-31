namespace Bounding.Sim;

/// <summary>
/// A player's connection to a match. The view only talks to this, so a network session can
/// later take the place of <see cref="LocalSession"/> without changes to the view.
/// </summary>
public interface IGameSession
{
    int Player { get; }
    GameMap Map { get; }

    /// <summary>The two latest states; the view blends between them with <see cref="Blend"/>.</summary>
    Snapshot Previous { get; }
    Snapshot Current { get; }
    float Blend { get; }

    /// <summary>Raised for every tick, so that no event is lost when a frame spans several.</summary>
    event Action<Snapshot>? Ticked;

    /// <summary>Commands that wait for the next tick, to show them while the match is held.</summary>
    IReadOnlyList<Command> Waiting => [];

    /// <summary>False for a match that can only be watched.</summary>
    bool CanCommand => true;

    /// <summary>Whether the soldiers of both sides are shown, not only what the own men know.</summary>
    bool SeesAll => Current.Sandbox is { SeesAll: true };

    void Send(Command command);
    void Advance(double seconds);
}

/// <summary>A session that has the simulation at hand and can write the match down.</summary>
public interface IRecordable
{
    /// <summary>Writes the match down from now on, so that it can be watched again.</summary>
    void Record();

    /// <summary>The match so far, from the call of <see cref="Record"/> on. Null if it is not being recorded.</summary>
    MatchRecording? TakeRecording(DateTime now, string view = "");
}

/// <summary>A computer player. It sees what a player sees and may only send commands.</summary>
public interface IBot
{
    int Player { get; }

    /// <summary>False for ticks at which it does nothing in any case. That saves working out what it sees.</summary>
    bool IsDue(int tick) => true;

    IEnumerable<Command> Think(Snapshot snapshot);
}

/// <summary>A match at one moment, ready to be written to a file.</summary>
public sealed class CapturedMatch
{
    private readonly byte[] _state;

    internal CapturedMatch(SaveInfo info, byte[] state) => (Info, _state) = (info, state);

    public SaveInfo Info { get; }

    public void Write(Stream file) => SavedMatch.Write(file, Info, _state);

    /// <summary>Takes much longer and makes the file smaller, for those that are kept with the tests.</summary>
    internal void WriteSmall(Stream file) => SavedMatch.Write(file, Info, _state, System.IO.Compression.CompressionLevel.SmallestSize);
}

/// <summary>Runs the simulation on this computer, for single player and later for the host.</summary>
public sealed class LocalSession : IGameSession, IRecordable
{
    private readonly Simulation _simulation;

    /// <summary>For tests, which watch what a player does not get to know.</summary>
    internal Simulation Simulation => _simulation;
    private readonly IBot[] _bots;

    /// <summary>For tests as well.</summary>
    internal IReadOnlyList<IBot> Bots => _bots;
    private readonly SimulationLoop _loop;

    /// <summary>Continues a saved match. Throws a <see cref="SaveException"/> when the file does not allow it.</summary>
    public static (LocalSession Session, SaveInfo Info) Load(Stream file)
    {
        var (info, simulation, player, bots, script) = SavedMatch.Read(file);
        return (new LocalSession(simulation, player, script, bots), info);
    }

    /// <summary>Tells apart versions of the game whose saved matches differ.</summary>
    public static string StateFingerprint => StateSchema.Match.Fingerprint;

    public static SaveInfo ReadInfo(Stream file) => SavedMatch.ReadInfo(file);

    public LocalSession(Simulation simulation, int player, params IBot[] bots) : this(simulation, player, null, bots)
    {
    }

    public LocalSession(Simulation simulation, int player, ScenarioRun? script, params IBot[] bots)
    {
        Script = script;
        _simulation = simulation;
        _bots = bots;
        Player = player;
        _loop = new SimulationLoop(simulation, [player], bots);
        Previous = Current = _loop.Current(player);
    }

    public event Action<Snapshot>? Ticked;

    public int Player { get; }

    /// <summary>What leads the player through this match, if it is a scripted one.</summary>
    public ScenarioRun? Script { get; }

    /// <summary>How well the computer plays, or null when it leads neither an operation nor the attackers of a defence.</summary>
    public BotLevel? Level => _bots.OfType<OperationBot>().FirstOrDefault()?.Level ?? _simulation.World.Operation?.Defence?.Level;

    /// <summary>How much of the usual supply the other side of an operation gets, in percent.</summary>
    public int? EnemySupply => _simulation.World.Operation?.EnemySupply;

    public GameMap Map => _loop.Map;
    public Snapshot Previous { get; private set; }
    public Snapshot Current { get; private set; }
    public float Blend => _loop.Blend;

    public IReadOnlyList<Command> Waiting => _loop.WaitingOf(Player);

    /// <summary>
    /// Works out the steps on another thread from now on. To be called before the view is made. The script of a lesson or
    /// mission looks into the simulation for every picture, so there everything stays on one thread.
    /// </summary>
    public void RunInBackground()
    {
        if (Script is null) _loop.RunInBackground();
    }

    public void Send(Command command)
    {
        _loop.Submit(Player, command);
        Script?.Hear(command);
    }

    /// <summary>Writes the whole match, including commands that wait for the next step.</summary>
    public void Save(Stream file, string name, DateTime now, string view = "") => Capture(name, now, view).Write(file);

    /// <summary>
    /// Holds on to the whole match as it is right now. That takes a few milliseconds. What takes longer is
    /// <see cref="CapturedMatch.Write"/>, which can happen on another thread while the match goes on.
    /// </summary>
    public CapturedMatch Capture(string name, DateTime now, string view = "")
    {
        _loop.Settle();
        var own = Current.Soldiers.Where(soldier => soldier.Player == Player).ToList();
        var info = new SaveInfo(name, now, _simulation.Tick, own.Count(soldier => soldier.Wound < Wound.Critical), own.Count, view);
        return new CapturedMatch(info, SavedMatch.State(_simulation, Player, _bots, Script));
    }

    /// <summary>Not for a scripted match: its script steps in from outside, which no command tells.</summary>
    public void Record()
    {
        if (Script is null) _simulation.Record(Player, _loop);
    }

    public MatchRecording? TakeRecording(DateTime now, string view = "") => _simulation.TakeRecording(Player, _loop, now, view);

    public void Advance(double seconds)
    {
        if (Script is { HoldsMatch: true }) return;
        _loop.Advance(seconds, () =>
        {
            (Previous, Current) = (Current, _loop.Current(Player));
            Ticked?.Invoke(Current);
        });
    }
}
