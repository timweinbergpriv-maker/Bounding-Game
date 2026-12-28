using System.Collections.Generic;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// Takes the top off a house for as long as someone the player can see is inside, so that the
/// fight for its rooms can be watched.
/// </summary>
public partial class OpenHouses(IGameSession session, BattlefieldView field) : Node
{
    /// <summary>A house stays open for a moment, or its roof would flicker when a man steps through the door and back.</summary>
    private const double StaysOpen = 1.5;

    /// <summary>Keeps every house open, to look at the rooms.</summary>
    public bool OpensAll { get; set; }

    private readonly Dictionary<int, double> _emptyFor = [];

    public override void _Process(double delta)
    {
        var soldiers = session.Current.Soldiers;
        foreach (var house in field.Houses)
        {
            if (house is not { Layout: not null, Model: { } model }) continue;
            var isUsed = OpensAll;
            foreach (var soldier in soldiers)
            {
                if (!house.Building.Contains(soldier.Position)) continue;
                isUsed = true;
                break;
            }
            var emptyFor = _emptyFor[house.Number] = isUsed ? 0 : _emptyFor.GetValueOrDefault(house.Number, StaysOpen) + delta;
            var shouldBeOpen = emptyFor < StaysOpen;
            if (model.IsOpen != shouldBeOpen) model.IsOpen = shouldBeOpen;
        }
    }
}
