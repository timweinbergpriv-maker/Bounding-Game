using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// What makes a <see cref="Scenario"/> a mission of the campaign: the briefing before it, and what
/// the platoon takes along afterwards.
/// </summary>
/// <param name="Date">Day, time and weather, as they stand at the head of the briefing.</param>
/// <param name="BriefedBy">Who gives the briefing.</param>
/// <param name="Briefing">One paragraph after the other, as it is spoken.</param>
/// <param name="Notes">What the briefing draws on the map.</param>
/// <param name="Squads">How many squads of the platoon take part, the first ones on its roll.</param>
/// <param name="End">What has become of it. Only asked once it is over.</param>
public sealed record Mission(
    string Date, string BriefedBy, IReadOnlyList<string> Briefing, IReadOnlyList<MapNote> Notes, int Squads, Func<Stage, MissionEnding> End)
{
    /// <summary>What the briefing adds because of how the missions before have ended.</summary>
    public Func<Platoon, Situation>? Situation { get; init; }

    public IReadOnlyList<string> BriefingFor(Platoon platoon) => [.. Briefing, .. Situation?.Invoke(platoon).Briefing ?? []];
    public IReadOnlyList<MapNote> NotesFor(Platoon platoon) => [.. Notes, .. Situation?.Invoke(platoon).Notes ?? []];

    /// <summary>One line about what cannot be seen on the map, such as how far the loading is.</summary>
    public Func<Stage, string>? Status { get; init; }

    /// <summary>Whether the player may end the mission, though some of his men are still on their way.</summary>
    public Func<Stage, bool> CanLeave { get; init; } = _ => false;

    /// <summary>What only this mission has to do, each with a button beside its goals.</summary>
    public IReadOnlyList<MissionAction> Actions { get; init; } = [];
}

/// <summary>The part of a briefing that depends on what has become of the platoon and its neighbours.</summary>
public sealed record Situation(IReadOnlyList<string> Briefing, IReadOnlyList<MapNote> Notes);

/// <summary>Something the player decides in a mission besides his orders, such as when to blow up a bridge.</summary>
public sealed record MissionAction(string Text, string Help, Func<Stage, bool> IsAvailable, Action<Stage> Do)
{
    /// <summary>What speaks against it at the moment. The player is then asked once more.</summary>
    public Func<Stage, string?>? Doubt { get; init; }
}

/// <summary>A name on the map of the briefing, and the way that belongs to it, if there is one.</summary>
public sealed record MapNote(string Name, Vector2 Place, MapNoteKind Kind = MapNoteKind.Place, IReadOnlyList<Vector2>? Way = null);

public enum MapNoteKind : byte
{
    Place,
    Own,
    Enemy,
}

public enum Success : byte
{
    Failed,
    Partial,
    Full,
}

/// <summary>How a mission has ended.</summary>
/// <param name="Text">What has been reached, in one or two sentences.</param>
/// <param name="Platoon">The platoon as it goes into the next mission. Null after a defeat: then nothing has changed.</param>
/// <param name="Scene">What is said afterwards.</param>
public sealed record MissionEnding(Success Success, string Title, string Text, Platoon? Platoon, IReadOnlyList<SceneLine> Scene);

public sealed record SceneLine(string Speaker, string Text);

/// <summary>Something said over the radio during a mission, whether by a squad on the map or by someone far away.</summary>
/// <param name="Id">Unique in its mission and for good: a recording is found by it.</param>
/// <param name="SquadId">The squad of the speaker, if it is on the map.</param>
/// <param name="Role">Who the speaker is to the player, for those who lead no squad.</param>
public sealed record SpokenLine(string Id, int Tick, string Speaker, string Text, int? SquadId = null, string? Role = null);
