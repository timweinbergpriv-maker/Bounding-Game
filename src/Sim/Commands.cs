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

/// <summary>How squads go about an attack.</summary>
public enum AttackWay : byte
{
    /// <summary>They fight their way forward as their leaders see fit: in bounds, round the side or not at all.</summary>
    Bounds,

    /// <summary>The riflemen run at the enemy at once and do not stop for his fire. The machine guns cover them.</summary>
    Storm,

    /// <summary>Everybody goes where he can fire at the enemy and fights him from there. Nobody closes in.</summary>
    Fire,
}

public enum FireRule : byte
{
    Free,
    OnSight,
    ReturnFire,
    Hold,
}

/// <summary>
/// What a squad is to do. Only the target is mandatory. What is null goes the way the player has
/// set it for the squad, see <see cref="Conduct"/>.
/// </summary>
public sealed record Order(
    Vector2 Target,
    float? Facing = null,
    Formation? Formation = Formation.Wedge,
    Approach? Approach = Approach.Careful,
    Freedom? Freedom = Freedom.Normal,
    FireRule? FireRule = FireRule.Free)
{
    /// <summary>The order with the squad's own ways wherever it leaves them open.</summary>
    public Order FilledWith(Conduct conduct) => this with
    {
        Formation = Formation ?? conduct.Formation,
        Approach = Approach ?? conduct.Approach,
        Freedom = Freedom ?? conduct.Freedom,
        FireRule = FireRule ?? conduct.FireRule,
    };

    internal bool IsValid =>
        float.IsFinite(Target.X) && float.IsFinite(Target.Y) && float.IsFinite(Facing ?? 0)
        && IsKnown(Formation) && IsKnown(Approach) && IsKnown(Freedom) && IsKnown(FireRule);

    internal static bool IsKnown<T>(T? value) where T : struct, Enum => value is not { } given || Enum.IsDefined(given);
}

/// <summary>How a squad goes about its orders unless an order says otherwise. The player sets it for each squad.</summary>
public readonly record struct Conduct(Formation Formation, Approach Approach, Freedom Freedom, FireRule FireRule)
{
    public static readonly Conduct Standard = new(Formation.Wedge, Approach.Careful, Freedom.Normal, FireRule.Free);
}

/// <summary>
/// Everything that changes a match is a command: from the mouse, a bot or, later, the network.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(MoveCommand), "move")]
[JsonDerivedType(typeof(StopCommand), "stop")]
[JsonDerivedType(typeof(AttackCommand), "attack")]
[JsonDerivedType(typeof(ConductCommand), "conduct")]
[JsonDerivedType(typeof(ActCommand), "act")]
[JsonDerivedType(typeof(SetMissionCommand), "mission")]
[JsonDerivedType(typeof(JoinMissionCommand), "join")]
[JsonDerivedType(typeof(RemoveMissionCommand), "dismiss")]
[JsonDerivedType(typeof(BuildCommand), "build")]
[JsonDerivedType(typeof(FortifyCommand), "fortify")]
[JsonDerivedType(typeof(DropWorkCommand), "dropWork")]
[JsonDerivedType(typeof(RecruitCommand), "recruit")]
[JsonDerivedType(typeof(FireSupportCommand), "fireSupport")]
[JsonDerivedType(typeof(CeaseFireCommand), "ceaseFire")]
[JsonDerivedType(typeof(CallWaveCommand), "callWave")]
[JsonDerivedType(typeof(PlayOnCommand), "playOn")]
[JsonDerivedType(typeof(TrialShellCommand), "trialShell")]
[JsonDerivedType(typeof(WatchCommand), "watch")]
[JsonDerivedType(typeof(QueueCommand), "queue")]
public abstract record Command(int[] SquadIds);

/// <summary>Move squads to a target. Without a facing they look the way they came.</summary>
public sealed record MoveCommand(int[] SquadIds, Order Order) : Command(SquadIds);

public sealed record StopCommand(int[] SquadIds) : Command(SquadIds);

/// <summary>
/// Go for the enemy at the target and follow him when he moves. Machine guns go where they can
/// fire at him, medics stay behind the others.
/// </summary>
public sealed record AttackCommand(int[] SquadIds, Order Order, [field: IfMissing(AttackWay.Bounds)] AttackWay Way = AttackWay.Bounds) : Command(SquadIds)
{
    internal bool IsValid => Order is { IsValid: true } && Enum.IsDefined(Way);
}

/// <summary>
/// Sets how squads go about this and every later order. What is left out stays as it is. All but the
/// formation counts at once; a squad takes up another formation with its next order.
/// </summary>
public sealed record ConductCommand(
    int[] SquadIds, Formation? Formation = null, Approach? Approach = null, Freedom? Freedom = null, FireRule? FireRule = null) : Command(SquadIds)
{
    public Conduct Change(Conduct conduct) => new(
        Formation ?? conduct.Formation, Approach ?? conduct.Approach, Freedom ?? conduct.Freedom, FireRule ?? conduct.FireRule);

    internal bool IsValid => Order.IsKnown(Formation) && Order.IsKnown(Approach) && Order.IsKnown(Freedom) && Order.IsKnown(FireRule);
}

