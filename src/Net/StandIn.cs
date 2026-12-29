using Bounding.Sim;

namespace Bounding.Net;

/// <summary>
/// A computer player that only thinks while it is needed: for a side with places for people, as long
/// as nobody has taken one. What it has ordered stays in force when someone takes over.
/// </summary>
/// <param name="isNeeded">Asked on the thread that works out the steps.</param>
internal sealed class StandIn(IBot bot, Func<bool> isNeeded) : IBot
{
    public int Player => bot.Player;

    public bool IsDue(int tick) => isNeeded() && bot.IsDue(tick);

    public IEnumerable<Command> Think(Snapshot snapshot) => bot.Think(snapshot);
}
