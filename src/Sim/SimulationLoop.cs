namespace Bounding.Sim;

/// <summary>
/// Drives a simulation at its fixed pace, whatever the pace of the pictures. Either every step is worked out when it is due, as
/// tests and lessons want it, or in the background: then the next step begins on another thread as soon as the last
/// one is shown, and a long one holds up no picture. The match is the same either way, only orders count one step later.
/// All members are for the thread of the view.
/// </summary>
public sealed class SimulationLoop
{
    private const int MostStepsPerFrame = 5;

    private readonly Simulation _simulation;
    private readonly IBot[] _bots;
    private readonly int[] _players;
    private readonly Dictionary<int, Snapshot> _current;
    private readonly List<(int Player, Command Command)> _late = [];
    private List<(int Player, Command Command)> _taken = [];
    private MapMirror? _mirror;
    private Task<Result>? _step;
    private double _elapsed;

    private sealed record Result(Snapshot[] Snapshots, MapChanges Changes);

    /// <param name="players">Those whose view of the match is wanted after every step.</param>
    public SimulationLoop(Simulation simulation, int[] players, params IBot[] bots)
    {
        (_simulation, _players, _bots) = (simulation, players, bots);
        _current = players.ToDictionary(player => player, simulation.TakePicture);
    }

    /// <summary>The map as it was at the step shown. Ask for it only after <see cref="RunInBackground"/>.</summary>
    public GameMap Map => _mirror?.Copy ?? _simulation.Map;

    /// <summary>How far the time between the last step and the next one has passed. It stands still at 1 while the next one is not ready.</summary>
    public float Blend => (float)Math.Min(1, _elapsed / Simulation.TickSeconds);

    /// <summary>What the player sees after the step shown.</summary>
    public Snapshot Current(int player) => _current[player];

    /// <summary>From now on works out the steps on another thread. To be called before anyone has asked for the map.</summary>
    public void RunInBackground() => _mirror ??= new MapMirror(_simulation.Map);

    public void Submit(int player, Command command)
    {
        if (_step is null) _simulation.Submit(player, command);
        else _late.Add((player, command));
    }

    /// <summary>The commands of a player whose effect cannot be seen yet.</summary>
    public IReadOnlyList<Command> WaitingOf(int player) => _step is null
        ? _simulation.WaitingOf(player)
        : [.. _taken.Concat(_late).Where(sent => sent.Player == player).Select(sent => sent.Command)];

    /// <summary>Forgets the time that has passed, for a match that stands still.</summary>
    public void Rest() => _elapsed = 0;

    /// <summary>
    /// Waits until no step is running. Until the next <see cref="Advance"/> the simulation then stands still and holds every
    /// command given so far. It may be one step ahead of what is shown.
    /// </summary>
    public void Settle()
    {
        if (_step is null) return;
        _step.GetAwaiter().GetResult();
        foreach (var (player, command) in _late) _simulation.Submit(player, command);
        _taken.AddRange(_late);
        _late.Clear();
    }

    /// <summary>Lets time pass and calls back after each step that is reached.</summary>
    public void Advance(double seconds, Action stepped)
    {
        // After a long hitch the match falls behind instead of freezing the picture.
        _elapsed = Math.Min(_elapsed + seconds, MostStepsPerFrame * Simulation.TickSeconds);
        if (_mirror is not null && _step is null) Begin();
        while (_elapsed >= Simulation.TickSeconds)
        {
            // Pictures slower than the steps have to wait for them, or the match would run in slow motion.
            if (_step is { IsCompleted: false } && seconds < Simulation.TickSeconds) break;
            var step = _step;
            _step = null;
            var result = step is null ? Step() : step.GetAwaiter().GetResult();
            _elapsed -= Simulation.TickSeconds;
            _mirror?.Apply(result.Changes);
            for (var i = 0; i < _players.Length; i++) _current[_players[i]] = result.Snapshots[i];
            foreach (var (player, command) in _late) _simulation.Submit(player, command);
            _late.Clear();
            if (_mirror is not null) Begin();
            stepped();
        }
    }

    private void Begin()
    {
        _taken = [.. _players.SelectMany(player => _simulation.WaitingOf(player).Select(command => (player, command)))];
        // A thread of its own, so that it never queues behind other work in the background.
        _step = Task.Factory.StartNew(Step, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    private Result Step()
    {
        foreach (var bot in _bots)
        {
            if (!bot.IsDue(_simulation.Tick)) continue;
            var commands = bot.Think(_simulation.TakeSnapshot(bot.Player));
            if (_players.Contains(bot.Player)) _simulation.SubmitFirst(bot.Player, commands);
            else foreach (var command in commands) _simulation.Submit(bot.Player, command);
        }
        _simulation.Step();
        return new Result([.. _players.Select(_simulation.TakePicture)], _mirror?.Collect() ?? MapChanges.None);
    }
}
