using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// A whole position on one order: a trench to fight from and, behind its middle, a covered way
/// under a roof where the men sit out shell fire. Next to an outpost it goes in front of the
/// outpost, so that whoever holds the store has a place to hold it from.
/// </summary>
internal sealed partial class Tactics
{
    /// <summary>A click this close to the middle of an outpost names no side of it.</summary>
    private const float NamesNoSide = 4;

    /// <summary>How far the covered way ends short of the outpost it leads to.</summary>
    private const float ShortOfTheStore = 2;

    /// <summary>This share of a position must fit on a side of an outpost, else another side is taken.</summary>
    private const float RoomForAPosition = 0.7f;

    /// <summary>The roofs that follow once the trench in front of them is dug, or none.</summary>
    private List<int>? _roofsNext;

    /// <summary>The trench of a position. The builders spread along it when all is done.</summary>
    private List<int>? _frontTrench;

    /// <summary>Has engineers dig a trench across the way the enemy comes and roof a way that leads back from its middle.</summary>
    public void Entrench(Vector2 place)
    {
        if (!squad.Fit.Any(IsAble)) return;
        var rules = Balance.Default.Works;
        var roofed = (int)rules.Engineering[WorkKind.Dugout].Line + 1;
        var outpost = world.Operation?.Structures
            .Where(structure => structure.Kind == StructureKind.Outpost && structure.Player == squad.Player && Vector2.Distance(structure.Centre, place) <= rules.PositionAtOutpost)
            .MinBy(structure => Vector2.DistanceSquared(structure.Centre, place));
        List<int> front, roofs;
        Vector2 ahead, middle;
        if (outpost is not null)
        {
            // The side of the outpost that was clicked, else the one that looks away from the base.
            var side = place - outpost.Centre;
            if (side.Length() < NamesNoSide && world.Operation!.Sides[squad.Player] is { HasBase: true } own) side = outpost.Centre - own.Base.Centre;
            var wanted = Straight(side);
            var sideways = new Vector2(-wanted.Y, wanted.X);
            // An outpost stands at a road, and often the road or a house takes that side. Then the side with the most room,
            // the back last. A side counts only if the roofed way fits whole: a road between trench and store cuts it off.
            var sides = new[] { wanted, sideways, -sideways, -wanted }.Select(way => (Way: way, Cells: LayOut(Before(outpost, way, roofed), way, roofed))).ToList();
            var enough = (rules.PositionFront + 1 + roofed) * RoomForAPosition;
            var pick = new[] { 0 }.Concat(new[] { 1, 2 }.OrderByDescending(i => sides[i].Cells.Room)).Append(3)
                .Where(i => sides[i].Cells.Roofs.Count == roofed && sides[i].Cells.Room >= enough).DefaultIfEmpty(-1).First();
            var best = pick >= 0 ? sides[pick] : sides.MaxBy(entry => entry.Cells.Room);
            (ahead, middle, front, roofs) = (best.Way, Before(outpost, best.Way, roofed), best.Cells.Front, best.Cells.Roofs);
        }
        else
        {
            // As with every work: towards the enemy if one is known, else away from where the squad comes.
            var away = place - squad.Centre;
            ahead = Straight(Nearest(Certain(squad.Leader))?.Position - place
                ?? (away.Length() > ComesFromAfar ? away : Formations.Direction(squad.Leader?.Facing ?? squad.OrderFacing)));
            middle = place;
            (front, roofs, _) = LayOut(middle, ahead, roofed);
        }

        if (front.Count == 0 && roofs.Count == 0)
        {
            squad.Reasons.Refuse("Hier lässt sich nichts bauen");
            if (squad.Leader is { } leader) world.Say(leader, "Hier lässt sich nichts bauen!");
            return;
        }

        Set(front.Count > 0 ? front : roofs, front.Count > 0 ? WorkKind.Trench : WorkKind.Dugout, clears: false, middle, Formations.Facing(ahead));
        if (front.Count > 0) (_frontTrench, _roofsNext) = (front, roofs.Count > 0 ? roofs : null);
        if (squad.Leader is { } speaker) world.Say(speaker, front.Count > 0 ? "Eingraben!" : "Unterstand bauen!");
    }

    /// <summary>The middle of the trench in front of that side of the outpost: so far out that the roofed way ends short of the store.</summary>
    private static Vector2 Before(Structure outpost, Vector2 ahead, int roofed) =>
        outpost.Centre + ahead * ((ahead.X != 0 ? outpost.Width : outpost.Depth) / 2f + ShortOfTheStore + roofed);

    /// <summary>The cells of a position that looks that way, as far as the ground takes them.</summary>
    private (List<int> Front, List<int> Roofs, int Room) LayOut(Vector2 middle, Vector2 ahead, int roofed)
    {
        var across = new Vector2(-ahead.Y, ahead.X);
        var half = Balance.Default.Works.PositionFront / 2;
        List<int> front = [], roofs = [];
        for (var i = -half; i <= half; i++) Take(front, middle + across * i, WorkKind.Trench);
        for (var i = 1; i <= roofed; i++) Take(roofs, middle - ahead * i, WorkKind.Dugout);
        return (front, roofs, front.Count + roofs.Count);
    }

    private void Take(List<int> cells, Vector2 place, WorkKind kind)
    {
        var cell = world.Map.CellOf(place);
        if (!cells.Contains(cell) && world.Works.IsOpen(cell, kind) && world.Map.HouseAt(place) is null) cells.Add(cell);
    }

    /// <summary>The logs of a roof lie side by side, so a position looks north, east, south or west.</summary>
    private static Vector2 Straight(Vector2 way) =>
        MathF.Abs(way.X) >= MathF.Abs(way.Y) ? new Vector2(way.X < 0 ? -1 : 1, 0) : new Vector2(0, way.Y < 0 ? -1 : 1);
}
