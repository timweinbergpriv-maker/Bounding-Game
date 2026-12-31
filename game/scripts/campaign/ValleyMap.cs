using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>A drawing of the whole valley. Beside every place stands one stroke for each of the platoon who stayed there.</summary>
public partial class ValleyMap(Platoon platoon) : Control
{
    private const int NameSize = 18;
    private const float StrokeGap = 7;
    private const float StrokeHeight = 15;
    private const int StrokesPerRow = 12;

    /// <summary>Lines of the slopes on both sides of the river, as shares of the height.</summary>
    private static readonly float[] Slopes = [0.16f, 0.22f, 0.3f, 0.41f];

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        ClipContents = true;
        Resized += QueueRedraw;
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(MenuStyle.Light, 0.6f), filled: false, width: 2);
        var river = Smooth([.. Valley.River.Select(Screen)]);
        // The slopes go on beyond the lake, up to the edge.
        var valley = Smooth([new Vector2(Size.X * 1.04f, river[0].Y + Size.Y * 0.04f), .. Valley.River.Select(Screen)]);
        foreach (var slope in Slopes)
            foreach (var side in new[] { -1, 1 })
                DrawPolyline([.. valley.Select((point, i) => point + new Vector2(0, side * Size.Y * (slope + 0.018f * Mathf.Sin(i * 0.21f + slope * 40 + side))))], new Color(MenuStyle.Light, 0.16f), 1.5f, true);
        var water = MenuStyle.Night.Lerp(MenuStyle.Light, 0.55f);
        DrawPolyline(river, water, 5, true);
        DrawCircle(river[0], Size.Y * 0.035f, water, antialiased: true);
        foreach (var place in Valley.LossesOf(platoon)) DrawPlace(place);
    }

    private void DrawPlace(ValleyPlace place)
    {
        var at = Screen(place.Position);
        DrawCircle(at, 9, MenuStyle.Night);
        DrawArc(at, 6, 0, Mathf.Tau, 28, MenuStyle.Light, 2.5f, true);
        var name = Words.Of(place.Name);
        var width = MenuStyle.Bold.GetStringSize(name, fontSize: NameSize).X;
        var left = Mathf.Clamp(at.X - width / 2, 10, Size.X - width - 10);
        var rows = (place.Lost.Count + StrokesPerRow - 1) / StrokesPerRow;
        var strokes = rows * (StrokeHeight + 5);
        // Name and strokes stand together, away from the river.
        var top = place.IsBelow ? at.Y + 16 : at.Y - 16 - NameSize - 4 - strokes;
        DrawRect(new Rect2(left - 6, top - 2, Mathf.Max(width, StrokesPerRow * StrokeGap) + 12, NameSize + 8 + strokes), new Color(MenuStyle.Night, 0.9f));
        DrawString(MenuStyle.Bold, new Vector2(left, top + NameSize - 2), name, fontSize: NameSize, modulate: MenuStyle.Light);
        for (var i = 0; i < place.Lost.Count; i++)
        {
            var foot = new Vector2(left + 2 + i % StrokesPerRow * StrokeGap, top + NameSize + 6 + i / StrokesPerRow * (StrokeHeight + 5));
            DrawLine(foot, foot + new Vector2(0, StrokeHeight), place.Lost[i].Fate == Fate.Missing ? MenuStyle.FaintLight : MenuStyle.Light, 2.5f, true);
        }
    }

    private Vector2 Screen(System.Numerics.Vector2 share) => new(share.X * Size.X, share.Y * Size.Y);

    private static Vector2[] Smooth(Vector2[] points)
    {
        const int steps = 12;
        return [.. Enumerable.Range(0, (points.Length - 1) * steps + 1).Select(i =>
        {
            var (leg, share) = (Mathf.Min(i / steps, points.Length - 2), (i - Mathf.Min(i / steps, points.Length - 2) * steps) / (float)steps);
            return points[leg].CubicInterpolate(points[leg + 1], points[Mathf.Max(leg - 1, 0)], points[Mathf.Min(leg + 2, points.Length - 1)], share);
        })];
    }
}
