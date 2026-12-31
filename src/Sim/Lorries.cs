using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// How the lorries get past what is in their way. They drive on the right of the road, swing out round vehicles, other lorries and
/// men who lie on it, and wait where there is no room. A vehicle of their own side that stands in the way makes room.
/// </summary>
internal sealed class Lorries(World world)
{
    public static readonly Vector2 Half = new(3.4f, 1.2f);

    /// <summary>So far ahead a driver looks, and in steps of this.</summary>
    public const float LookMetres = 16;
    public const float LookStep = 1.5f;

    /// <summary>So far to the right or left, below zero, he may leave the middle of the road. What comes first is tried first.</summary>
    private static readonly float[] Asides = [1.3f, 0, 2.6f, -1.3f, 3.9f, -2.6f, 5.2f, -3.9f, -5.2f];

    /// <summary>Metres to the side for each metre ahead.</summary>
    private const float Slant = 0.45f;
    private const float Braking = 4;
    private const float StopsBefore = 1;

    /// <summary>Behind another lorry he leaves enough room to swing out, should that one turn round.</summary>
    private const float GapMetres = 7;
    private const float PassingHalf = 1.1f;
    private const float ManMetres = 0.6f;
    private const float SlowMetresPerSecond = 1.2f;

    /// <summary>After so long he asks the vehicle in his way for room, and again after as long.</summary>
    private const float AsksAfter = 3;

    /// <summary>Hemmed in for so long he squeezes through somehow, or a side would never get supply again.</summary>
    private const float SqueezesAfter = 30;

    /// <summary>Two lorries head on do so earlier, for on a bridge neither could make room, and so does one that has been driven against.</summary>
    private const float PassesAfter = 5;
    private const float SqueezesFor = 3;

