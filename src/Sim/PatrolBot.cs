using System.Numerics;

namespace Bounding.Sim;

/// <summary>Stand-in opponent: walks its squads between places in its own half.</summary>
public sealed class PatrolBot(int player, GameMap map) : IBot
{
    private const int TicksBetweenOrders = 6 * Simulation.TicksPerSecond;

    private int _orders;

    public int Player => player;

    public IEnumerable<Command> Think(Snapshot snapshot)
    {
        if (snapshot.Tick % TicksBetweenOrders != 0) yield break;
        var squads = snapshot.Squads.Where(squad => squad.Player == player).ToArray();
        if (squads.Length == 0) yield break;

        var squad = squads[_orders % squads.Length];
        var side = player == 0 ? 0.25f : 0.75f;
        var x = map.Width * side + _orders * 37 % 41 - 20;
        var z = 20 + _orders * 53 % (map.Depth - 40);
        _orders++;
        yield return new MoveCommand([squad.Id], new Order(new Vector2(x, z), Formation: Formation.Column));
    }
}
