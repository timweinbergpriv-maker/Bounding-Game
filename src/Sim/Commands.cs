using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Bounding.Sim;

public enum Approach : byte
{
    Careful,
    Fast,
    Stealthy,
}

/// <summary>How much a squad may decide on its own.</summary>
public enum Freedom : byte
{
    Normal,
    Tight,
    Free,
}

public enum FireRule : byte
{
    Free,
    OnSight,
    ReturnFire,
    Hold,
}

/// <summary>
/// What a squad is to do. Only the target is mandatory.
/// </summary>
public sealed record Order(
    Vector2 Target,
    float? Facing = null,
    Formation Formation = Formation.Wedge,
    Approach Approach = Approach.Careful,
    Freedom Freedom = Freedom.Normal,
    FireRule FireRule = FireRule.Free)
{
    internal bool IsValid =>
        float.IsFinite(Target.X) && float.IsFinite(Target.Y) && float.IsFinite(Facing ?? 0)
        && Enum.IsDefined(Formation) && Enum.IsDefined(Approach) && Enum.IsDefined(Freedom) && Enum.IsDefined(FireRule);
}

/// <summary>
/// Everything that changes a match is a command: from the mouse, a bot or, later, the network.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(MoveCommand), "move")]
[JsonDerivedType(typeof(StopCommand), "stop")]
[JsonDerivedType(typeof(ActCommand), "act")]
[JsonDerivedType(typeof(SetMissionCommand), "mission")]
[JsonDerivedType(typeof(JoinMissionCommand), "join")]
[JsonDerivedType(typeof(RemoveMissionCommand), "dismiss")]
[JsonDerivedType(typeof(BuildCommand), "build")]
[JsonDerivedType(typeof(FortifyCommand), "fortify")]
[JsonDerivedType(typeof(RecruitCommand), "recruit")]
[JsonDerivedType(typeof(TrialShellCommand), "trialShell")]
public abstract record Command(int[] SquadIds);

/// <summary>Move squads to a target. Without a facing they look the way they came.</summary>
public sealed record MoveCommand(int[] SquadIds, Order Order) : Command(SquadIds);

public sealed record StopCommand(int[] SquadIds) : Command(SquadIds);

/// <summary>Something a squad does at once, whatever its freedom allows.</summary>
public enum Deed : byte
{
    Suppress,
    Smoke,
    Storm,
    Recover,
    BreakAway,
    Grenade,
}

/// <summary>Orders a deed. The target matters for suppressing, smoke, storming and grenades.</summary>
public sealed record ActCommand(int[] SquadIds, Deed Deed, Vector2 Target) : Command(SquadIds)
{
    internal bool IsValid => Enum.IsDefined(Deed) && float.IsFinite(Target.X) && float.IsFinite(Target.Y);
}

/// <summary>
/// Has squads dig or build along a line. Holes are spread along it, one for every man; a
/// trench or a row of sandbags fills it.
/// </summary>
public sealed record FortifyCommand(int[] SquadIds, WorkKind Kind, Vector2 From, Vector2 To) : Command(SquadIds)
{
    internal bool IsValid => Enum.IsDefined(Kind)
        && float.IsFinite(From.X) && float.IsFinite(From.Y) && float.IsFinite(To.X) && float.IsFinite(To.Y);
}

/// <summary>
/// Lets a heavy shell come down at a place, to try out what it does to houses. Only a match that
/// allows trials takes it; it goes once the game has artillery of its own.
/// </summary>
public sealed record TrialShellCommand(Vector2 Target) : Command([])
{
    internal bool IsValid => float.IsFinite(Target.X) && float.IsFinite(Target.Y);
}

/// <summary>
/// Sets up a mission on the map or changes the one with the same key. The sender picks the key,
/// so that he can change or remove a mission before the simulation has even seen it. The named
/// squads take part in any case. Beyond them the mission takes on the free squads around by itself.
/// </summary>
/// <param name="Points">The course of a line, or the one place of an area or an objective.</param>
/// <param name="Facing">Where the front is. Without it the simulation works it out.</param>
public sealed record SetMissionCommand(
    int[] SquadIds, int Key, MissionKind Kind, Vector2[] Points, float Radius = 0, float? Facing = null) : Command(SquadIds)
{
    public const int HighestKey = 9999;
    public const int MostPoints = 16;

    internal bool IsValid =>
        Key is >= 0 and <= HighestKey && Enum.IsDefined(Kind) && Points is { Length: >= 1 and <= MostPoints }
        && (Kind != MissionKind.HoldLine || Points.Length >= 2)
        && Points.All(point => float.IsFinite(point.X) && float.IsFinite(point.Y))
        && float.IsFinite(Radius) && float.IsFinite(Facing ?? 0);
}

/// <summary>Adds squads to a mission that exists.</summary>
public sealed record JoinMissionCommand(int[] SquadIds, int Key) : Command(SquadIds);

/// <summary>Ends a mission. Its squads stay where they are.</summary>
public sealed record RemoveMissionCommand(int Key) : Command([]);

/// <summary>
/// Orders a building of the own base with its middle at the position, and sends the engineers
/// among the squads there to build it. Only in an operation.
/// </summary>
public sealed record BuildCommand(int[] SquadIds, StructureKind Kind, Vector2 Position, bool IsTurned = false) : Command(SquadIds);

/// <summary>Asks for a new squad from a building of the own base. Only in an operation.</summary>
public sealed record RecruitCommand(int StructureId, SquadType Type) : Command([]);

/// <summary>A command as it was executed: when, and by whom.</summary>
public sealed record IssuedCommand(int Tick, int Player, Command Command);

/// <summary>A whole match: the start plus every command is enough to play it again.</summary>
public sealed record Replay(uint Seed, int LastTick, List<IssuedCommand> Commands)
{
    private static readonly JsonSerializerOptions Options = new() { IncludeFields = true };

    public string ToJson() => JsonSerializer.Serialize(this, Options);

    public static Replay FromJson(string json) =>
        JsonSerializer.Deserialize<Replay>(json, Options) ?? throw new JsonException("Empty replay.");

    public Simulation Play(Func<uint, Simulation> createMatch)
    {
        var simulation = createMatch(Seed);
        var next = 0;
        while (simulation.Tick < LastTick)
        {
            for (; next < Commands.Count && Commands[next].Tick == simulation.Tick; next++)
                simulation.Submit(Commands[next].Player, Commands[next].Command);
            simulation.Step();
        }
        return simulation;
    }
}
