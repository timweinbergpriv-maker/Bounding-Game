using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// The hulls of the vehicles as solid bodies. They stop at houses, water, tank traps and at each other and scrape
/// along them, and push down what is weaker: trees, garden walls, hedges and sandbags.
/// </summary>
internal sealed class Hulls(World world)
{
    /// <summary>The way finder leaves so much room to each side of the middle, a wider hull scrapes a little.</summary>
    private const float WidestHalf = 1.48f;
    private const float Skin = 0.02f;

    /// <summary>A hull is moved in steps no longer than this, so that it never jumps into a wall.</summary>
    private const float StepMetres = 0.2f;

    /// <summary>Further than this out of the way it wanted to go the walls do not push it at once.</summary>
    private const float MostAside = 0.35f;

    /// <summary>A vehicle that stands in the way is pushed along this fast.</summary>
    private const float ShovedMetres = 0.06f;

    private const float TurnedAngle = 0.02f;

    /// <summary>With so much room around its middle a vehicle can turn on the spot.</summary>
    private const float TurningMetres = 4.1f;

    [NotSaved] private Truck? _struckLorry;

    /// <summary>While a lorry pushes, it touches what it pushes.</summary>
    [NotSaved] private bool _isPushed;

    private static Vector2 HalfOf(Vehicle vehicle) =>
        new(vehicle.Values.Length / 2 - Skin, MathF.Min(vehicle.Values.Width / 2 - Skin, WidestHalf));

    /// <summary>A hull at a place: its middle, half its size and the direction of its front.</summary>
    public readonly record struct Hull(Vector2 Middle, Vector2 Half, Vector2 Ahead)
    {
        public Vector2 Side => new(-Ahead.Y, Ahead.X);

        public bool Touches(Hull other) => WayOut(other.Middle, other.Half, other.Ahead) != Vector2.Zero;

        /// <summary>The shortest way out of the other rectangle, or zero when they do not touch.</summary>
        public Vector2 WayOut(Vector2 middle, Vector2 half, Vector2 ahead)
        {
            Vector2 side = Side, otherSide = new(-ahead.Y, ahead.X), offset = Middle - middle;
            var least = float.MaxValue;
            var way = Vector2.Zero;
            for (var i = 0; i < 4; i++)
            {
                var axis = i switch { 0 => Ahead, 1 => side, 2 => ahead, _ => otherSide };
                var reach = Half.X * MathF.Abs(Vector2.Dot(Ahead, axis)) + Half.Y * MathF.Abs(Vector2.Dot(side, axis))
                    + half.X * MathF.Abs(Vector2.Dot(ahead, axis)) + half.Y * MathF.Abs(Vector2.Dot(otherSide, axis));
                var along = Vector2.Dot(offset, axis);
                var depth = reach - MathF.Abs(along);
                if (depth <= 0) return Vector2.Zero;
                if (depth < least) (least, way) = (depth, axis * (along < 0 ? -depth : depth));
            }
            return way;
        }
    }

    public static Hull HullOf(Vehicle vehicle) => HullOf(vehicle, vehicle.Position, vehicle.Facing);

    private static Hull HullOf(Vehicle vehicle, Vector2 place, float facing) => new(place, HalfOf(vehicle), Formations.Direction(facing));

    /// <summary>True when nothing solid and no other vehicle is where the hull would be.</summary>
    public bool Fits(Vehicle vehicle, Vector2 place, float facing) => DeepestOverlap(vehicle, HullOf(vehicle, place, facing), out _) == Vector2.Zero;

    /// <summary>True when the hull touches no wall on the straight line between the places. Other vehicles do not count, they may be gone by then.</summary>
    public bool CanPass(Vehicle vehicle, Vector2 from, Vector2 to)
    {
        var way = to - from;
        var steps = (int)MathF.Ceiling(way.Length());
        for (var i = 0; i <= steps; i++)
            if (DeepestOverlap(null, HullOf(vehicle, from + way * i / Math.Max(1, steps), Formations.Facing(way)), out _) != Vector2.Zero) return false;
        return true;
    }

    /// <summary>How many metres it could drive straight on, or backwards with -1, up to a few.</summary>
    public float RoomTowards(Vehicle vehicle, int way)
    {
        const float most = 6;
        for (var metres = 0.5f; metres <= most; metres += 0.5f)
            if (!Fits(vehicle, vehicle.Position + Formations.Direction(vehicle.Facing) * way * metres, vehicle.Facing)) return metres - 0.5f;
        return most;
    }

    /// <summary>True when it can turn on the spot without touching a wall.</summary>
    public bool HasRoomToTurn(Vehicle vehicle)
    {
        var place = vehicle.Position;
        for (var z = (int)MathF.Floor(place.Y - TurningMetres); z <= place.Y + TurningMetres; z++)
            for (var x = (int)MathF.Floor(place.X - TurningMetres); x <= place.X + TurningMetres; x++)
                if (world.Map.StopsVehicles(x, z) && Vector2.Distance(Vector2.Clamp(place, new(x, z), new(x + 1, z + 1)), place) < TurningMetres) return false;
        return true;
    }

