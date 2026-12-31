using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

/// <summary>
/// How far one squad can fire: the ranges of its weapons around the eye, the edge of what lies open
/// to it if it is the only one, and what is between it and the mouse.
/// </summary>
public sealed record ReachSketch(SimVector Eye, float[] Ranges, SimVector[] Field, SimVector? Aim, FireLine Line, PlanNote[] Notes);

/// <summary>Works out what the selected squads can fire at, from where they are or from where the mouse is.</summary>
public sealed class ReachPlans(IGameSession session, ArmyView army, BattleViews views)
{
    private const int Rays = 120;

    /// <summary>More of them would only cover the land with lines.</summary>
    private const int MostSquads = 3;

    /// <summary>The field is worked out again only when a squad has come so far.</summary>
    private const float SameEye = 1.5f;
    private const ulong FieldLastsMs = 1000;

    private readonly SquadNames _callSigns = new(session);
    private readonly Dictionary<int, (SimVector Eye, ulong At, SimVector[] Ends)> _fields = [];

    public List<ReachSketch> Sketch()
    {
        var mouse = views.GetViewport().GetMousePosition();
        var target = views.GroundAt(mouse)?.ToSim();
        if (army.Selected.Count == 0)
            return target is { } free ? [new ReachSketch(free, [], [], null, FireLine.Free, [new PlanNote(free, Words.Of("Wähl zuerst einen Trupp aus"))])] : [];

        var isFromMouse = Input.IsKeyPressed(Key.Shift);
        var men = session.Current.Soldiers.Where(man => army.Selected.Contains(man.SquadId) && man.IsFit && !army.IsPassenger(man))
            .ToLookup(man => man.SquadId);
        var sketches = new List<ReachSketch>();
        foreach (var squad in men.Take(isFromMouse ? 1 : MostSquads))
        {
            var arms = FieldOfFire.ArmsOf(squad);
            var centre = squad.Aggregate(SimVector.Zero, (sum, man) => sum + man.Position) / squad.Count();
            if (isFromMouse && target is null) continue;
            // The man nearest to the middle looks for all: the middle itself may lie in a wall.
            var eye = isFromMouse ? target!.Value : squad.MinBy(man => SimVector.DistanceSquared(man.Position, centre)).Position;
            float[] heights = session.Current.Vehicles.Where(vehicle => vehicle.SquadId == squad.Key).Select(vehicle => Balance.Default.Vehicles[vehicle.Type].Height).ToArray() is { Length: > 0 } high
                ? high : Balance.Default.Postures.EyeHeights;

            var direct = arms.Where(arm => !arm.IsSteep).Select(arm => arm.Range).DefaultIfEmpty(0).Max();
            // The edges of several fields together would be a tangle.
            var field = men.Count > 1 && !isFromMouse ? [] : FieldAt(isFromMouse ? -1 : squad.Key, eye, heights, direct);
            var ranges = arms.SelectMany(arm => new[] { arm.Range, arm.IsSteep ? arm.Shortest : 0 }).Where(range => range > 0).Distinct().ToArray();
            if (isFromMouse || target is not { } aim)
            {
                sketches.Add(new ReachSketch(eye, ranges, field, null, FireLine.Free, isFromMouse ? [new PlanNote(eye, Words.Of($"Schussfeld von hier für {_callSigns[squad.Key]}"))] : []));
                continue;
            }

            SimVector[] places = [.. squad.Select(man => man.Position)];
            var lines = arms.Select(arm => (Arm: arm, Line: FieldOfFire.Check(session.Map, arm, places, heights, aim))).ToList();
            // One squad tells about each of its weapons, several about the best one each.
            var told = men.Count == 1 ? lines : [lines.MinBy(line => line.Line)];
            var metres = Mathf.RoundToInt(SimVector.Distance(eye, aim));
            sketches.Add(new ReachSketch(eye, ranges, field, aim, lines.Min(line => line.Line),
                [.. told.Select(line => new PlanNote(aim, men.Count == 1
                    ? Words.Of($"{NameOf(line.Arm)}, {metres} m: {NameOf(line.Line)}")
                    : Words.Of($"{_callSigns[squad.Key]}, {NameOf(line.Arm)}, {metres} m: {NameOf(line.Line)}")))]));
        }
        return sketches;
    }

    private SimVector[] FieldAt(int key, SimVector eye, float[] heights, float range)
    {
        var now = Time.GetTicksMsec();
        if (_fields.TryGetValue(key, out var last) && SimVector.Distance(last.Eye, eye) < SameEye && now - last.At < FieldLastsMs) return last.Ends;
        var ends = FieldOfFire.Outline(session.Map, eye, [heights[^1]], range, Rays);
        _fields[key] = (eye, now, ends);
        return ends;
    }

    private static string NameOf(Arm arm) => arm.Gear switch
    {
        GearType.Mortar => "Mörser",
        GearType.Launcher => "Rakete",
        GearType.Cannon => "Kanone",
        GearType.Autocannon => "Maschinenkanone",
        GearType.AirGun => "Flugabwehrkanone",
        _ => arm.Weapon switch
        {
            WeaponType.MachineGun => "Maschinengewehr",
            WeaponType.Marksman => "Zielfernrohrgewehr",
            _ => "Gewehre",
        },
    };

    private static string NameOf(FireLine line) => line switch
    {
        FireLine.Free => "freies Schussfeld",
        FireLine.Hidden => "Ziel verdeckt, nur Niederhalten möglich",
        FireLine.Blocked => "kein Schussfeld",
        FireLine.TooNear => "zu nah",
        _ => "zu weit",
    };
}
