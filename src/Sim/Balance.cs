using System.Text.Json;
using System.Text.Json.Serialization;

namespace Bounding.Sim;

public enum ObstacleMaterial : byte
{
    None,
    Foliage,
    Wood,
    Stone,
    Brick,
}

public sealed record MovementValues(
    Dictionary<Approach, float> Speeds, float PaceSpread, float Acceleration, float TurnRate, float PersonalSpace);

public sealed record FormationValues(float LineSpacing, float ColumnSpacing, float SquadGap);

public sealed record SquadValues(int Size, int Fireteams);

/// <summary>What stands on a cell. Concealment hides (0 to 1), height and material stop bullets.</summary>
public sealed record TerrainValues(
    bool Passable, int PathCost, float Speed, float Height, ObstacleMaterial Material, float Concealment);

/// <summary>All tunable numbers, read from Data/balance.json.</summary>
public sealed record Balance(
    MovementValues Movement,
    FormationValues Formations,
    Dictionary<SquadType, SquadValues> Squads,
    Dictionary<Terrain, TerrainValues> Terrain)
{
    public static Balance Default { get; } = Load();

    private static Balance Load()
    {
        using var stream = typeof(Balance).Assembly.GetManifestResourceStream("balance.json")
            ?? throw new InvalidOperationException("balance.json is not embedded.");
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            RespectRequiredConstructorParameters = true,
            Converters = { new JsonStringEnumConverter() },
        };
        return JsonSerializer.Deserialize<Balance>(stream, options)
            ?? throw new JsonException("balance.json is empty.");
    }
}
