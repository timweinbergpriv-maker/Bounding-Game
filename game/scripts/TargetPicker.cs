using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

/// <summary>
/// Finds out what the mouse points at, in the 3D view and on the map: signs count as much as the
/// things themselves. What an order to it means is up to <see cref="TargetOrders"/>.
/// </summary>
public sealed class TargetPicker(IGameSession session, BattleViews views, ArmyView army)
{
    private const float ManPixels = 24;

    /// <summary>On the map single men are not shown, so only the very place counts.</summary>
    private const float ManPixelsOnMap = 14;
    private const float FlagPixels = 14;
    private const float FlagPixelsOnMap = 24;
    private const float VehiclePixels = 30;
    private const float VehicleMetres = 3;

    /// <summary>Where an enemy is only suspected, his area can be large. Most of it is still open to walk into.</summary>
    private const float LeastSuspected = 2;
    private const float MostSuspected = 6;

    public OrderTarget? At(Vector2 screen)
    {
        if (WoundedAt(screen) is { } man) return new OrderTarget(TargetKind.Wounded, man);
        if (EnemyAt(screen) is { } enemy) return new OrderTarget(TargetKind.Enemy, enemy);
        if (VehicleAt(screen) is { } vehicle) return new OrderTarget(TargetKind.Vehicle, vehicle, session.Player);
        if (FlagAt(screen) is { } flag) return flag;
        var ground = views.GroundAt(screen);
        if (views.RayAt(screen) is { } ray && BuildingAt(ray, ground) is { } building) return building;
        return ground is { } place ? TargetOrders.At(session.Map, session.Current, place.ToSim()) : null;
    }

    private SimVector? WoundedAt(Vector2 screen) => Nearest(session.Current.Soldiers
        .Where(man => man.Player == session.Player && HelpFor(man) != Help.None)
        .Select(man => (man.Position, army.PlaceOf(man) + Vector3.Up * 0.3f)), screen);

    /// <summary>What the selected squads could do for this man. Medics among them do it.</summary>
    private Help HelpFor(in SoldierState man) => TargetOrders.HelpFor(man, session.Current,
        session.Current.Squads.Any(squad => squad.Type == SquadType.Medic && army.Selected.Contains(squad.Id)));

    /// <summary>What a right click on the wounded man at this place would do for him.</summary>
    public Help HelpAt(SimVector place) => session.Current.Soldiers.Where(man => man.Player == session.Player && man.Wound is Wound.Severe or Wound.Critical)
        .OrderBy(man => SimVector.Distance(man.Position, place)).Select(man => HelpFor(man)).FirstOrDefault();

    private SimVector? EnemyAt(Vector2 screen)
    {
        if (views.EnemyAt(screen) is { } sign) return sign;
        // The map shows no single men, there the sign stands for all of them.
        if (!views.IsMap && Nearest(session.Current.Soldiers.Where(man => man.Player != session.Player && man.Wound < Wound.Critical)
            .Select(man => (man.Position, army.PlaceOf(man) + Vector3.Up * man.Height * 0.65f)), screen) is { } seen) return seen;
        if (views.GroundAt(screen)?.ToSim() is not { } ground) return null;
        return session.Current.Suspicions
            .Where(suspicion => SimVector.Distance(suspicion.Position, ground) <= Mathf.Clamp(suspicion.Uncertainty, LeastSuspected, MostSuspected))
            .OrderBy(suspicion => SimVector.Distance(suspicion.Position, ground)).Select(suspicion => (SimVector?)suspicion.Position).FirstOrDefault();
    }

    private SimVector? Nearest(IEnumerable<(SimVector Place, Vector3 Body)> men, Vector2 screen) => men
        .Where(man => !views.IsBehind(man.Body))
        .Select(man => (man.Place, Distance: views.ToScreen(man.Body).DistanceTo(screen)))
        .Where(man => man.Distance <= (views.IsMap ? ManPixelsOnMap : ManPixels))
        .OrderBy(man => man.Distance).Select(man => (SimVector?)man.Place).FirstOrDefault();

