using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// The bodies of the men take up room. Whoever stops on top of a comrade, lies down across him or falls onto
/// him is moved aside, as far as it takes and never through a wall. Whoever walks only gives way a little, always
/// less than he gets on, so that nobody blocks a door.
/// </summary>
internal sealed class Bodies(World world)
{
    private static readonly GrenadeValues Rules = Balance.Default.Grenades;

    private const float UprightMetres = 0.5f;
    private const float LyingMetres = 0.44f;

    /// <summary>A man lying down reaches so far forward and back from where he aims.</summary>
    private const float LyingAhead = 0.25f;
    private const float LyingBehind = 1;

    /// <summary>Of a man who has fallen nobody can say to which side he did.</summary>
    private const float FallenReach = 0.7f;

    /// <summary>In a trench nobody lies down, he crouches.</summary>
    private const float TrenchDepth = 0.99f;

    /// <summary>No two men whose places are further apart than this touch each other.</summary>
    private const float SquareMetres = 3;
    private const float MetresPerSecond = 0.7f;

    /// <summary>Whoever is on his way is moved aside by no more than this share of his speed.</summary>
    private const float WalkingShare = 0.5f;
    private const float WalkingSpeed = 0.2f;

    /// <summary>For so long after his fall a man comes to lie beside the others and not on them. Later nobody moves him.</summary>
    private const float FallSeconds = 1.5f;

    [NotSaved] private readonly Dictionary<(int X, int Z), List<Soldier>> _squares = [];

    public void Update()
    {
        foreach (var square in _squares.Values) square.Clear();
        // In the order of their numbers, so that the same match runs the same way again.
        foreach (var man in world.Soldiers)
        {
            if (man.Vehicle is not null || man.IsCarried || man.Climbed is not null || man.Condition.IsEvacuated || man.Action?.Kind == ActionKind.CarryStretcher) continue;
            var (x, z) = SquareOf(man.Position);
            for (var dz = -1; dz <= 1; dz++)
                for (var dx = -1; dx <= 1; dx++)
                    if (_squares.TryGetValue((x + dx, z + dz), out var others))
                        foreach (var other in others) Part(man, other);
            if (!_squares.TryGetValue((x, z), out var square)) _squares[(x, z)] = square = [];
            square.Add(man);
        }
    }

    private static (int X, int Z) SquareOf(Vector2 place) => ((int)(place.X / SquareMetres), (int)(place.Y / SquareMetres));

    private void Part(Soldier man, Soldier other)
    {
        const float farthest = SquareMetres * SquareMetres;
        if (man.Storey != other.Storey || Vector2.DistanceSquared(man.Position, other.Position) > farthest) return;
        // Whoever looks after a man or drags him has his hands on him.
        if (man.Rescuer == other || other.Rescuer == man) return;
        float weight = WeightOf(man), otherWeight = WeightOf(other);
        // Whoever takes over the window at which a man fell drags him aside first: he cannot stand in him.
        if (weight + otherWeight <= 0)
        {
            if (IsInTheWayOf(man, other)) Drag(man, other);
            else if (IsInTheWayOf(other, man)) Drag(other, man);
            return;
        }

        var (own, his) = (BodyOf(man), BodyOf(other));
        var needed = own.IsLying || his.IsLying ? LyingMetres : UprightMetres;
        var (from, to) = Closest(own, his);
        var apart = from - to;
        var distance = apart.Length();
        if (distance >= needed) return;
        // One across the other: away from the middle of him, and two on the very same spot to one side each.
        if (distance < 0.02f) apart = (own.Head + own.Feet - his.Head - his.Feet) / 2;
        if (apart.LengthSquared() < 0.0004f) apart = Formations.Right(other.Facing);

        var push = Vector2.Normalize(apart) * (needed - distance);
        var share = weight / (weight + otherWeight);
        var rest = share * push - Shift(man, share * push);
        // What one has no room for the other one does.
        var moved = Shift(other, -(1 - share) * push - (otherWeight > 0 ? rest : Vector2.Zero));
        if (moved == Vector2.Zero && share < 1 && weight > 0) Shift(man, (1 - share) * push);
    }

