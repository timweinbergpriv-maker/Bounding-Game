using System.Text.Json;
using Bounding.Sim;

namespace Bounding.Net;

public static class Protocol
{
    /// <summary>Rises with every change to the messages. Host and client must have the same.</summary>
    public const int Version = 59;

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

    /// <summary>Nothing more: this player wants to lead the other side, before the match has begun and while a place is free there.</summary>
    ChangeSide = 6,

    /// <summary>A line of text for the others: one byte that is 1 if everyone may read it and 0 if only the own side, then the text.</summary>
    Say = 7,

    /// <summary>A place on the map pointed out to the own side: x and y in centimetres.</summary>
    Point = 8,

    /// <summary>What the player calls himself, sent once he has a place in the match.</summary>
    Name = 9,

    /// <summary>One byte: 1 if this player wants to go on with the decided match, 0 if he takes that back.</summary>
    PlayOn = 10,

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
    /// The squads this player leads, of a side that two people can lead together: one byte that is 1 while
    /// two do, then the number of his squads and each id. Sent whenever that changes. Without it, and
    /// while the byte is 0, a player leads every squad of his side.
    /// </summary>
    Lead = 23,

    /// <summary>
    /// Who is in the match: one byte that is 1 while it runs, then for each of the two sides how many
    /// people lead it and how many could, then the seat of who is told, then everyone in the match with
    /// side, seat and name. Sent whenever that changes.
    /// </summary>
    Places = 24,

    /// <summary>A line someone wrote: his side, his seat, his name, one byte that is 1 if everyone may read it, then the text.</summary>
    Said = 25,

    /// <summary>A place someone of the own side pointed out: his side, his seat, his name, x and y in centimetres.</summary>
    Pointed = 26,

    /// <summary>One byte: whether someone else in the match wants to go on with it although it is decided.</summary>
    PlayOnWish = 27,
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
/// <param name="Pairs">Two against two: each side has room for two people. A side with one is his alone, a side with nobody is left to the computer.</param>
/// <param name="Victory">What decides an operation. Without it the usual rules hold.</param>
/// <param name="EnemySupply">How much of the usual supply the computer gets as side 1 of an operation, in percent. Only the host needs to know.</param>
public sealed record MatchSetup(string Map, uint Seed, GameMode Mode = GameMode.Battle, DefenceOptions? Defence = null, ForceSize Force = ForceSize.Small, Conditions Conditions = default, bool Together = false,
    bool Pairs = false, VictoryRules? Victory = null, int EnemySupply = 100)
{
    public const string Village = "village-2";

    public static bool Knows(string map) => MapCatalog.Find(map) is not null || MapSettings.FromCode(map) is not null;

    /// <summary>The sides of the map, numbered from 0.</summary>
    public int Players => 2;

    /// <summary>How many people play, the host included.</summary>
    public int People => Enumerable.Range(0, Players).Sum(PlacesOn);

    /// <summary>How many people can lead a side.</summary>
    public int PlacesOn(int side) => Together ? side == 0 ? 2 : 0 : Pairs ? 2 : 1;

    /// <summary>The sides that people lead. The others are left to the computer or to nobody.</summary>
    public int[] Led => Together ? [0] : [.. Enumerable.Range(0, Players)];

    public Simulation CreateSimulation()
    {
        var simulation = new Simulation(CreateMap(Map, Conditions), Seed);
        if (Mode == GameMode.Operation) simulation.BeginOperation(Force, Victory, EnemySupply);
        else if (Mode == GameMode.Defence) simulation.BeginDefence(Defence);
        else Armies.Deploy(simulation);
        return simulation;
    }

    public static GameMap CreateMap(string map, Conditions conditions = default)
    {
        var land = MapCatalog.Find(map) is { } made ? made.Create()
            : MapSettings.FromCode(map) is { } settings ? MapGenerator.Create(settings)
            : throw new ArgumentException($"Unknown map {map}.");
        land.Conditions = land.Scenery.Fit(conditions);
        return land;
    }
}

/// <summary>Who is in a match, as the host tells everyone in it.</summary>
/// <param name="IsRunning">False while the host waits: before he has begun the match, or for someone who went missing.</param>
/// <param name="People">How many people lead each side just now.</param>
/// <param name="Room">How many people can lead each side.</param>
/// <param name="Members">Everyone in the match, the host first.</param>
public sealed record Places(bool IsRunning, int[] People, int[] Room, Member[] Members)
{
    /// <summary>The seat of the player who is told, on his side.</summary>
    public int Seat { get; init; }

    private const int MostMembers = 16;

    /// <summary>True for a match of more than two people.</summary>
    public bool IsOfMany => Room.Sum() > 2;

    /// <summary>How many places nobody has taken.</summary>
    public int Free => Room.Sum() - People.Sum();

    internal void Write(ByteWriter writer)
    {
        writer.Byte((byte)MessageType.Places);
        writer.Byte((byte)(IsRunning ? 1 : 0));
        for (var side = 0; side < 2; side++)
        {
            writer.Byte((byte)People[side]);
            writer.Byte((byte)Room[side]);
        }
        writer.Byte((byte)Seat);
        writer.Byte((byte)Members.Length);
        foreach (var member in Members)
        {
            writer.Byte((byte)member.Side);
            writer.Byte((byte)member.Seat);
            writer.Text(member.Name);
        }
    }

    internal static Places Read(ref ByteReader reader)
    {
        var isRunning = reader.Byte() != 0;
        var (people, room) = (new int[2], new int[2]);
        for (var side = 0; side < 2; side++) (people[side], room[side]) = (reader.Byte(), reader.Byte());
        var seat = reader.Byte();
        var members = new Member[reader.UInt(MostMembers)];
        for (var i = 0; i < members.Length; i++) members[i] = TalkLog.ReadMember(ref reader);
        reader.End();
        return new Places(isRunning, people, room, members) { Seat = seat };
    }

    /// <summary>Whether this says the same as the other about the match, whoever it is told to.</summary>
    internal bool Says(Places? other) => other is not null && IsRunning == other.IsRunning && People.SequenceEqual(other.People) && Room.SequenceEqual(other.Room)
        && Members.SequenceEqual(other.Members);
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
        writer.Flag(Conditions.IsChanging);
        writer.Byte((byte)TicksPerSecond);
        writer.Byte((byte)TicksPerSnapshot);
        writer.UInt(Match);
    }

    public static Welcome Read(ref ByteReader reader)
    {
        var welcome = new Welcome(reader.Byte(), reader.Text(LongestName), new Conditions((Daylight)reader.Byte(), (Weather)reader.Byte(), reader.Flag()), reader.Byte(), reader.Byte(), reader.UInt(int.MaxValue));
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