    /// <summary>An own vehicle with room, when one of the selected squads could get in.</summary>
    private SimVector? VehicleAt(Vector2 screen)
    {
        if (!session.Current.Vehicles.Any(vehicle => TargetOrders.HasRoom(vehicle, session.Player)) || !army.IsAnyOnFoot) return null;
        var pixels = views.IsMap ? FlagPixelsOnMap : VehiclePixels;
        return session.Current.Vehicles.Where(vehicle => TargetOrders.HasRoom(vehicle, session.Player))
            .Select(vehicle => (vehicle.Position, Body: session.Map.ToWorld(vehicle.Position) + Vector3.Up))
            .Where(vehicle => !views.IsBehind(vehicle.Body) && (views.ToScreen(vehicle.Body).DistanceTo(screen) <= pixels
                || (views.GroundAt(screen)?.ToSim() is { } ground && SimVector.Distance(ground, vehicle.Position) <= VehicleMetres)))
            .OrderBy(vehicle => views.ToScreen(vehicle.Body).DistanceTo(screen)).Select(vehicle => (SimVector?)vehicle.Position).FirstOrDefault();
    }

    /// <summary>The whole pole counts, up to the name above it.</summary>
    private OrderTarget? FlagAt(Vector2 screen)
    {
        var flags = session.Current.Operation is { } operation
            ? operation.Sites.Select(site => (site.Position, site.Owner)) : session.Map.CapturePoints.Select(point => (point, -1));
        foreach (var (place, owner) in flags)
        {
            var foot = session.Map.ToWorld(place);
            var top = foot + Vector3.Up * (FlagModel.Height + 1);
            if (views.IsBehind(foot) || views.IsBehind(top)) continue;
            var (low, high) = (views.ToScreen(foot), views.IsMap ? views.ToScreen(foot) + Vector2.Up * 20 : views.ToScreen(top));
            var beside = Geometry2D.GetClosestPointToSegment(screen, low, high).DistanceTo(screen);
            if (beside <= (views.IsMap ? FlagPixelsOnMap : FlagPixels)) return new OrderTarget(TargetKind.Site, place, owner);
        }
        return null;
    }

    /// <summary>The first building that the look through the mouse meets, unless the ground is in front of it.</summary>
    private OrderTarget? BuildingAt((Vector3 From, Vector3 Direction) ray, Vector3? ground)
    {
        var nearest = ground is { } hit ? ray.From.DistanceTo(hit) : float.MaxValue;
        OrderTarget? found = null;
        foreach (var house in session.Map.Buildings)
        {
            if (!house.IsEnterable) continue;
            Meet(house.X, house.Z, house.Width, house.Depth, house.Height,
                new OrderTarget(TargetKind.House, new SimVector(house.X + house.Width / 2f, house.Z + house.Depth / 2f)));
        }
        foreach (var structure in session.Current.Operation?.Structures ?? [])
            Meet(structure.X, structure.Z, structure.Width, structure.Depth, structure.Height, TargetOrders.Of(structure));
        return found;

        void Meet(int x, int z, int width, int depth, float height, OrderTarget? target)
        {
            var corner = new Vector3(x, session.Map.SurfaceAt(new(x + width / 2f, z + depth / 2f)) - 1, z);
            if (Entry(ray, corner, corner + new Vector3(width, height + 1, depth)) is not { } distance || distance >= nearest) return;
            (nearest, found) = (distance, target);
        }
    }

    /// <summary>How far along the ray it enters a box, or null when it misses it.</summary>
    private static float? Entry((Vector3 From, Vector3 Direction) ray, Vector3 low, Vector3 high)
    {
        float enter = 0, leave = float.MaxValue;
        for (var axis = 0; axis < 3; axis++)
        {
            // Along a side of the box the division gives infinities of the right sign.
            var a = (low[axis] - ray.From[axis]) / ray.Direction[axis];
            var b = (high[axis] - ray.From[axis]) / ray.Direction[axis];
            enter = Mathf.Max(enter, Mathf.Min(a, b));
            leave = Mathf.Min(leave, Mathf.Max(a, b));
        }
        return enter <= leave ? enter : null;
    }
}
