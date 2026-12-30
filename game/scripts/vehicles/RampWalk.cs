using Godot;

namespace Bounding.Game;

/// <summary>
/// The way of one man into the back of a vehicle or out of it. The simulation takes him in as soon as
/// he stands behind it, and puts him there again. This shows the few steps in between.
/// </summary>
public sealed class RampWalk(VehicleModel vehicle, bool goesIn, Vector3 outside)
{
    private const float Speed = 2.9f;
    private const float Hurry = 1.6f;

    /// <summary>He does not wait longer than this for the ramp.</summary>
    private const float LongestWait = 2.5f;

    private float _age;
    private int _next;

    public Vector3 Place { get; private set; } = goesIn ? outside : vehicle.WayIn[^1];
    public Vector3 Ahead { get; private set; } = vehicle.GlobalBasis.X * (goesIn ? 1 : -1);
    public bool IsMoving { get; private set; }

    /// <summary>Beyond the foot of the ramp, on the way in or not yet out.</summary>
    public bool IsOnRamp => goesIn ? _next > 0 : _next < 2;

    /// <summary>He is still inside and waits for the ramp.</summary>
    public bool IsHidden => !goesIn && _next == 0 && !IsMoving && !vehicle.IsRampDown;

    /// <summary>Goes on. Outside is where the simulation has him when he gets out. False as soon as he has arrived.</summary>
    public bool Step(float seconds, Vector3 outside)
    {
        // The vehicle has driven out of sight or off the map. An error here would stop the picture of the whole army.
        if (!GodotObject.IsInstanceValid(vehicle) || vehicle.IsQueuedForDeletion()) return false;
        // Out of a burning vehicle everybody throws himself at once.
        if (vehicle.IsWreck) return false;
        _age += seconds;
        var way = vehicle.WayIn;
        var left = (Speed + (goesIn ? 0 : Hurry * Mathf.Max(0, _age - 1))) * seconds;
        // Up the ramp he only goes when it is down.
        var mustWait = !vehicle.IsRampDown && _age < LongestWait && _next == (goesIn ? 1 : 0);
        IsMoving = !mustWait;
        if (mustWait) return true;
        while (_next < 3)
        {
            var goal = goesIn ? way[_next] : _next == 2 ? outside : way[1 - _next];
            var rest = goal - Place;
            if (rest.Length() > left)
            {
                Place += rest.Normalized() * left;
                Ahead = rest with { Y = 0 };
                return true;
            }
            left -= rest.Length();
            Place = goal;
            _next++;
        }
        return false;
    }
}