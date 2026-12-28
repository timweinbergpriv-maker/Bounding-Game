namespace Bounding.Sim;

/// <summary>The names squads go by on the radio: one word each, in the order of the player's squads.</summary>
public static class CallSigns
{
    public static readonly string[] Names =
    [
        "Alfa", "Bravo", "Charlie", "Delta", "Echo", "Foxtrott", "Golf", "Hotel", "India", "Juliett", "Kilo", "Lima", "Mike",
        "November", "Oscar", "Papa", "Quebec", "Romeo", "Sierra", "Tango", "Uniform", "Victor", "Whiskey", "X-Ray", "Yankee", "Zulu",
    ];

    /// <summary>The names of all squads of a player by their numbers. His own squads are always in the snapshot.</summary>
    public static IReadOnlyDictionary<int, string> Of(Snapshot snapshot, int player) => snapshot.Squads
        .Where(squad => squad.Player == player).OrderBy(squad => squad.Id)
        .Select((squad, index) => (squad.Id, Name: index < Names.Length ? Names[index] : $"Trupp {index + 1}"))
        .ToDictionary(squad => squad.Id, squad => squad.Name);
}
