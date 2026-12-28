using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// Takes the top off a house for as long as someone the player can see is inside, so that the
/// fight for its rooms can be watched.
/// </summary>
public partial class OpenHouses(IGameSession session, BattlefieldView field) : Node
{
    public override void _Process(double delta)
    {
        var soldiers = session.Current.Soldiers;
        foreach (var house in field.Houses)
        {
            if (house is not { Layout: not null, Model: { } model }) continue;
            var isUsed = false;
            foreach (var soldier in soldiers)
            {
                if (!house.Building.Contains(soldier.Position)) continue;
                isUsed = true;
                break;
            }
            if (model.IsOpen != isUsed) model.IsOpen = isUsed;
        }
    }
}
