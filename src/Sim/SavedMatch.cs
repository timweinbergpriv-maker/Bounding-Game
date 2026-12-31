using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Bounding.Sim;

/// <summary>What a list of saved matches shows about one of them, without reading the match itself.</summary>
/// <param name="View">Whatever the view wants to find again, such as the camera. The simulation does not look into it.</param>
public sealed record SaveInfo(string Name, DateTime SavedAt, int Tick, int Fit, int Men, string View = "")
{
    /// <summary>False for a match that this version of the game certainly cannot load.</summary>
    public bool IsLoadable { get; init; } = true;

    /// <summary>True for a match from another version of the game. It is taken over as well as possible.</summary>
    public bool IsFromOtherVersion { get; init; }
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
/// state is decided by <see cref="StateSchema"/>, not here. The state begins with a description of
/// its types, by which later versions of the game can read it: see <see cref="StateLayout"/>.
/// </summary>
internal static class SavedMatch
{
    /// <summary>Version of the file around the state, which describes itself.</summary>
    private const int Format = 2;

    /// <summary>The first files had no description of their types, so that only the same version can read them.</summary>
    private const int FormatWithoutLayout = 1;

    /// <summary>How long a match from another version has to run by itself before the player gets it.</summary>
    private const int TrialTicks = 3 * Simulation.TicksPerSecond;

    private static readonly byte[] Magic = "BOUNDING"u8.ToArray();

    /// <summary>Packs a state and writes it with its head. This may happen on any thread.</summary>
    public static void Write(Stream stream, SaveInfo info, byte[] state, CompressionLevel level = CompressionLevel.Fastest)
    {
        using var packed = new MemoryStream();
        using (var packer = new DeflateStream(packed, level, leaveOpen: true)) packer.Write(state);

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
        return Guard(() => ReadHead(input)).Info;
    }

    public static (SaveInfo Info, Simulation Simulation, int Player, IBot[] Bots, ScenarioRun? Script) Read(Stream stream)
    {
        using var input = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
        var (info, format) = Guard(() => ReadHead(input));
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
            var hasLayout = format != FormatWithoutLayout;
            if (info.IsFromOtherVersion) TryOut(Restore(state, hasLayout));
            var (simulation, player, bots, script) = Restore(state, hasLayout);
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
        StateSchema.Match.Layout.Write(output);
        output.Write(player);
        output.Write(simulation.Map.Width);
        output.Write(simulation.Map.Depth);
        var writer = new StateWriter(output, StateSchema.Match);
        writer.Write(simulation.Map, typeof(GameMap));
        writer.Write(simulation, typeof(Simulation));
        writer.Write(bots, typeof(IBot[]));
        writer.Write(script, typeof(ScenarioRun));
        output.Flush();
        return state.ToArray();
    }

    internal static (Simulation Simulation, int Player, IBot[] Bots, ScenarioRun? Script) Restore(Stream state, bool hasLayout)
    {
        state.Position = 0;
        using var input = new BinaryReader(state, Encoding.UTF8, leaveOpen: true);
        var layout = hasLayout ? StateLayout.Read(input, StateSchema.Match) : StateSchema.Match.Layout;
        var player = input.ReadInt32();
        var reader = new StateReader(input, layout);
        // The map comes first and complete: ways, cover and views are measured from it.
        var map = new GameMap(input.ReadInt32(), input.ReadInt32());
        reader.Read(typeof(GameMap), map);
        var simulation = new Simulation(map, seed: 0);
        reader.Read(typeof(Simulation), simulation);
        var bots = (IBot[])reader.Read(typeof(IBot[]))!;
        var script = (ScenarioRun?)reader.Read(typeof(ScenarioRun));
        reader.Complete(simulation.World, map, simulation);
        return (simulation, player, bots, script);
    }

    /// <summary>
    /// Lets a match from another version go on for a moment. Better it fails here, where the player can still
    /// be told, than in the middle of the game.
    /// </summary>
    private static void TryOut((Simulation Simulation, int Player, IBot[] Bots, ScenarioRun? Script) match)
    {
        if (match.Script is { IsKnown: false }) throw new SaveException(SaveProblem.OtherVersion);
        try
        {
            for (var tick = 0; tick < TrialTicks; tick++)
            {
                foreach (var bot in match.Bots)
                    foreach (var command in bot.Think(match.Simulation.TakeSnapshot(bot.Player))) match.Simulation.Submit(bot.Player, command);
                match.Simulation.Step();
                match.Simulation.TakeSnapshot(match.Player);
            }
        }
        catch (Exception problem)
        {
            throw new SaveException(SaveProblem.OtherVersion, problem);
        }
    }

    /// <summary>The types of the version that saved a match.</summary>
    internal static StateLayout ReadLayout(Stream stream)
    {
        using var input = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
        ReadHead(input);
        input.ReadInt32();
        input.ReadBytes(SHA256.HashSizeInBytes);
        using var unpacker = new DeflateStream(stream, CompressionMode.Decompress, leaveOpen: true);
        using var state = new MemoryStream();
        unpacker.CopyTo(state);
        state.Position = 0;
        using var content = new BinaryReader(state);
        return StateLayout.Read(content, StateSchema.Match);
    }

    private static (SaveInfo Info, int Format) ReadHead(BinaryReader input)
    {
        if (!input.ReadBytes(Magic.Length).AsSpan().SequenceEqual(Magic)) throw new InvalidDataException("Kein Spielstand.");
        var format = input.ReadInt32();
        if (format is not (Format or FormatWithoutLayout)) throw new SaveException(SaveProblem.OtherVersion);
        var fingerprint = input.ReadString();
        var info = JsonSerializer.Deserialize<SaveInfo>(input.ReadString()) ?? throw new InvalidDataException("Der Kopf fehlt.");
        var isSame = fingerprint == StateSchema.Match.Fingerprint;
        return (info with { IsFromOtherVersion = !isSame, IsLoadable = isSame || format != FormatWithoutLayout }, format);
    }

    /// <summary>A broken file can fail anywhere while it is read. For the player it is always the same.</summary>
    internal static T Guard<T>(Func<T> read)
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
