using Godot;

namespace Bounding.Game;

/// <summary>A heading that folds away what belongs to it. A small arrow in front of the text shows whether it is open.</summary>
/// <param name="setting">Remembers the choice: the first alternative is open, the second folded.</param>
public sealed partial class FoldButton(string text, Setting setting, string help) : Button
{
    private const int TextSize = 16;
    private const float Arrow = 9;
    private const float Gap = 8;

    public bool IsOpen => setting.Choice == 0;

    public override void _Ready()
    {
        FocusMode = FocusModeEnum.None;
        Text = text;
        MenuStyle.MakePlain(this, TextSize, MenuStyle.FaintLight, MenuStyle.FaintLight, marginBelow: 6, marginAbove: 6);
        AddThemeColorOverride("font_hover_color", MenuStyle.Light);
        AddThemeConstantOverride("outline_size", 5);
        AddThemeColorOverride("font_outline_color", new Color(MenuStyle.Night, 0.45f));
        foreach (var state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
            GetThemeStylebox(state).ContentMarginLeft = Arrow + Gap;
        this.Explain(help);
        Pressed += () => GameSettings.Change(GetWindow(), setting, IsOpen ? 1 : 0);
        MouseEntered += QueueRedraw;
        MouseExited += QueueRedraw;
        GameSettings.Changed += QueueRedraw;
    }

    public override void _ExitTree() => GameSettings.Changed -= QueueRedraw;

    public override void _Draw()
    {
        // Open, the arrow points down at nothing in particular, as in any list that folds. Folded, it points at the text.
        var middle = new Vector2(Arrow / 2, Size.Y / 2);
        var half = Arrow / 2;
        Vector2[] points = IsOpen
            ? [middle + new Vector2(-half, -half * 0.6f), middle + new Vector2(half, -half * 0.6f), middle + new Vector2(0, half * 0.8f)]
            : [middle + new Vector2(-half * 0.6f, -half), middle + new Vector2(-half * 0.6f, half), middle + new Vector2(half * 0.8f, 0)];
        DrawColoredPolygon(points, IsHovered() ? MenuStyle.Light : MenuStyle.FaintLight);
    }
}
