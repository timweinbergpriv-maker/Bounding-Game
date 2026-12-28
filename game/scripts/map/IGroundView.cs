using Godot;

namespace Bounding.Game;

/// <summary>A picture of the battlefield in which the player can point at places: the camera or the map.</summary>
public interface IGroundView
{
    bool IsBehind(Vector3 point);
    Vector2 ToScreen(Vector3 point);

    /// <summary>The ground under a screen position, or null when there is none.</summary>
    Vector3? GroundAt(Vector2 screen);
}