    /// <summary>Moves the fallen man out from under the one who has his place: away from him, or else back into the room behind him.</summary>
    private void Drag(Soldier fallen, Soldier holder)
    {
        var (from, to) = Closest(BodyOf(fallen), BodyOf(holder));
        var apart = from - to;
        var distance = apart.Length();
        if (distance >= LyingMetres) return;
        var back = -Formations.Direction(holder.Facing);
        var aside = Formations.Right(holder.Facing);
        var first = distance < 0.02f ? back : apart / distance;
        foreach (var way in new[] { first, back, aside, -aside })
            if (Shift(fallen, way * (LyingMetres - distance)) != Vector2.Zero) return;
    }

    /// <summary>True for a man who lies, out of the fight, where another one has his place and stays.</summary>
    private static bool IsInTheWayOf(Soldier fallen, Soldier holder) =>
        !fallen.Condition.IsConscious && fallen.Rescuer is null && holder.Condition.IsConscious && !IsWalking(holder);

    /// <summary>How readily he is moved: not at all when he is dead or at a window, hardly at work or right behind sandbags or a wall, and before those who stand if he walks.</summary>
    private float WeightOf(Soldier man)
    {
        // In a doorway there is no room to step aside. Pushed against its jambs, a crowd would never get through.
        if (IsWalking(man) && IsAtDoor(man.Position)) return 0;
        if (!man.Condition.IsConscious) return world.Tick - man.FellAt < World.Ticks(FallSeconds) && man.Rescuer is null ? 1 : 0;
        if (man.Rescuer is not null || world.Map.IsPost((int)man.Position.X, (int)man.Position.Y)) return 0;
        if (IsWalking(man)) return 1;
        // His place right behind sandbags or a wall he keeps like a man at work: a step back and his rifle no longer reaches over.
        return man.Action is { Gesture: not Gesture.None } || world.IsBreastwork(man.Position, Formations.Direction(man.Facing)) ? 0.001f : 0.05f;
    }

    private static bool IsWalking(Soldier man) => man.Velocity.LengthSquared() > WalkingSpeed * WalkingSpeed;

    private bool IsAtDoor(Vector2 place)
    {
        int x = (int)MathF.Floor(place.X), z = (int)MathF.Floor(place.Y);
        for (var cz = z - 1; cz <= z + 1; cz++)
            for (var cx = x - 1; cx <= x + 1; cx++)
                if (world.Map.Contains(cx, cz) && world.Map[cx, cz] is Terrain.Door or Terrain.Breach) return true;
        return false;
    }

    private readonly record struct Body(Vector2 Head, Vector2 Feet)
    {
        public bool IsLying => Head != Feet;
    }

    private Body BodyOf(Soldier man)
    {
        if (man.Stance != Stance.Prone || world.Map.DugAt((int)man.Position.X, (int)man.Position.Y) >= TrenchDepth) return new Body(man.Position, man.Position);
        var ahead = Formations.Direction(man.Facing);
        return man.Condition.IsConscious ? new Body(man.Position + ahead * LyingAhead, man.Position - ahead * LyingBehind)
            : new Body(man.Position + ahead * FallenReach, man.Position - ahead * FallenReach);
    }

    /// <summary>The points at which two bodies come closest to each other.</summary>
    private static (Vector2 Own, Vector2 His) Closest(Body own, Body his)
    {
        Vector2 a = own.Feet - own.Head, b = his.Feet - his.Head, offset = his.Head - own.Head;
        var cross = a.X * b.Y - a.Y * b.X;
        if (MathF.Abs(cross) > 0.0001f)
        {
            float s = (offset.X * b.Y - offset.Y * b.X) / cross, t = (offset.X * a.Y - offset.Y * a.X) / cross;
            if (s is >= 0 and <= 1 && t is >= 0 and <= 1) return (own.Head + a * s, own.Head + a * s);
        }
        var best = (Own: own.Head, His: NearestOn(his, own.Head));
        Try((own.Feet, NearestOn(his, own.Feet)));
        Try((NearestOn(own, his.Head), his.Head));
        Try((NearestOn(own, his.Feet), his.Feet));
        return best;

        void Try((Vector2 Own, Vector2 His) pair)
        {
            if (Vector2.DistanceSquared(pair.Own, pair.His) < Vector2.DistanceSquared(best.Own, best.His)) best = pair;
        }
    }

