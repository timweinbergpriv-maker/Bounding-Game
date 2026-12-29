using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// The engagement of the film before the title: machine gunners hold down a village at dusk while riflemen bound forward
/// over the open field, until a shell brings down a house. Always the same, on a map made for the camera, which looks
/// north into the low sun.
/// </summary>
public sealed class OpeningBattle : IBot
{
    /// <summary>Seconds of the match at which the machine guns open fire, the riflemen get up, the shells land and the last of them does.</summary>
    public const float FireAt = 4.4f, BoundAt = 5.4f, ShellAt = 12, LastShellAt = 14.2f;

    private const int Width = 190, Depth = 190;
    private const uint Seed = 11;

    private readonly Queue<(float At, Command Command)> _orders;

    public OpeningBattle()
    {
        Simulation = new Simulation(CreateMap(), Seed) { AllowsTrials = true };
        const float north = -MathF.PI / 2;
        Gunners = Simulation.AddSquad(0, SquadType.MachineGun, new Vector2(74, 121.5f), north).Id;
        Riflemen = Simulation.AddSquad(0, SquadType.Rifle, new Vector2(88, 112), north).Id;
        Simulation.AddSquad(1, SquadType.Rifle, new Vector2(88, 69), -north);
        _orders = new([
            (0, new ConductCommand([Gunners, Riflemen], Freedom: Freedom.Tight, FireRule: FireRule.Hold)),
            (FireAt, new ConductCommand([Gunners, Riflemen], Freedom: Freedom.Tight, FireRule: FireRule.Free)),
            (FireAt, new ActCommand([Gunners], Deed.Suppress, new Vector2(88, 69))),
            (BoundAt, new MoveCommand([Riflemen], new Order(new Vector2(86, 84), north, Formation.Line, Approach.Fast, Freedom.Tight))),
            (ShellAt, new TrialShellCommand(ShelledHouse)),
            (ShellAt + 0.7f, new TrialShellCommand(ShelledHouse + new Vector2(-2, 2))),
            (ShellAt + 0.8f, new TrialShellCommand(ShelledHouse + new Vector2(3, -1))),
            (LastShellAt, new TrialShellCommand(LastShell)),
        ]);
    }

    public Simulation Simulation { get; }

    /// <summary>The squad behind the wall and the one that crosses the field.</summary>
    public int Gunners { get; }
    public int Riflemen { get; }

    /// <summary>The middle of the house that falls in.</summary>
    public static Vector2 ShelledHouse { get; } = new(111, 66);

    /// <summary>Between the house and the camera. Its earth ends the film.</summary>
    private static Vector2 LastShell { get; } = new(97, 80);

    int IBot.Player => 0;

    IEnumerable<Command> IBot.Think(Snapshot snapshot)
    {
        while (_orders.TryPeek(out var order) && snapshot.Tick >= order.At * Simulation.TicksPerSecond)
            yield return _orders.Dequeue().Command;
    }

    private static GameMap CreateMap()
    {
        var map = new GameMap(Width, Depth) { Conditions = new Conditions(Daylight.Dusk) };
        for (var z = 0; z <= Depth; z++)
            for (var x = 0; x <= Width; x++)
                map.SetVertexHeight(x, z, HeightOf(x, z));

        map.Fill(97, 0, 5, Depth, Terrain.Road);
        map.Fill(56, 90, 36, 26, Terrain.Field);
        House(map, 82, 56, 10, 8, 6, 0, 1);
        House(map, 106, 62, 10, 8, 6, -1, 0);
        House(map, 105, 42, 8, 10, 4.5f, -1, 0);
        House(map, 84, 38, 9, 7, 4.5f, 1, 0);
        House(map, 64, 54, 9, 7, 4.5f, 0, 1);
        House(map, 112, 84, 8, 10, 4.5f, -1, 0);

        Row(map, 60, 119, 34, alongX: true, Terrain.LowWall);
        Row(map, 72, 81, 24, alongX: true, Terrain.LowWall);
        Row(map, 104, 92, 24, alongX: false, Terrain.Hedge);
        for (var i = 0; i < 12; i++) Tree(map, 50 + i * 7 % 4, 56 + i * 5);
        for (var i = 0; i < 9; i++) Tree(map, 122 + i * 5 % 4, 60 + i * 6);
        House(map, 146, 96, 11, 8, 6, -1, 0);
        for (var i = 0; i < 26; i++) Tree(map, 134 + i * 17 % 48, 84 + i * 29 % 46);
        // A wood on the ridge hides where the land ends.
        for (var x = 4; x < Width - 4; x += 4)
            for (var z = 6; z < 24; z += 5) Tree(map, x + z * 3 % 4, z + x * 5 % 3);
        return map;
    }

    /// <summary>Gently rolling, with a ridge behind the village.</summary>
    private static float HeightOf(int x, int z)
    {
        var up = Math.Clamp((44 - z) / 36f, 0, 1);
        return 1.1f * MathF.Sin(x * 0.045f + 0.8f) * MathF.Cos(z * 0.036f) + 9 * up * up * (3 - 2 * up);
    }

    private static void House(GameMap map, int x, int z, int width, int depth, float height, int frontX, int frontZ)
    {
        var level = map.SurfaceAt(new Vector2(x + width / 2f, z + depth / 2f));
        for (var cz = z; cz <= z + depth; cz++)
            for (var cx = x; cx <= x + width; cx++)
                map.SetVertexHeight(cx, cz, level);
        map.AddBuilding(Houses.Plan(x, z, width, depth, height, frontX, frontZ));
    }

    private static void Row(GameMap map, int x, int z, int length, bool alongX, Terrain terrain)
    {
        for (var i = 0; i < length; i++)
            if (i % 16 is not (14 or 15)) map.Set(alongX ? x + i : x, alongX ? z : z + i, terrain);
    }

    private static void Tree(GameMap map, int x, int z)
    {
        if (map[x, z] is Terrain.Grass) map.Set(x, z, Terrain.Tree);
    }
}
