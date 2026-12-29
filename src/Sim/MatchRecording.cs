using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Bounding.Sim;

/// <summary>What a list of recorded matches shows about one of them.</summary>
/// <param name="Winner">Who has won, or -1 for a match that was left before its end.</param>
/// <param name="View">Whatever the view wants to find again. The simulation does not look into it.</param>
public sealed record RecordingInfo(DateTime RecordedAt, GameMode Mode, int Player, int FirstTick, int LastTick, int Winner, string View = "")
{
    public int Ticks => LastTick - FirstTick;
}

/// <summary>
/// A match to be watched again: how it stood when the recording began, and every command since. The rest is worked
/// out anew. That only gives the same match if the rules are still the same, so fingerprints taken on the way
/// tell up to where it does.
/// </summary>
public sealed class MatchRecording
{
    /// <summary>Between two fingerprints of the match.</summary>
    internal const int TicksPerCheck = 5 * Simulation.TicksPerSecond;

    private const int Format = 1;
    private static readonly byte[] Magic = "BOUNDREC"u8.ToArray();
    private static readonly JsonSerializerOptions Options = new() { IncludeFields = true };

    internal MatchRecording(RecordingInfo info, byte[] start, IReadOnlyList<IssuedCommand> commands, IReadOnlyList<ulong> checks) =>
        (Info, Start, Commands, Checks) = (info, start, commands, checks);

    public RecordingInfo Info { get; }

    /// <summary>The state at the first step, as in a saved match.</summary>
    internal byte[] Start { get; }

    internal IReadOnlyList<IssuedCommand> Commands { get; }

    /// <summary>One <see cref="Simulation.StateHash"/> for every <see cref="TicksPerCheck"/>, the first of the start.</summary>
    internal IReadOnlyList<ulong> Checks { get; }

    public void Write(Stream stream)
    {
        using var content = new MemoryStream();
        using (var output = new BinaryWriter(content, Encoding.UTF8, leaveOpen: true))
        {
            output.Write(Start.Length);
            output.Write(Start);
            output.Write(JsonSerializer.Serialize(Commands, Options));
            output.Write(Checks.Count);
            foreach (var check in Checks) output.Write(check);
        }
        using var file = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        file.Write(Magic);
        file.Write(Format);
        file.Write(JsonSerializer.Serialize(Info));
        file.Write(SHA256.HashData(content.GetBuffer().AsSpan(0, (int)content.Length)));
        file.Flush();
        using var packer = new DeflateStream(stream, CompressionLevel.Fastest, leaveOpen: true);
        packer.Write(content.GetBuffer(), 0, (int)content.Length);
    }

    /// <summary>Reads only what a list shows. Throws a <see cref="SaveException"/> when that fails.</summary>
    public static RecordingInfo ReadInfo(Stream stream)
    {
        using var input = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
        return SavedMatch.Guard(() => ReadHead(input));
    }

    /// <summary>Throws a <see cref="SaveException"/> when the file does not hold a recording this version can read.</summary>
    public static MatchRecording Read(Stream stream)
    {
        using var file = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
        return SavedMatch.Guard(() =>
        {
            var info = ReadHead(file);
            var hash = file.ReadBytes(SHA256.HashSizeInBytes);
            using var unpacker = new DeflateStream(stream, CompressionMode.Decompress, leaveOpen: true);
            using var content = new MemoryStream();
            unpacker.CopyTo(content);
            if (!SHA256.HashData(content.GetBuffer().AsSpan(0, (int)content.Length)).AsSpan().SequenceEqual(hash))
                throw new InvalidDataException("Die Prüfsumme stimmt nicht.");
            content.Position = 0;
            using var input = new BinaryReader(content, Encoding.UTF8);
            var start = input.ReadBytes(input.ReadInt32());
            List<IssuedCommand> commands;
            try
            {
                commands = JsonSerializer.Deserialize<List<IssuedCommand>>(input.ReadString(), Options) ?? [];
            }
            catch (Exception problem) when (problem is JsonException or NotSupportedException)
            {
                // The file is sound, so there are commands in it that this version does not know.
                throw new SaveException(SaveProblem.OtherVersion, problem);
            }
            var checks = new ulong[input.ReadInt32()];
            for (var i = 0; i < checks.Length; i++) checks[i] = input.ReadUInt64();
            return new MatchRecording(info, start, commands, checks);
        });
    }

    private static RecordingInfo ReadHead(BinaryReader input)
    {
        if (!input.ReadBytes(Magic.Length).AsSpan().SequenceEqual(Magic)) throw new InvalidDataException("Keine Aufzeichnung.");
        if (input.ReadInt32() != Format) throw new SaveException(SaveProblem.OtherVersion);
        return JsonSerializer.Deserialize<RecordingInfo>(input.ReadString()) ?? throw new InvalidDataException("Der Kopf fehlt.");
    }
}

/// <summary>Writes down what happens in a match from now on. It costs next to nothing while the match runs.</summary>
internal sealed class Recorder
{
    private readonly byte[] _start;
    private readonly int _firstTick;
    private readonly List<IssuedCommand> _commands = [];
    private readonly List<ulong> _checks = [];

    public Recorder(Simulation simulation, int player)
    {
        _start = SavedMatch.State(simulation, player, [], null);
        _firstTick = simulation.Tick;
        _checks.Add(simulation.StateHash());
        simulation.Recorder = this;
    }

    /// <summary>
    /// Every command counts, also one that the simulation refuses: even that changes what the squad says about itself.
    /// </summary>
    public void Note(int tick, int player, Command command) => _commands.Add(new IssuedCommand(tick, player, command));

    public void NoteStep(Simulation simulation)
    {
        if ((simulation.Tick - _firstTick) % MatchRecording.TicksPerCheck == 0) _checks.Add(simulation.StateHash());
    }

    /// <summary>What there is so far. The match may go on afterwards.</summary>
    public MatchRecording Take(Simulation simulation, int player, DateTime now, string view)
    {
        var info = new RecordingInfo(now, simulation.Mode, player, _firstTick, simulation.Tick, simulation.World.Operation?.Winner ?? -1, view);
        return new MatchRecording(info, _start, [.. _commands], [.. _checks]);
    }
}

/// <summary>Gives a match the commands of a recording, each at its time.</summary>
internal sealed class CommandFeed
{
    private readonly IReadOnlyList<IssuedCommand> _commands;
    private int _next;

    public CommandFeed(IReadOnlyList<IssuedCommand> commands, int tick)
    {
        _commands = commands;
        while (_next < commands.Count && commands[_next].Tick < tick) _next++;
    }

    public IEnumerable<IssuedCommand> At(int tick)
    {
        while (_next < _commands.Count && _commands[_next].Tick == tick) yield return _commands[_next++];
    }
}
