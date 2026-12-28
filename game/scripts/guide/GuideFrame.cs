using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>A frame around the part of the overlay that a script talks about.</summary>
public partial class GuideFrame(Hud hud) : Control
{
    private double _time;

    public ScreenPart? Part { get; set; }

    public override void _Process(double delta)
    {
        _time += delta;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (Part is not { } part) return;
        var alpha = 0.8f + 0.2f * Mathf.Sin((float)_time * 3);
        DrawRect(hud.PlaceOf(part).Grow(8), new Color(MenuStyle.Light, alpha), false, 2);
    }
}
