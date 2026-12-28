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

    void Send(Command command);
    void Advance(double seconds);
}

/// <summary>A computer player. It sees what a player sees and may only send commands.</summary>
public interface IBot
{
    int Player { get; }
    IEnumerable<Command> Think(Snapshot snapshot);
}

/// <summary>Runs the simulation on this computer, for single player and later for the host.</summary>
public sealed class LocalSession : IGameSession
{
    private const int MaxStepsPerFrame = 5;

    private readonly Simulation _simulation;
    private readonly IBot[] _bots;
    private double _elapsed;

    /// <summary>Continues a saved match. Throws a <see cref="SaveException"/> when the file does not allow it.</summary>
    public static (LocalSession Session, SaveInfo Info) Load(Stream file)
    {
        var (info, simulation, player, bots, script) = SavedMatch.Read(file);
        return (new LocalSession(simulation, player, script, bots), info);
    }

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
        Previous = Current = simulation.TakeSnapshot(player);
    }

    public event Action<Snapshot>? Ticked;

    public int Player { get; }

    /// <summary>What leads the player through this match, if it is a scripted one.</summary>
    public ScenarioRun? Script { get; }

    public GameMap Map => _simulation.Map;
    public Snapshot Previous { get; private set; }
    public Snapshot Current { get; private set; }
    public float Blend => (float)(_elapsed / Simulation.TickSeconds);

    public IReadOnlyList<Command> Waiting => _simulation.WaitingOf(Player);

    public void Send(Command command)
    {
        _simulation.Submit(Player, command);
        Script?.Hear(command);
    }

    /// <summary>Writes the whole match, including commands that wait for the next step.</summary>
    public void Save(Stream file, string name, DateTime now, string view = "")
    {
        var own = Current.Soldiers.Where(soldier => soldier.Player == Player).ToList();
        var info = new SaveInfo(name, now, Current.Tick, own.Count(soldier => soldier.Wound < Wound.Critical), own.Count, view);
        SavedMatch.Write(file, info, _simulation, Player, _bots, Script);
    }

    public void Advance(double seconds)
    {
        if (Script is { HoldsMatch: true }) return;
        // After a long hitch the match falls behind instead of freezing the picture.
        _elapsed = Math.Min(_elapsed + seconds, MaxStepsPerFrame * Simulation.TickSeconds);
        while (_elapsed >= Simulation.TickSeconds)
        {
            _elapsed -= Simulation.TickSeconds;
            foreach (var bot in _bots)
                foreach (var command in bot.Think(_simulation.TakeSnapshot(bot.Player)))
                    _simulation.Submit(bot.Player, command);
            _simulation.Step();
            Previous = Current;
            Current = _simulation.TakeSnapshot(Player);
            Ticked?.Invoke(Current);
        }
    }
}