/// <summary>
/// An order for later: every squad takes it up on its own as soon as it is done with what it was told before. A squad
/// that has nothing to do begins at once. Any order that comes without this ends what still waits.
/// </summary>
/// <param name="Next">The order itself. The squads it names itself do not count.</param>
public sealed record QueueCommand(int[] SquadIds, Command Next) : Command(SquadIds)
{
    /// <summary>The same command for later, or the command itself if it takes effect at once in any case.</summary>
    public static Command Of(Command command) => CanWait(command) ? new QueueCommand(command.SquadIds, command with { SquadIds = [] }) : command;

    /// <summary>The order as it was before it was put off.</summary>
    [JsonIgnore]
    public Command Order => Next with { SquadIds = SquadIds };

    /// <summary>What a command asks for, no matter whether now or later.</summary>
    public static Command Plain(Command command) => command is QueueCommand queue ? queue.Order : command;

    public static bool CanWait(Command command) => command is MoveCommand or AttackCommand or ActCommand or FortifyCommand or BuildCommand;

    internal bool IsValid => Next switch
    {
        MoveCommand move => move.Order is { IsValid: true },
        AttackCommand attack => attack.IsValid,
        ActCommand act => act.IsValid,
        FortifyCommand build => build.IsValid,
        BuildCommand => true,
        _ => false,
    };
}

/// <summary>Something a squad does at once, whatever its freedom allows.</summary>
public enum Deed : byte
{
    Suppress,
    Smoke,
    Storm,
    Recover,
    BreakAway,
    Grenade,

    /// <summary>Has a drone team watch the place from above.</summary>
    Scout,

    /// <summary>Has a drone team fly a strike drone at the place.</summary>
    DroneStrike,

    /// <summary>With the heavy weapon the squad carries for it, such as rockets.</summary>
    Bombard,

    /// <summary>Has a squad on foot get into the vehicle at the place.</summary>
    Board,

    /// <summary>Lets the squad inside a vehicle get out.</summary>
    Dismount,

    /// <summary>Has engineers take away the wire, tank traps and mines they know of around the place.</summary>
    Clear,

    /// <summary>Has engineers build a whole position at the place: a trench and a roofed way behind it. Next to an own outpost it goes in front of the outpost.</summary>
    Entrench,

    /// <summary>Has engineers put charges on the bridge at the place and blow it up once the own men are clear of it.</summary>
    Demolish,

    /// <summary>Has engineers lay a new deck across the gap of the blown up bridge at the place.</summary>
    Mend,
}

/// <summary>Orders a deed. For recovering the target may name one man by his place, else the squad takes the nearest.</summary>
public sealed record ActCommand(int[] SquadIds, Deed Deed, Vector2 Target) : Command(SquadIds)
{
    internal bool IsValid => Enum.IsDefined(Deed) && float.IsFinite(Target.X) && float.IsFinite(Target.Y);
}

/// <summary>
/// Has squads dig or build along a line. Holes are spread along it, one for every man; a
/// trench or a row of sandbags fills it. Several squads share the line between them.
/// </summary>
/// <param name="Facing">Which way the work looks. Left out, it looks to the enemy or away from where the squad comes.</param>
/// <param name="Bends">Where the line bends between its two ends.</param>
/// <param name="HasCoveredWay">Behind the middle of a trench goes a way under a roof. Only engineers build that.</param>
/// <param name="Joins">The squads help with the unfinished work at From, whatever it is, instead of beginning a new one.</param>
public sealed record FortifyCommand(
    int[] SquadIds, WorkKind Kind, Vector2 From, Vector2 To, float? Facing = null, Vector2[]? Bends = null, [field: IfMissing(false)] bool HasCoveredWay = false, [field: IfMissing(false)] bool Joins = false) : Command(SquadIds)
{
    public const int MostBends = 14;

    [JsonIgnore]
    public Vector2[] Path => [From, .. Bends ?? [], To];

    internal bool IsValid => Enum.IsDefined(Kind) && (Bends?.Length ?? 0) <= MostBends && float.IsFinite(Facing ?? 0)
        && Array.TrueForAll(Path, place => float.IsFinite(place.X) && float.IsFinite(place.Y));
}

/// <summary>Gives up the unfinished work at a place. What stands so far stays.</summary>
public sealed record DropWorkCommand(Vector2 Place) : Command([])
{
    internal bool IsValid => float.IsFinite(Place.X) && float.IsFinite(Place.Y);
}

/// <summary>
/// Lets a heavy shell come down at a place, to try out what it does to houses. Only a match that
/// allows trials takes it; it goes once the game has artillery of its own.
/// </summary>
public sealed record TrialShellCommand(Vector2 Target) : Command([])
{
    internal bool IsValid => float.IsFinite(Target.X) && float.IsFinite(Target.Y);
}

/// <summary>Shows both sides or only what the own men know. Only on the practice ground.</summary>
public sealed record WatchCommand(bool SeesAll) : Command([]);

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

/// <summary>Calls for fire of the guns off the map at a place. Only in an operation.</summary>
public sealed record FireSupportCommand(FireKind Kind, Vector2 Target) : Command([])
{
    internal bool IsValid => Enum.IsDefined(Kind) && float.IsFinite(Target.X) && float.IsFinite(Target.Y);
}

/// <summary>Stops the guns off the map.</summary>
public sealed record CeaseFireCommand() : Command([]);

/// <summary>Lets the next wave come before its time. Only during a lull of a defence, and only for the one who defends.</summary>
public sealed record CallWaveCommand() : Command([]);

/// <summary>Goes on with an operation that has been decided. From then on nobody wins any more.</summary>
public sealed record PlayOnCommand() : Command([]);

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