    /// <summary>Decides how fast the lorry drives in this tick and leads it to the side of the road it needs.</summary>
    /// <param name="ahead">The middle of the road in front of it and its direction there, a step apart, beginning where the lorry is.</param>
    public float Steer(Truck truck, List<(Vector2 Place, float Facing)> ahead)
    {
        var speed = Balance.Default.Operation.TruckSpeed;
        if (ahead.Count == 0) return speed;
        var vehicles = world.Vehicles.All.Where(vehicle => IsNear(vehicle.Position)).ToList();
        var lorries = world.Operation!.Trucks.Where(other => other != truck && IsNear(other.Position)).ToList();
        var men = world.Soldiers.Where(man => Vehicles.IsLyingThere(man) && IsNear(man.Position)).ToList();
        var now = Vector2.Dot(truck.Offset, Formations.Right(ahead[0].Facing));
        var own = new Hulls.Hull(truck.Position, Half, Formations.Direction(truck.Facing));
        if (truck.WaitSeconds < 0)
        {
            // Not before it is all the way through.
            if (truck.WaitSeconds < -Simulation.TickSeconds || !vehicles.Exists(vehicle => Hulls.HullOf(vehicle).Touches(own)))
                truck.WaitSeconds = MathF.Min(0, truck.WaitSeconds + Simulation.TickSeconds);
            return speed / 2;
        }

        var (aside, free, blocker, isHeadOn) = Choose(men);
        if (free < LookMetres && men.Count > 0)
        {
            // Better slowly past a man, whom somebody pulls out of the way, than not at all.
            var past = Choose([]);
            if (past.Free > free) ((aside, free, blocker, isHeadOn), speed) = (past, SlowMetresPerSecond);
        }
        if (free < LookMetres) speed = free <= StopsBefore ? 0 : MathF.Min(speed, MathF.Sqrt(2 * Braking * (free - StopsBefore)));

        if (speed > 0) truck.WaitSeconds = 0;
        else
        {
            var before = truck.WaitSeconds;
            truck.WaitSeconds += Simulation.TickSeconds;
            if (blocker is not null && (int)(before / AsksAfter) != (int)(truck.WaitSeconds / AsksAfter)) 
                _ = world.Vehicles.ClearRoad(blocker, truck.Player, world.Operation!.RoadAround(blocker.Position, LookMetres), isForGood: true)
                    || world.Vehicles.ClearRoad(blocker, truck.Player, ahead);
            if (blocker is { IsWreck: true }) world.Hulls.PushAside(blocker, ahead[0].Place, ahead[0].Facing);
            if (truck.WaitSeconds > (isHeadOn || vehicles.Exists(vehicle => Hulls.HullOf(vehicle).Touches(own)) ? PassesAfter : SqueezesAfter)) truck.WaitSeconds = -SqueezesFor;
            return 0;
        }
        var target = Formations.Right(ahead[0].Facing) * aside;
        var most = Slant * speed * Simulation.TickSeconds;
        var way = target - truck.Offset;
        truck.Offset = way.Length() <= most ? target : truck.Offset + way / way.Length() * most;
        return speed;

        bool IsNear(Vector2 place) => Vector2.Distance(place, truck.Position) < LookMetres + 2 * Half.X;

        (float Aside, float Free, Vehicle? Blocker, bool IsHeadOn) Choose(List<Soldier> lying)
        {
            (float Aside, float Free, Vehicle? Blocker, bool IsHeadOn) best = (0, -1, null, false);
            // A way round that ends at a wall or beside a bridge leads nowhere. It only counts when there is no other.
            var isBestOpen = false;
            Vehicle? nearest = null;
            foreach (var aside in Asides)
            {
                var (free, blocker, isHeadOn, isOpen) = Look(aside, lying);
                nearest ??= blocker;
                if (isOpen == isBestOpen ? free > best.Free + 0.1f : isOpen) (best, isBestOpen) = ((aside, free, blocker, isHeadOn), isOpen);
                if (free >= LookMetres) break;
            }
            // Where a wall ends the way round a vehicle, it is still the vehicle that has to go.
            return best with { Blocker = best.Blocker ?? nearest };
        }

        (float Free, Vehicle? Blocker, bool IsHeadOn, bool IsOpen) Look(float aside, List<Soldier> lying)
        {
            for (var i = 0; i < ahead.Count; i++)
            {
                var metres = i * LookStep;
                var (middle, facing) = ahead[i];
                var side = now + Math.Clamp(aside - now, -metres * Slant, metres * Slant);
                // While it swings out its rear and its front reach farther to the sides.
                var lean = MathF.Abs(aside - side) < 0.05f ? 0 : MathF.Atan(Slant) * MathF.Sign(aside - side);
                var hull = new Hulls.Hull(middle + Formations.Right(facing) * side, Half, Formations.Direction(facing + lean));
                if (MathF.Abs(side) > 0.3f && i > 0 && !HasGround(hull)) return (metres, null, false, false);
                foreach (var vehicle in vehicles)
                    if ((IsAhead(vehicle.Position) || !Hulls.HullOf(vehicle).Touches(own)) && Hulls.HullOf(vehicle).Touches(hull)) return (metres, vehicle, false, true);
                foreach (var other in lorries)
                {
                    if (!IsAhead(other.Position)) continue;
                    var their = Formations.Direction(other.Facing);
                    // Nobody overtakes on a road like this.
                    var isFollowed = !other.IsWreck && Vector2.Dot(their, Formations.Direction(facing)) > 0.5f;
                    // Where two roads meet each can have the other one in front. The one that set off first goes first, or both would wait.
                    if (isFollowed && truck.Id < other.Id && Vector2.Dot(truck.Position - other.Position, their) > 0) continue;
                    if (new Hulls.Hull(other.Position, isFollowed ? Half + new Vector2(GapMetres, 3) : Half with { Y = PassingHalf }, their).Touches(isFollowed ? hull : hull with { Half = Half with { Y = PassingHalf } })
                        && (i > 0 || isFollowed)) return (metres, null, !isFollowed, true);
                }
                foreach (var man in lying)
                    if (IsAhead(man.Position) && new Hulls.Hull(man.Position, new Vector2(ManMetres), hull.Ahead).Touches(hull)) return (metres, null, false, true);
            }
            return (LookMetres, null, false, true);
        }

        // What it already touches beside or behind it cannot hold it up.
        bool IsAhead(Vector2 place) => Vector2.Dot(place - truck.Position, Formations.Direction(ahead[0].Facing)) > 0;
    }

    /// <summary>True when there is nothing under the lorry that it cannot drive over. Unlike a tank it needs open ground.</summary>
    private bool HasGround(Hulls.Hull hull)
    {
        var map = world.Map;
        var reach = hull.Half.Length();
        for (var z = (int)MathF.Floor(hull.Middle.Y - reach); z <= hull.Middle.Y + reach; z++)
            for (var x = (int)MathF.Floor(hull.Middle.X - reach); x <= hull.Middle.X + reach; x++)
                if (map.Contains(x, z) && (!map.IsPassable(x, z) || map.IsBarrier(x, z) || map.StopsVehicles(x, z) || map.DugAt(x, z) > 0.5f)
                    && hull.WayOut(new Vector2(x + 0.5f, z + 0.5f), new Vector2(0.4f), Vector2.UnitX) != Vector2.Zero) return false;
        return true;
    }
}
