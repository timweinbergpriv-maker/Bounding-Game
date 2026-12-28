using System.Numerics;

namespace Bounding.Sim;

/// <summary>The two armies of a match and where they start: in the west and in the east.</summary>
public static class Armies
{
    private const float SquadSpacing = 12;

    private static readonly SquadType[] Roster =
    [
        SquadType.Rifle, SquadType.MachineGun, SquadType.Engineer, SquadType.Medic,
        SquadType.Rifle, SquadType.MachineGun, SquadType.Engineer, SquadType.Medic,
        SquadType.Rifle, SquadType.MachineGun, SquadType.Engineer,
    ];

    /// <summary>The middle of the front rank. On large maps the armies have already marched a little.</summary>
    public static Vector2 Start(GameMap map, int player)
    {
        var west = new Vector2(MathF.Max(20, map.Width * 0.08f), map.Depth / 2f);
        return player == 0 ? west : new Vector2(map.Width, map.Depth) - west;
    }

    public static void Deploy(Simulation simulation)
    {
        for (var i = 0; i < Roster.Length; i++)
        {
            var place = new Vector2(i % 2 == 0 ? 0 : -9, (i - Roster.Length / 2) * SquadSpacing);
            simulation.AddSquad(0, Roster[i], Start(simulation.Map, 0) + place, 0);
            simulation.AddSquad(1, Roster[i], Start(simulation.Map, 1) - place, MathF.PI);
        }
    }
}
