using System.Collections.Generic;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// Takes the top off a house for as long as someone the player can see is inside, so that the
/// fight for its rooms can be watched: down to the floor on which he is.
/// </summary>
public partial class OpenHouses(IGameSession session, BattlefieldView field) : Node
{
    /// <summary>A house stays open for a moment, or its roof would flicker when a man steps through the door and back.</summary>
    private const double StaysOpen = 1.5;

    /// <summary>Keeps every house open, to look at the rooms.</summary>
    public bool OpensAll { get; set; }

    /// <summary>On the way up a man counts for the upper floor from here.</summary>
    private const float Upstairs = Building.StoreyHeight / 2;

    /// <summary>For how long nobody has been seen on each floor of a house.</summary>
    private readonly Dictionary<(int House, HouseFloors Floor), double> _emptyFor = [];

    public override void _Process(double delta)
    {
        var soldiers = session.Current.Soldiers;
        foreach (var house in field.Houses)
        {
            if (house is not { Layout: not null, Model: { } model }) continue;
            var used = OpensAll ? HouseFloors.Ground : HouseFloors.None;
            foreach (var soldier in soldiers)
                if (house.Building.Contains(soldier.Position)) used |= soldier.Lift > Upstairs ? HouseFloors.Upper : HouseFloors.Ground;
            var open = HouseFloors.None;
            foreach (var floor in Floors)
            {
                var emptyFor = _emptyFor[(house.Number, floor)] = used.HasFlag(floor) ? 0 : _emptyFor.GetValueOrDefault((house.Number, floor), StaysOpen) + delta;
                if (emptyFor < StaysOpen) open |= floor;
            }
            if (model.Open != open) model.Open = open;
        }
    }

    private static readonly HouseFloors[] Floors = [HouseFloors.Ground, HouseFloors.Upper];
}
