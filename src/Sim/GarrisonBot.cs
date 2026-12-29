using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// A simple opponent until there is a real one: occupies the capture points at the start and
/// then sends one squad after the other to a different one.
/// </summary>
public sealed class GarrisonBot(int player, GameMap map) : IBot
{
    private const int TicksBetweenOrders = 40 * Simulation.TicksPerSecond;
    private const float Spread = 22;

    private int _orders;

    public int Player => player;

    public bool IsDue(int tick) => tick % TicksBetweenOrders == 0;

    public IEnumerable<Command> Think(Snapshot snapshot)
    {
        var squads = snapshot.Squads.Where(squad => squad.Player == player).ToArray();
        if (snapshot.Tick == 0)
        {
            foreach (var squad in squads) yield return Occupy(squad.Id);
        }
        else if (snapshot.Tick % TicksBetweenOrders == 0)
        {
            yield return Occupy(squads[_orders % squads.Length].Id);
        }
    }

    private MoveCommand Occupy(int squadId)
    {
        var point = map.CapturePoints[_orders % map.CapturePoints.Count];
        var home = new Vector2(player == 0 ? 0 : map.Width, map.Depth / 2f);
        var towardsHome = Vector2.Normalize(home - point);
        // Stand on the own side of the point, side by side with whoever is there already.
        var place = point + towardsHome * 12
            + new Vector2(-towardsHome.Y, towardsHome.X) * ((_orders * 5 % 7 / 3f - 1) * Spread);
        _orders++;
        return new MoveCommand([squadId], new Order(place, Formations.Facing(-towardsHome), Formation.Line));
    }
}
