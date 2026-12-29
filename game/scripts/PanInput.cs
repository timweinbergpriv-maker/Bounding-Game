using Godot;

namespace Bounding.Game;

/// <summary>The keys and the edge of the picture that move the camera or the map.</summary>
public static class PanInput
{
    /// <summary>Where the player wants to go: X to the right, Y down the picture, at most 1 long.</summary>
    public static Vector2 Direction(Node node) => (new Vector2(
        Axis(Controls.PanLeft, Controls.PanRight, Key.Left, Key.Right),
        Axis(Controls.PanForward, Controls.PanBack, Key.Up, Key.Down)) + EdgePush(node)).LimitLength() * GameSettings.CameraSpeed.Pick(0.6f, 1f, 1.6f);

    public static float ZoomStep => GameSettings.ZoomSpeed.Pick(1.08f, 1.15f, 1.28f);

    /// <summary>Held keys as a direction from -1 to 1. The arrow keys always work too.</summary>
    public static float Axis(Shortcut negative, Shortcut positive, Key negativeArrow = Key.None, Key positiveArrow = Key.None)
    {
        // Ctrl+number and similar shortcuts must not move the camera.
        if (Input.IsKeyPressed(Key.Ctrl) || Controls.AreTaken) return 0;
        return Held(positive, positiveArrow) - Held(negative, negativeArrow);

        static float Held(Shortcut shortcut, Key arrow) =>
            shortcut.IsHeld || (arrow != Key.None && Input.IsPhysicalKeyPressed(arrow)) ? 1 : 0;
    }

    /// <summary>Direction in which a mouse at the edge of the picture pushes.</summary>
    private static Vector2 EdgePush(Node node)
    {
        const float border = 6;
        if (GameSettings.EdgeScroll.Pick(false, true) || !node.GetWindow().HasFocus()) return Vector2.Zero;
        var mouse = node.GetViewport().GetMousePosition();
        var size = node.GetViewport().GetVisibleRect().Size;
        return new Vector2(
            mouse.X < border ? -1 : mouse.X > size.X - border ? 1 : 0,
            mouse.Y < border ? -1 : mouse.Y > size.Y - border ? 1 : 0);
    }
}
