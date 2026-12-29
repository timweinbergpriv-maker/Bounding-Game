using System;
using Godot;

namespace Bounding.Game;

/// <summary>
/// A dark patch behind text at the edge of the picture that is as large as what it lies behind, and
/// fades out around it instead of ending in a box.
/// </summary>
/// <param name="covered">The rectangle on the screen behind which it is fully dark, or null for none.</param>
public partial class SoftShade(Func<Rect2?> covered) : Control
{
    private const float Fade = 70;
    private const float Strength = 0.7f;
    private const int Rings = 6;
    private const int CornerSteps = 6;

    private Rect2? _shown;

    public override void _Ready() => MouseFilter = MouseFilterEnum.Ignore;

    public override void _Process(double delta)
    {
        var now = covered();
        if (now == _shown) return;
        _shown = now;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_shown is not { } dark) return;
        DrawRect(dark, Shade(0));
        for (var ring = 0; ring < Rings; ring++) DrawRing(dark, ring / (float)Rings, (ring + 1) / (float)Rings);
    }

    /// <summary>The strip around the rectangle between two shares of the way outwards, with round corners.</summary>
    private void DrawRing(Rect2 dark, float from, float to)
    {
        var (start, end) = (dark.Position, dark.End);
        Vector2[] corners = [start, new(end.X, start.Y), end, new(start.X, end.Y)];
        Vector2[] outwards = [Vector2.Up, Vector2.Right, Vector2.Down, Vector2.Left];
        Color[] colors = [Shade(from), Shade(from), Shade(to), Shade(to)];
        for (var side = 0; side < 4; side++)
        {
            var (corner, next, outward) = (corners[side], corners[(side + 1) % 4], outwards[side] * Fade);
            DrawPolygon([corner + outward * from, next + outward * from, next + outward * to, corner + outward * to], colors);
            for (var step = 0; step < CornerSteps; step++)
            {
                var (a, b) = (outward.Rotated(Mathf.Pi / 2 * step / CornerSteps), outward.Rotated(Mathf.Pi / 2 * (step + 1) / CornerSteps));
                if (from > 0) DrawPolygon([next + a * from, next + b * from, next + b * to, next + a * to], colors);
                else DrawPolygon([next, next + b * to, next + a * to], [Shade(0), Shade(to), Shade(to)]);
            }
        }
    }

    /// <summary>Falls off softly at both ends, so that no edge shows.</summary>
    private static Color Shade(float way) => new(MenuStyle.Night, Strength * (1 - Mathf.SmoothStep(0, 1, way)));
}
