using System.Numerics;

namespace Bounding.Sim;

/// <summary>Finds ways for soldiers and keeps them out of each other's way.</summary>
internal sealed class Navigation(GameMap map)
{
    /// <summary>Searches per tick. Spreads the load and lets a squad set off man by man.</summary>
    private const int PathsPerTick = 6;

    private readonly Pathfinder _pathfinder = new(map);
    private readonly Queue<(Soldier Soldier, MoveAction Action)> _requests = new();
    private readonly Dictionary<int, List<Soldier>> _nearby = [];

    public void Request(Soldier soldier, MoveAction action) => _requests.Enqueue((soldier, action));

    /// <summary>Finds a way at once, for the few plans that cannot wait.</summary>
    public List<Vector2>? FindNow(Vector2 from, Vector2 to, Func<int, int>? extraCost = null) =>
        _pathfinder.FindPath(from, to, extraCost);

    /// <summary>Answers waiting requests and notes where everyone stands at the start of the tick.</summary>
    public void Update(List<Soldier> soldiers)
    {
        for (var budget = PathsPerTick; budget > 0 && _requests.TryDequeue(out var request);)
        {
            if (request.Action.IsEnded) continue;
            request.Action.SetPath(_pathfinder.FindPath(request.Soldier.Position, request.Soldier.Destination));
            budget--;
        }

        foreach (var list in _nearby.Values) list.Clear();
        foreach (var soldier in soldiers)
        {
            var cell = map.CellOf(soldier.Position);
            if (!_nearby.TryGetValue(cell, out var list)) _nearby[cell] = list = [];
            list.Add(soldier);
        }
    }

    public float SpeedAt(Vector2 position) => GameMap.Values(map.TerrainAt(position)).Speed;

    /// <summary>Gives way to others. Always weaker than the wish to move on, so nobody blocks a gap.</summary>
    public Vector2 Avoid(Soldier soldier, Vector2 ahead, float speed)
    {
        var space = Balance.Default.Movement.PersonalSpace;
        var push = Vector2.Zero;
        int cx = (int)soldier.Position.X, cz = (int)soldier.Position.Y;
        for (var z = cz - 1; z <= cz + 1; z++)
        {
            for (var x = cx - 1; x <= cx + 1; x++)
            {
                if (!map.Contains(x, z) || !_nearby.TryGetValue(map.Index(x, z), out var others)) continue;
                foreach (var other in others)
                {
                    if (other == soldier) continue;
                    var away = soldier.Position - other.Position;
                    var distance = away.Length();
                    if (distance >= space) continue;
                    // Someone straight ahead is passed on the right.
                    var direction = distance > 0.01f ? away / distance : new Vector2(-ahead.Y, ahead.X);
                    if (Vector2.Dot(direction, ahead) < -0.7f) direction += new Vector2(-ahead.Y, ahead.X);
                    push += direction * (1f - distance / space);
                }
            }
        }
        var strength = push.Length();
        return strength < 0.001f ? Vector2.Zero : push / strength * MathF.Min(strength, 0.7f) * speed;
    }

    /// <summary>Moves the body as its action wants: with inertia, and never through walls.</summary>
    public void MoveBody(Soldier soldier)
    {
        var values = Balance.Default.Movement;
        var change = soldier.WantedVelocity - soldier.Velocity;
        var limit = values.Acceleration * Simulation.TickSeconds;
        soldier.Velocity += change.Length() > limit ? Vector2.Normalize(change) * limit : change;
        soldier.Position = Slide(soldier.Position, soldier.Velocity * Simulation.TickSeconds);

        var turn = MathF.IEEERemainder(soldier.WantedFacing - soldier.Facing, MathF.Tau);
        var turnLimit = values.TurnRate * Simulation.TickSeconds;
        soldier.Facing = MathF.IEEERemainder(soldier.Facing + Math.Clamp(turn, -turnLimit, turnLimit), MathF.Tau);

        var speed = soldier.Velocity.Length();
        soldier.Activity = speed < 0.2f ? Activity.Idle
            : map.IsBarrier(soldier.Position) ? Activity.Climbing
            : speed > 2.4f ? Activity.Running
            : Activity.Walking;
    }

    /// <summary>Stops at walls but keeps moving along them.</summary>
    private Vector2 Slide(Vector2 from, Vector2 step)
    {
        if (map.IsPassable(from + step)) return from + step;
        var alongX = from + new Vector2(step.X, 0);
        if (map.IsPassable(alongX)) return alongX;
        var alongZ = from + new Vector2(0, step.Y);
        return map.IsPassable(alongZ) ? alongZ : from;
    }
}
