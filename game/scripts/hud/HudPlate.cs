using Godot;

namespace Bounding.Game;

/// <summary>The dark ground that a part of the battle display lies on. Clicks on it do not reach the battlefield.</summary>
public partial class HudPlate : PanelContainer
{
    public HudPlate(float across = 0, float down = 0)
    {
        MouseFilter = MouseFilterEnum.Stop;
        AddThemeStyleboxOverride("panel", MenuStyle.Plate(MenuStyle.Panel, across: across, down: down));
    }

    /// <summary>A plate hangs on an edge of the picture and does not shrink by itself when it has less to show.</summary>
    public override void _Process(double delta)
    {
        if (GetParent() is Container) return;
        var least = GetCombinedMinimumSize();
        if (Size.X > least.X + 1 || Size.Y > least.Y + 1) ResetSize();
    }

    /// <summary>Lays a plate under something, which shows as long as that does.</summary>
    public static HudPlate Under(Control content, float across = 14, float down = 10)
    {
        var plate = new HudPlate(across, down);
        plate.AddChild(content);
        content.VisibilityChanged += () => plate.Visible = content.Visible;
        plate.Visible = content.Visible;
        return plate;
    }

    /// <summary>Empty space around something that lies on a plate.</summary>
    public static MarginContainer Inset(Control content, int across, int down)
    {
        var inset = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        foreach (var side in new[] { "margin_left", "margin_right" }) inset.AddThemeConstantOverride(side, across);
        foreach (var side in new[] { "margin_top", "margin_bottom" }) inset.AddThemeConstantOverride(side, down);
        inset.AddChild(content);
        return inset;
    }
}
