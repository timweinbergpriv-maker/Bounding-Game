using System.Numerics;

namespace Bounding.Sim;

/// <summary>Walks to the reserved destination of the soldier and then looks the ordered way.</summary>
internal sealed class MoveAction(
    Navigation navigation, Squad squad, Approach approach, float finalFacing, string reason) : SoldierAction(reason)
{
    private const float ArrivalDistance = 0.12f;
    private const float WaypointDistance = 0.45f;

    private List<Vector2>? _path;
    private int _step;
    private int _stuckTicks;
    private Vector2 _lastPosition;

    public bool IsCancelled { get; private set; }

    /// <summary>Metres left to walk, or null while the way is not known yet.</summary>
    public float? RemainingDistance { get; private set; }

    internal override void Start(Soldier soldier)
    {
        soldier.Stance = approach == Approach.Stealthy ? Stance.Kneeling : Stance.Standing;
        navigation.Request(soldier, this);
    }

    internal override void Cancel(Soldier soldier)
    {
        base.Cancel(soldier);
        IsCancelled = true;
    }

    /// <summary>Answer to the request. No path means that the destination cannot be reached.</summary>
    internal void SetPath(List<Vector2>? path)
    {
        _path = path ?? [];
        _step = 0;
        _stuckTicks = 0;
    }

    /// <summary>Measured for the whole squad before anyone takes a step.</summary>
    internal void Measure(Soldier soldier)
    {
        if (_path is null || _step >= _path.Count) return;
        var distance = Vector2.Distance(soldier.Position, _path[_step]);
        for (var i = _step + 1; i < _path.Count; i++) distance += Vector2.Distance(_path[i - 1], _path[i]);
        RemainingDistance = distance;
    }

    internal override ActionStatus Step(Soldier soldier)
    {
        soldier.WantedVelocity = Vector2.Zero;
        if (_path is null) return ActionStatus.Running;
        if (_path.Count == 0) return ActionStatus.Failed;

        var isLast = _step == _path.Count - 1;
        if (Vector2.Distance(soldier.Position, _path[_step]) < (isLast ? ArrivalDistance : WaypointDistance)) _step++;
        if (_step == _path.Count)
        {
            soldier.WantedFacing = finalFacing;
            return ActionStatus.Done;
        }

        WatchProgress(soldier);
        var offset = _path[_step] - soldier.Position;
        var distance = offset.Length();
        if (distance < 0.001f) return ActionStatus.Running;

        var speed = Speed(soldier);
        if (_step == _path.Count - 1) speed = MathF.Min(speed, 0.3f + distance * 3f);
        var ahead = offset / distance;
        soldier.WantedVelocity = ahead * speed + navigation.Avoid(soldier, ahead, speed);
        soldier.WantedFacing = Formations.Facing(soldier.Velocity.Length() > 0.3f ? soldier.Velocity : ahead);
        return ActionStatus.Running;
    }

    private void WatchProgress(Soldier soldier)
    {
        _stuckTicks = Vector2.Distance(_lastPosition, soldier.Position) < 0.01f ? _stuckTicks + 1 : 0;
        _lastPosition = soldier.Position;
        if (_stuckTicks != Simulation.TicksPerSecond) return;
        _stuckTicks = 0;
        navigation.Request(soldier, this);
    }

    private float Speed(Soldier soldier)
    {
        var speed = Balance.Default.Movement.Speeds[approach] * soldier.Pace * navigation.SpeedAt(soldier.Position);
        // The point man slows down and stragglers hurry, so the squad stays together.
        var lead = squad.AverageRemaining - (RemainingDistance ?? squad.AverageRemaining);
        return speed * Math.Clamp(1f - lead * 0.04f, 0.6f, 1.25f);
    }
}
