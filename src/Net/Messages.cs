using System.Text.Json;
using Bounding.Sim;

namespace Bounding.Net;

public static class Protocol
{
    /// <summary>Rises with every change to the messages. Host and client must have the same.</summary>
    public const int Version = 35;

    public const int DefaultPort = 24680;
}

internal enum MessageType : byte
{
    // Client to host
    Hello = 1,
    Command = 2,
    Received = 3,

    /// <summary>One byte: 1 if this player wants another match, 0 if he takes that back.</summary>
    Rematch = 4,

    /// <summary>Squads this player gives to the other one who leads the same side: their number, then each id.</summary>
    HandOver = 5,

    // Host to client
    Welcome = 16,
    Refusal = 17,
    Text = 18,
    Snapshot = 19,
    Piece = 20,

    /// <summary>One byte: whether the host wants another match.</summary>
    RematchWish = 21,

    /// <summary>
    /// A snapshot of every second match. A late one of the match before can then never be taken for
    /// one of the new match, which begins counting its ticks from zero again.
    /// </summary>
    SnapshotOdd = 22,

    /// <summary>
    /// The squads this player leads, of a side that two people lead together: their number, then each id.
    /// Sent whenever that changes. Without it a player leads every squad of his side.
    /// </summary>
    Lead = 23,
}

public enum Refusal : byte
{
    None,

    /// <summary>The two programs are of different versions.</summary>
    OtherVersion,

    /// <summary>Every place in the match is taken.</summary>
    Full,
}

/// <summary>
/// Which match is played. The map is the village or the code of a generated one, from which every
/// computer makes the same map. The seed of the chance in the match stays with the host. Defence says how a defence is set up, Conditions are the time of day and the weather.
/// </summary>
/// <param name="Together">Both people lead side 0 together against the computer, instead of one side each against each other.</param>
public sealed record MatchSetup(string Map, uint Seed, GameMode Mode = GameMode.Battle, DefenceOptions? Defence = null, ForceSize Force = ForceSize.Small, Conditions Conditions = default, bool Together = false)
{
    public const string Village = "village";

    public static bool Knows(string map) => map == Village || MapSettings.FromCode(map) is not null;

    /// <summary>The sides of the map, numbered from 0.</summary>
    public int Players => 2;

    /// <summary>How many people play, the host included.</summary>
    public int People => 2;

    /// <summary>The sides that people lead. The others are left to the computer or to nobody.</summary>
    public int[] Led => Together ? [0] : [.. Enumerable.Range(0, Players)];

    public Simulation CreateSimulation()
    {
        var simulation = new Simulation(CreateMap(Map, Conditions), Seed);
        if (Mode == GameMode.Operation) simulation.BeginOperation(Force);
        else if (Mode == GameMode.Defence) simulation.BeginDefence(Defence);
        else Armies.Deploy(simulation);
        return simulation;
    }

    public static GameMap CreateMap(string map, Conditions conditions = default)
    {
        var land = map == Village ? VillageMatch.CreateMap()
            : MapSettings.FromCode(map) is { } settings ? MapGenerator.Create(settings)
            : throw new ArgumentException($"Unknown map {map}.");
        land.Conditions = conditions;
        return land;
    }
}

/// <summary>What the host tells a client who may join.</summary>
/// <param name="Match">Rises with every new match on this line. The same number again means: back in the match that was running.</param>
internal sealed record Welcome(int Player, string Map, Conditions Conditions, int TicksPerSecond, int TicksPerSnapshot, int Match = 0)
{
    /// <summary>The type that snapshots of this match travel under.</summary>
    public MessageType SnapshotType => SnapshotTypeOf(Match);

    public static MessageType SnapshotTypeOf(int match) => match % 2 == 0 ? MessageType.Snapshot : MessageType.SnapshotOdd;

    private const int LongestName = 64;

    public void Write(ByteWriter writer)
    {
        writer.Byte((byte)MessageType.Welcome);
        writer.Byte((byte)Player);
        writer.Text(Map);
        writer.Byte((byte)Conditions.Daylight);
        writer.Byte((byte)Conditions.Weather);
        writer.Byte((byte)TicksPerSecond);
        writer.Byte((byte)TicksPerSnapshot);
        writer.UInt(Match);
    }

    public static Welcome Read(ref ByteReader reader)
    {
        var welcome = new Welcome(reader.Byte(), reader.Text(LongestName), new Conditions((Daylight)reader.Byte(), (Weather)reader.Byte()), reader.Byte(), reader.Byte(), reader.UInt(int.MaxValue));
        reader.End();
        if (welcome.TicksPerSecond == 0 || welcome.TicksPerSnapshot == 0) throw new WireException("Welcome without a rate.");
        return welcome;
    }
}

/// <summary>
/// Commands travel as the same JSON that replays are stored in. A new kind of command is then
/// known to the network as soon as the simulation knows it.
/// </summary>
internal static class CommandWire
{
    public const int LargestCommand = 4096;
    private const int MostSquads = 256;

    private static readonly JsonSerializerOptions Options = new() { IncludeFields = true };

    public static void Write(ByteWriter writer, Command command)
    {
        writer.Byte((byte)MessageType.Command);
        writer.Bytes(JsonSerializer.SerializeToUtf8Bytes(command, Options));
    }

    /// <summary>
    /// Reads what a client sent. The simulation checks whether the command is allowed; here it
    /// only has to be well-formed enough to be handed over.
    /// </summary>
    public static Command Read(ReadOnlySpan<byte> json)
    {
        if (json.Length > LargestCommand) throw new WireException("Command too large.");
        Command? command;
        try
        {
            command = JsonSerializer.Deserialize<Command>(json, Options);
        }
        catch (Exception problem) when (problem is JsonException or NotSupportedException)
        {
            throw new WireException("Command is not readable.");
        }
        if (command?.SquadIds is null || command.SquadIds.Length > MostSquads) throw new WireException("Command names no squads.");
        return command;
    }
}