    private static Vector2 NearestOn(Body body, Vector2 place)
    {
        var way = body.Feet - body.Head;
        var length = way.LengthSquared();
        return length < 0.0001f ? body.Head : body.Head + way * Math.Clamp(Vector2.Dot(place - body.Head, way) / length, 0, 1);
    }

    /// <summary>Moves him a little that way, along a wall if there is one. Returns how far he came.</summary>
    private Vector2 Shift(Soldier man, Vector2 way)
    {
        var length = way.Length();
        if (length < 0.001f) return Vector2.Zero;
        var most = (IsWalking(man) ? MathF.Min(MetresPerSecond, WalkingShare * man.Velocity.Length()) : MetresPerSecond) * Simulation.TickSeconds;
        if (length > most) way *= most / length;
        foreach (var step in new[] { way, way with { Y = 0 }, way with { X = 0 } })
        {
            if (!CanShift(man, man.Position + step)) continue;
            man.Position += step;
            return step;
        }
        return Vector2.Zero;
    }

    /// <summary>Drags a man who lies there a little to the side. False when there is no room.</summary>
    public bool Pull(Soldier man, Vector2 way)
    {
        if (!CanShift(man, man.Position + way)) return false;
        man.Position += way;
        return true;
    }

    /// <summary>
    /// What the blast does to a man it reaches. Whoever is killed or knocked out by it flies away from it. So does
    /// whoever comes off alive near it, less far, and for some seconds he can do nothing but lie there.
    /// </summary>
    public void Blow(Soldier man, Vector3 blast, float metres, bool isNear)
    {
        const float most = 3;
        if (man.Vehicle is not null || man.IsCarried || man.Condition.IsEvacuated) return;
        var force = MathF.Min(most, metres * Rules.ForcePerMetre);
        if (man.Condition.IsConscious)
        {
            // Nobody falls off the stairs: there he holds on.
            if (!isNear || force < Rules.LeastForce || man.Climbed is not null) return;
            metres *= Rules.SurvivorThrow;
            man.KnockDown(Rules.DownSeconds + Rules.DownPerForce * force);
        }
        var from = man.Above(0);
        Throw(man, new Vector2(blast.X, blast.Z), metres);
        world.Events.Add(new ThrownEvent(man.Id, from, man.Above(0), blast, force));
    }

    /// <summary>Throws a man away from there. He comes to lie in front of the first wall, and in a trench he only flies along it.</summary>
    private void Throw(Soldier man, Vector2 from, float metres)
    {
        const float stride = 0.2f;
        var way = man.Position - from;
        // Right under him it goes off, and he falls backwards.
        way = way.LengthSquared() < 0.01f ? -Formations.Direction(man.Facing) : Vector2.Normalize(way);
        for (var left = metres; left > 0; left -= stride)
        {
            var step = way * MathF.Min(left, stride);
            if (!CanShift(man, man.Position + step)) return;
            man.Position += step;
        }
    }

    /// <summary>Nobody is pushed out of his trench or his house, onto a wall, into wire or among mines.</summary>
    private bool CanShift(Soldier man, Vector2 place)
    {
        var map = world.Map;
        // Beyond the edge the cell is cut off to the last one on the map, so it would look like the same one.
        if (!map.Contains((int)MathF.Floor(place.X), (int)MathF.Floor(place.Y))) return false;
        int cell = map.CellOf(man.Position), next = map.CellOf(place);
        if (cell == next) return true;
        if (man.Storey > 0) return map.HouseAt(man.Position) is { } house && house.CanStepUpstairs(man.Position, place) && house.UpstairsAt((int)place.X, (int)place.Y) != Terrain.Window;
        int x = (int)MathF.Floor(place.X), z = (int)MathF.Floor(place.Y);
        return map.CanStep(man.Position, place) && !map.IsPost(x, z) && !map.IsBarrier(x, z) && map.HouseAt(man.Position) == map.HouseAt(place)
            && MathF.Abs(map.DugAt(x, z) - map.DugAt((int)man.Position.X, (int)man.Position.Y)) < 0.1f
            && !map.IsMineKnown(next, MineKind.Men, man.Squad.Player);
    }
}
