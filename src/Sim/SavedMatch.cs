using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Bounding.Sim;

/// <summary>What a list of saved matches shows about one of them, without reading the match itself.</summary>
/// <param name="View">Whatever the view wants to find again, such as the camera. The simulation does not look into it.</param>
public sealed record SaveInfo(string Name, DateTime SavedAt, int Tick, int Fit, int Men, string View = "")
{
    /// <summary>False for a match from another version of the game, which can no longer be loaded.</summary>
    public bool IsLoadable { get; init; } = true;
}

public enum SaveProblem
{
    Damaged,
    OtherVersion,
}

public sealed class SaveException(SaveProblem problem, Exception? cause = null) : Exception($"Spielstand: {problem}", cause)
{
    public SaveProblem Problem { get; } = problem;
}

/// <summary>
/// A match as a file: a short head for lists, then the complete state. What belongs to the
/// state is decided by <see cref="StateSchema"/>, not here.
/// </summary>
internal static class SavedMatch
{
    /// <summary>Version of the head. The state has its own fingerprint.</summary>
    private const int Format = 1;

    private static readonly byte[] Magic = "BOUNDING"u8.ToArray();

    public static void Write(Stream stream, SaveInfo info, Simulation simulation, int player, IBot[] bots, ScenarioRun? script)
    {
        var state = State(simulation, player, bots, script);
        using var packed = new MemoryStream();
        using (var packer = new DeflateStream(packed, CompressionLevel.Fastest, leaveOpen: true)) packer.Write(state);

        using var output = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        output.Write(Magic);
        output.Write(Format);
        output.Write(StateSchema.Match.Fingerprint);
        output.Write(JsonSerializer.Serialize(info));
        output.Write(state.Length);
        output.Write(SHA256.HashData(state));
        output.Write(packed.GetBuffer(), 0, (int)packed.Length);
    }

    public static SaveInfo ReadInfo(Stream stream)
    {
        using var input = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
        return Guard(() => ReadHead(input));
    }

    public static (SaveInfo Info, Simulation Simulation, int Player, IBot[] Bots, ScenarioRun? Script) Read(Stream stream)
    {
        using var input = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
        var info = Guard(() => ReadHead(input));
        if (!info.IsLoadable) throw new SaveException(SaveProblem.OtherVersion);
        return Guard(() =>
        {
            var length = input.ReadInt32();
            var hash = input.ReadBytes(SHA256.HashSizeInBytes);
            using var unpacker = new DeflateStream(stream, CompressionMode.Decompress, leaveOpen: true);
            using var state = new MemoryStream();
            unpacker.CopyTo(state);
            if (state.Length != length || !SHA256.HashData(state.GetBuffer().AsSpan(0, length)).AsSpan().SequenceEqual(hash))
                throw new InvalidDataException("Die Prüfsumme stimmt nicht.");
            state.Position = 0;
            var (simulation, player, bots, script) = Restore(state);
            // The texts and goals are not in the file. Without them the match cannot go on.
            if (script is { IsKnown: false }) throw new SaveException(SaveProblem.OtherVersion);
            return (info, simulation, player, bots, script);
        });
    }

    /// <summary>Every saved value of the match, one after the other.</summary>
    internal static byte[] State(Simulation simulation, int player, IBot[] bots, ScenarioRun? script)
    {
        using var state = new MemoryStream();
        using var output = new BinaryWriter(state);
        output.Write(player);
        output.Write(simulation.Map.Width);
        output.Write(simulation.Map.Depth);
        var writer = new StateWriter(output);
        writer.Write(simulation.Map, typeof(GameMap));
        writer.Write(simulation, typeof(Simulation));
        writer.Write(bots, typeof(IBot[]));
        writer.Write(script, typeof(ScenarioRun));
        output.Flush();
        return state.ToArray();
    }

    private static (Simulation Simulation, int Player, IBot[] Bots, ScenarioRun? Script) Restore(Stream state)
    {
        using var input = new BinaryReader(state, Encoding.UTF8, leaveOpen: true);
        var player = input.ReadInt32();
        var reader = new StateReader(input);
        // The map comes first and complete: ways, cover and views are measured from it.
        var map = new GameMap(input.ReadInt32(), input.ReadInt32());
        reader.Read(typeof(GameMap), map);
        var simulation = new Simulation(map, seed: 0);
        reader.Read(typeof(Simulation), simulation);
        return (simulation, player, (IBot[])reader.Read(typeof(IBot[]))!, (ScenarioRun?)reader.Read(typeof(ScenarioRun)));
    }

    private static SaveInfo ReadHead(BinaryReader input)
    {
        if (!input.ReadBytes(Magic.Length).AsSpan().SequenceEqual(Magic)) throw new InvalidDataException("Kein Spielstand.");
        if (input.ReadInt32() != Format) throw new SaveException(SaveProblem.OtherVersion);
        var fingerprint = input.ReadString();
        var info = JsonSerializer.Deserialize<SaveInfo>(input.ReadString()) ?? throw new InvalidDataException("Der Kopf fehlt.");
        return info with { IsLoadable = fingerprint == StateSchema.Match.Fingerprint };
    }

    /// <summary>A broken file can fail anywhere while it is read. For the player it is always the same.</summary>
    private static T Guard<T>(Func<T> read)
    {
        try
        {
            return read();
        }
        catch (Exception problem) when (problem is not SaveException)
        {
            throw new SaveException(SaveProblem.Damaged, problem);
        }
    }
}
