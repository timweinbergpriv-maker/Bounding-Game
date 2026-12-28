using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Bounding.Sim;

/// <summary>
/// Everything that changes a match is a command: from the mouse, a bot or, later, the network.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(MoveCommand), "move")]
[JsonDerivedType(typeof(StopCommand), "stop")]
public abstract record Command(int[] SquadIds);

/// <summary>Move squads to a target. Without a facing they look the way they came.</summary>
public sealed record MoveCommand(
    int[] SquadIds, Vector2 Target, float? Facing, Formation Formation, Gait Gait) : Command(SquadIds);

public sealed record StopCommand(int[] SquadIds) : Command(SquadIds);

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