    /// <summary>
    /// Moves and turns the vehicle as far as there is room. Where it would strike something it is
    /// pushed off along the wall, and when that does not help either it does only one of both. Returns the vehicle
    /// it drove against, if any.
    /// </summary>
    public Vehicle? Move(Vehicle vehicle, Vector2 step, float turn)
    {
        Vehicle? touched = null;
        // Something was built right around it, or it was set down there: it may drive out, but not further in.
        if (!Fits(vehicle, vehicle.Position, vehicle.Facing)) Free(vehicle);
        var parts = Math.Max(1, (int)MathF.Ceiling((step.Length() + MathF.Abs(turn) * vehicle.Values.Length / 2) / StepMetres));
        (step, turn) = (step / parts, turn / parts);
        for (var i = 0; i < parts; i++)
        {
            Vehicle? struck = null;
            _struckLorry = null;
            if (!Take(vehicle, step, turn, ref struck) && !Take(vehicle, Vector2.Zero, turn, ref struck) && !Take(vehicle, step, 0, ref struck))
            {
                Dodge(vehicle, step, turn);
                i = parts;
            }
            touched = struck ?? touched;
            if (struck is not null) Shove(struck, Formations.Direction(vehicle.Facing) * (Vector2.Dot(step, Formations.Direction(vehicle.Facing)) < 0 ? -1 : 1));
            // What is left of a lorry is light enough to be pushed out of the way.
            if (_struckLorry is { IsWreck: true } wreck) wreck.Position += Vector2.Normalize(wreck.Position - vehicle.Position + new Vector2(0.01f, 0)) * ShovedMetres;
        }
        if (step != Vector2.Zero || turn != 0) Flatten(vehicle);
        return touched;
    }

    private bool Take(Vehicle vehicle, Vector2 step, float turn, ref Vehicle? struck)
    {
        if (step == Vector2.Zero && turn == 0) return false;
        var wanted = vehicle.Position + step;
        var facing = vehicle.Facing + turn;
        var hull = HullOf(vehicle, wanted, facing);
        for (var i = 0; i < 5; i++)
        {
            var out_ = DeepestOverlap(vehicle, hull, out var other);
            if (other is not null) struck = other;
            if (out_ == Vector2.Zero)
            {
                if (Vector2.Distance(hull.Middle, wanted) > MostAside || !world.Map.Contains((int)MathF.Floor(hull.Middle.X), (int)MathF.Floor(hull.Middle.Y))) return false;
                (vehicle.Position, vehicle.Facing) = (hull.Middle, MathF.IEEERemainder(facing, MathF.Tau));
                return true;
            }
            hull = hull with { Middle = hull.Middle + out_ * 1.02f };
        }
        return false;
    }

    /// <summary>Caught with the edge of its hull at a corner, it works its way past it.</summary>
    private void Dodge(Vehicle vehicle, Vector2 step, float turn)
    {
        const float sideways = 0.05f;
        var hull = HullOf(vehicle, vehicle.Position + step, vehicle.Facing + turn);
        if (step == Vector2.Zero || DeepestOverlap(null, hull, out _, out var caught) == Vector2.Zero) return;
        Vehicle? struck = null;
        Take(vehicle, hull.Side * (Vector2.Dot(caught - hull.Middle, hull.Side) > 0 ? -sideways : sideways), 0, ref struck);
    }

    /// <summary>Slowly out of whatever it stands in.</summary>
    private void Free(Vehicle vehicle)
    {
        const float most = 0.1f;
        var hull = HullOf(vehicle);
        // Out of the wall first. What drives against it never pushes it into one.
        var wall = DeepestOverlap(null, hull, out _);
        var way = wall != Vector2.Zero ? wall : DeepestOverlap(vehicle, hull, out _);
        way = way.Length() > most ? way / way.Length() * most : way * 1.02f;
        if (wall == Vector2.Zero && DeepestOverlap(null, hull with { Middle = hull.Middle + way }, out _) != Vector2.Zero) return;
        vehicle.Position += way;
    }

    /// <summary>A wreck or a vehicle that stands is pushed on by one that drives against it, if there is room behind.</summary>
    private void Shove(Vehicle other, Vector2 way)
    {
        if (!other.IsWreck && MathF.Abs(other.Speed) > 0.5f) return;
        Vehicle? next = null;
        if (Take(other, way * ShovedMetres, 0, ref next)) Flatten(other);
    }

    /// <param name="vehicle">Whose hull it is, or null to leave out the other vehicles.</param>
    private Vector2 DeepestOverlap(Vehicle? vehicle, Hull hull, out Vehicle? struck) => DeepestOverlap(vehicle, hull, out struck, out _);

