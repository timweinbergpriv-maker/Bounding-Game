namespace Bounding.Sim;

public enum Outcome : byte
{
    Open,
    Won,
    Lost,
}

public enum GoalState : byte
{
    Open,
    Met,
    Failed,
}

/// <summary>
/// Plays a <see cref="Scenario"/>: knows the step, checks its goals and goes on. It is driven from
/// outside and not by the ticks of the match, because lessons also go on while the match is held.
/// </summary>
public sealed class ScenarioRun
{
    /// <summary>So long the player sees that he has met the last goal before the text changes.</summary>
    private const float SecondsToSeeSuccess = 1.4f;

    private readonly string _id;
    private readonly Stage _stage;
    private string _step;
    private GoalState[] _goals = [];
    private float _secondsDone;
    [NotSaved] private Scenario? _scenario;

    private ScenarioRun(Scenario scenario, Stage stage)
    {
        _id = scenario.Id;
        _stage = stage;
        _step = scenario.Steps[0].Id;
    }

    /// <summary>Sets up the match of a scenario and starts its script.</summary>
    /// <param name="platoon">Who goes into a mission of the campaign.</param>
    public static LocalSession Start(Scenario scenario, uint seed, int player = 0, Platoon? platoon = null)
    {
        var simulation = new Simulation(scenario.CreateMap(), seed);
        var stage = new Stage(simulation, player, platoon ?? (scenario.Mission is null ? null : Platoon.Create()));
        scenario.Deploy(stage);
        var run = new ScenarioRun(scenario, stage);
        run.Enter(scenario.Steps[0]);
        return new LocalSession(simulation, player, run);
    }

    /// <summary>Raised when another step has begun or the match is decided.</summary>
    [field: NotSaved]
    public event Action? Changed;

    public Scenario Scenario => _scenario ??= ScenarioCatalog.Find(_id) ?? throw new InvalidOperationException($"Unknown scenario {_id}.");

    /// <summary>False for a loaded match whose step is no longer part of the game.</summary>
    internal bool IsKnown => ScenarioCatalog.Find(_id)?.Steps.FirstOrDefault(step => step.Id == _step)?.Goals.Length == _goals.Length;

    public Step Step => Scenario.Steps[Index];
    public int Index => Scenario.IndexOf(_step);
    public IReadOnlyList<GoalState> Goals => _goals;
    public Outcome Outcome { get; private set; }

    /// <summary>True when the player reads and goes on himself.</summary>
    public bool WaitsForPlayer => Outcome == Outcome.Open && _goals.Length == 0;

    /// <summary>True while the match stands still for a text. Orders wait until it goes on.</summary>
    public bool HoldsMatch => Outcome == Outcome.Open && Step.HoldsMatch;

    public bool ShowsHint => Outcome == Outcome.Open && Step.Hint is not null && _stage.Seconds >= Step.HintAfter && _secondsDone == 0;
    public IEnumerable<Mark> Marks => Outcome == Outcome.Open ? Step.Marks?.Invoke(_stage) ?? [] : [];

    /// <summary>What has been said over the radio so far, by whomever.</summary>
    public IReadOnlyList<SpokenLine> Lines => _stage.Lines;

    /// <summary>The squads on the player's side that he does not lead, with their names.</summary>
    public IReadOnlyDictionary<int, string> Allies => _stage.Allies;

    /// <summary>The platoon as it went into this mission.</summary>
    public Platoon? Platoon => _stage.Platoon;

    public string Status => Scenario.Mission?.Status?.Invoke(_stage) ?? "";
    public bool CanLeave => Outcome == Outcome.Open && Scenario.Mission?.CanLeave(_stage) == true;

    /// <summary>What the player can have done right now by a button of the mission.</summary>
    public IReadOnlyList<MissionAction> Actions => Outcome == Outcome.Open ? [.. Scenario.Mission?.Actions.Where(action => action.IsAvailable(_stage)) ?? []] : [];

    /// <summary>Why the player might want to wait with it, to be asked before it is done. Null when there is no reason.</summary>
    public string? DoubtAbout(MissionAction action) => action.Doubt?.Invoke(_stage);

    public void Do(MissionAction action)
    {
        if (Outcome == Outcome.Open && action.IsAvailable(_stage)) action.Do(_stage);
    }

    /// <summary>What has become of a mission, once it is over.</summary>
    public MissionEnding? Ending => Outcome == Outcome.Open ? null : Scenario.Mission?.End(_stage);

    internal Stage Stage => _stage;

    /// <summary>Looks at what has happened. To be called with every picture, also while the match is held.</summary>
    public void Update(PlayerView view, float seconds)
    {
        _stage.View = view;
        if (Outcome != Outcome.Open) return;
        _stage.Seconds += seconds;
        Scenario.Meanwhile?.Invoke(_stage);
        if (Scenario.IsLost(_stage))
        {
            Decide(Outcome.Lost);
            return;
        }

        var goals = Step.Goals;
        for (var i = 0; i < goals.Length; i++)
        {
            if (_goals[i] != GoalState.Open) continue;
            if (goals[i].IsMet(_stage)) _goals[i] = GoalState.Met;
            else if (goals[i].IsFailed?.Invoke(_stage) == true) _goals[i] = GoalState.Failed;
            if (_goals[i] != GoalState.Failed || goals[i].IsOptional || Step.Ends is not null) continue;
            Decide(Outcome.Lost);
            return;
        }
        var hasEnded = Step.Ends?.Invoke(_stage)
            ?? goals.Length > 0 && !goals.Zip(_goals).Any(goal => !goal.First.IsOptional && goal.Second != GoalState.Met);
        if (!hasEnded) return;
        _secondsDone += seconds;
        if (_secondsDone >= SecondsToSeeSuccess) GoOn();
    }

    /// <summary>The player has read the text, or he wants to leave out this step.</summary>
    public void GoOn()
    {
        if (Outcome != Outcome.Open) return;
        var next = Step.Next?.Invoke(_stage) is { } id ? Scenario.IndexOf(id) : Index + 1;
        if (next < Scenario.Steps.Count) Enter(Scenario.Steps[next]);
        else Decide(Outcome.Won);
    }

    internal void Hear(Command command) => _stage.Hear(command);

    private void Enter(Step step)
    {
        _step = step.Id;
        _goals = new GoalState[step.Goals.Length];
        _secondsDone = 0;
        _stage.BeginStep();
        step.Begin?.Invoke(_stage);
        Changed?.Invoke();
    }

    private void Decide(Outcome outcome)
    {
        Outcome = outcome;
        Changed?.Invoke();
    }
}
