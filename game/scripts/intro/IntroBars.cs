using Godot;

namespace Bounding.Game;

/// <summary>Dark bars above and below that give the picture the proportions of the cinema.</summary>
public partial class IntroBars : Control
{
    private const float Proportions = 2.35f;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Resized += QueueRedraw;
    }

    public override void _Draw()
    {
        var height = HeightIn(Size);
        DrawRect(new Rect2(0, 0, Size.X, height), IntroScreen.Dark);
        DrawRect(new Rect2(0, Size.Y - height, Size.X, height), IntroScreen.Dark);
    }

    /// <summary>A window that is already as wide needs none.</summary>
    public static float HeightIn(Vector2 size) => Mathf.Max(0, (size.Y - size.X / Proportions) / 2);
}