    private Vector2 DeepestOverlap(Vehicle? vehicle, Hull hull, out Vehicle? struck, out Vector2 cell)
    {
        (struck, cell) = (null, default);
        var deepest = Vector2.Zero;
        var most = 0f;
        var reach = new Vector2(
            hull.Half.X * MathF.Abs(hull.Ahead.X) + hull.Half.Y * MathF.Abs(hull.Ahead.Y),
            hull.Half.X * MathF.Abs(hull.Ahead.Y) + hull.Half.Y * MathF.Abs(hull.Ahead.X));
        Vector2 from = hull.Middle - reach, to = hull.Middle + reach;
        for (var z = (int)MathF.Floor(from.Y); z <= to.Y; z++)
        {
            for (var x = (int)MathF.Floor(from.X); x <= to.X; x++)
            {
                if (!world.Map.StopsVehicles(x, z)) continue;
                var way = hull.WayOut(new Vector2(x + 0.5f, z + 0.5f), new Vector2(0.5f), Vector2.UnitX);
                if (way.LengthSquared() > most) (deepest, most, cell) = (way, way.LengthSquared(), new Vector2(x + 0.5f, z + 0.5f));
            }
        }
        if (vehicle is null) return deepest;
        foreach (var other in world.Vehicles.All)
        {
            if (other == vehicle || Vector2.DistanceSquared(other.Position, hull.Middle) > 81) continue;
            var way = hull.WayOut(other.Position, HalfOf(other), Formations.Direction(other.Facing));
            if (way == Vector2.Zero) continue;
            struck = other;
            if (way.LengthSquared() > most) (deepest, most) = (way, way.LengthSquared());
        }
        foreach (var lorry in _isPushed ? [] : world.Operation?.Trucks ?? [])
        {
            if (Vector2.DistanceSquared(lorry.Position, hull.Middle) > 81) continue;
            var way = hull.WayOut(lorry.Position, Lorries.Half, Formations.Direction(lorry.Facing));
            if (way == Vector2.Zero) continue;
            _struckLorry = lorry;
            if (way.LengthSquared() > most) (deepest, most) = (way, way.LengthSquared());
        }
        return deepest;
    }

    /// <summary>A lorry pushes a wreck off its road, to a side where there is room.</summary>
    public void PushAside(Vehicle wreck, Vector2 road, float facing)
    {
        const float enough = 6, beside = 3;
        _isPushed = true;
        var right = Formations.Right(facing);
        Vehicle? next = null;
        // To the side it lies on already, or lorries from both ends would push it to and fro.
        var side = Vector2.Dot(wreck.Position - road, right) >= 0 ? right : -right;
        if (Room(side) < beside && Room(-side) > Room(side)) side = -side;
        var ahead = Formations.Direction(facing);
        // Between houses it goes along the street until there is room beside it.
        var way = Room(side) >= beside || Room(side) >= Room(ahead) ? side : ahead;
        // Wedged between two walls it has to be turned first.
        if (Room(way) == 0) Take(wreck, Vector2.Zero, MathF.IEEERemainder(facing - wreck.Facing, MathF.PI) < 0 ? -TurnedAngle : TurnedAngle, ref next);
        else Take(wreck, way * ShovedMetres, 0, ref next);
        Flatten(wreck);
        _isPushed = false;

        float Room(Vector2 way)
        {
            var metres = 0f;
            while (metres < enough && Fits(wreck, wreck.Position + way * (metres + 0.5f), wreck.Facing)) metres += 0.5f;
            return metres;
        }
    }

    /// <summary>Whatever gives way under the hull is pushed down. That costs it some of its speed.</summary>
    private void Flatten(Vehicle vehicle)
    {
        var hull = HullOf(vehicle, vehicle.Position, vehicle.Facing);
        var reach = hull.Half.Length();
        for (var z = (int)MathF.Floor(hull.Middle.Y - reach); z <= hull.Middle.Y + reach; z++)
        {
            for (var x = (int)MathF.Floor(hull.Middle.X - reach); x <= hull.Middle.X + reach; x++)
            {
                if (!world.Map.Contains(x, z) || world.Map[x, z] is not (Terrain.Tree or Terrain.LowWall or Terrain.Hedge or Terrain.Sandbags)) continue;
                // A trunk is thinner than its cell.
                var half = world.Map[x, z] == Terrain.Tree ? 0.25f : 0.4f;
                if (hull.WayOut(new Vector2(x + 0.5f, z + 0.5f), new Vector2(half), Vector2.UnitX) == Vector2.Zero) continue;
                if (world.Destruction.Crush(x, z) is { } struck) vehicle.Speed *= struck == Terrain.Tree ? 0.4f : 0.8f;
            }
        }
    }
}
