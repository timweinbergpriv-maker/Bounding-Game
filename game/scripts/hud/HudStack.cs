using Godot;

namespace Bounding.Game;

/// <summary>Plates one below the other at an edge of the picture. It gets smaller again when they do.</summary>
public partial class HudStack : VBoxContainer
{
    public HudStack(int gap)
    {
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", gap);
    }

    public override void _Process(double delta)
    {
        var least = GetCombinedMinimumSize();
        if (Size.X > least.X + 1 || Size.Y > least.Y + 1) ResetSize();
    }
}
