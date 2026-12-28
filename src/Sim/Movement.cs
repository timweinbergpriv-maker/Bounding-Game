using System.Numerics;

namespace Bounding.Sim;

/// <summary>Moves soldiers along their paths, around each other and together as a squad.</summary>
internal sealed class Movement(GameMap map)
{
    private const float WalkSpeed = 1.6f;
    private const float RunSpeed = 3.8f;
    private const float Acceleration = 8f;
    private const float TurnRate = 8f;
    private const float PersonalSpace = 0.9f;
    private const float ArrivalDistance = 0.12f;

    /// <summary>Searches per tick. Spreads the load and lets a squad set off man by man.</summary>
    private const int PathsPerTick = 6;

    private readonly Pathfinder _pathfinder = new(map);
    private readonly Dictionary<int, List<Soldier>> _nearby = [];
    private int _nextForPath;

    public void Step(List<Squad> squads, List<Soldier> soldiers)
    {
        PlanPaths(soldiers);
        IndexPositions(soldiers);
        foreach (var squad in squads) Steer(squad);
        foreach (var soldier in soldiers) Advance(soldier);
    }

    private void PlanPaths(List<Soldier> soldiers)
    {
        // Continue where the last tick stopped, so that nobody waits forever.
        var budget = PathsPerTick;
        for (var i = 0; i < soldiers.Count && budget > 0; i++)
        {
            var soldier = soldiers[_nextForPath % soldiers.Count];
            _nextForPath = (_nextForPath + 1) % soldiers.Count;
            if (!soldier.NeedsPath) continue;
            budget--;
            soldier.NeedsPath = false;
            soldier.StuckTicks = 0;
            soldier.PathStep = 0;
            soldier.Path = _pathfinder.FindPath(soldier.Position, soldier.Destination) ?? [soldier.Position];
        }
    }

    private void IndexPositions(List<Soldier> soldiers)
    {
        foreach (var list in _nearby.Values) list.Clear();
        foreach (var soldier in soldiers)
        {
            var cell = map.CellOf(soldier.Position);
            if (!_nearby.TryGetValue(cell, out var list)) _nearby[cell] = list = [];
            list.Add(soldier);
        }
    }

    private void Steer(Squad squad)
    {
        var moving = 0;
        var sum = 0f;
        foreach (var soldier in squad.Members)
        {
            if (!HasPath(soldier)) continue;
            soldier.RemainingDistance = Remaining(soldier);
            sum += soldier.RemainingDistance;
            moving++;
        }

        foreach (var soldier in squad.Members)
        {
            var wanted = Vector2.Zero;
            if (HasPath(soldier))
            {
                var offset = soldier.Path[soldier.PathStep] - soldier.Position;
                var distance = offset.Length();
                var speed = Speed(soldier, sum / moving);
                if (soldier.PathStep == soldier.Path.Count - 1) speed = MathF.Min(speed, 0.3f + distance * 3f);
                if (distance > 0.001f) wanted = offset / distance * speed + Avoid(soldier, offset / distance, speed);
            }
            var change = wanted - soldier.Velocity;
            var limit = Acceleration * Simulation.TickSeconds;
            soldier.Velocity += change.Length() > limit ? Vector2.Normalize(change) * limit : change;
        }
    }

    private static bool HasPath(Soldier soldier) =>
        soldier.IsUnderway && !soldier.NeedsPath && soldier.PathStep < soldier.Path.Count;

    private static float Remaining(Soldier soldier)
    {
        var distance = Vector2.Distance(soldier.Position, soldier.Path[soldier.PathStep]);
        for (var i = soldier.PathStep + 1; i < soldier.Path.Count; i++)
            distance += Vector2.Distance(soldier.Path[i - 1], soldier.Path[i]);
        return distance;
    }

    private float Speed(Soldier soldier, float averageRemaining)
    {
        var speed = (soldier.Gait == Gait.Run ? RunSpeed : WalkSpeed) * soldier.Pace;
        // The point man slows down and stragglers hurry, so the squad stays together.
        var lead = averageRemaining - soldier.RemainingDistance;
        speed *= Math.Clamp(1f - lead * 0.04f, 0.6f, 1.25f);
        return map.TerrainAt(soldier.Position) switch
        {
            Terrain.LowWall => speed * 0.3f,
            Terrain.Field => speed * 0.85f,
            _ => speed,
        };
    }

    /// <summary>Gives way to others. Always weaker than the wish to move on, so nobody blocks a gap.</summary>
    private Vector2 Avoid(Soldier soldier, Vector2 ahead, float speed)
    {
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
                    if (distance >= PersonalSpace) continue;
                    // Someone straight ahead is passed on the right.
                    var direction = distance > 0.01f ? away / distance : new Vector2(-ahead.Y, ahead.X);
                    if (Vector2.Dot(direction, ahead) < -0.7f) direction += new Vector2(-ahead.Y, ahead.X);
                    push += direction * (1f - distance / PersonalSpace);
                }
            }
        }
        var strength = push.Length();
        return strength < 0.001f ? Vector2.Zero : push / strength * MathF.Min(strength, 0.7f) * speed;
    }

    private void Advance(Soldier soldier)
    {
        var before = soldier.Position;
        soldier.Position = Slide(before, soldier.Velocity * Simulation.TickSeconds);

        if (HasPath(soldier))
        {
            var isLast = soldier.PathStep == soldier.Path.Count - 1;
            var distance = Vector2.Distance(soldier.Position, soldier.Path[soldier.PathStep]);
            if (distance < (isLast ? ArrivalDistance : 0.45f)) soldier.PathStep++;

            var progress = Vector2.Distance(before, soldier.Position);
            soldier.StuckTicks = progress < 0.01f ? soldier.StuckTicks + 1 : 0;
            if (soldier.PathStep == soldier.Path.Count) soldier.IsUnderway = false;
            else if (soldier.StuckTicks > Simulation.TicksPerSecond) soldier.NeedsPath = true;
        }

        var speed = soldier.Velocity.Length();
        Turn(soldier, soldier.IsUnderway && speed > 0.3f ? Formations.Facing(soldier.Velocity) : soldier.FinalFacing);
        soldier.Activity = speed < 0.2f ? Activity.Idle
            : map.TerrainAt(soldier.Position) == Terrain.LowWall ? Activity.Climbing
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

    private static void Turn(Soldier soldier, float target)
    {
        var difference = MathF.IEEERemainder(target - soldier.Facing, MathF.Tau);
        var limit = TurnRate * Simulation.TickSeconds;
        soldier.Facing = MathF.IEEERemainder(soldier.Facing + Math.Clamp(difference, -limit, limit), MathF.Tau);
    }
}
