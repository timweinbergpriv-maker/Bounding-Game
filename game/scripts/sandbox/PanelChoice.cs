using System;
using Godot;

namespace Bounding.Game;

/// <summary>A word over the battlefield that can be clicked. What is chosen is underlined, as in the menus.</summary>
public sealed partial class PanelChoice(string text, Action pick, Shortcut? shortcut = null, int size = 15) : Button
{
    private bool _isMarked;

    public bool IsMarked
    {
        get => _isMarked;
        set
        {
            if (_isMarked == value) return;
            _isMarked = value;
            QueueRedraw();
        }
    }

    /// <summary>Whether a click does something just now.</summary>
    public bool IsEnabled
    {
        set
        {
            Disabled = !value;
            Modulate = new Color(1, 1, 1, value ? 1 : 0.5f);
        }
    }

    public override void _Ready()
    {
        FocusMode = FocusModeEnum.None;
        Text = text;
        MenuStyle.MakePlain(this, size, MenuStyle.Light, MenuStyle.FaintLight, marginBelow: 5, marginAbove: 4);
        AddThemeConstantOverride("outline_size", 5);
        AddThemeColorOverride("font_outline_color", new Color(MenuStyle.Night, 0.45f));
        Pressed += pick;
        MouseEntered += QueueRedraw;
        MouseExited += QueueRedraw;
    }

    public override void _UnhandledKeyInput(InputEvent input)
    {
        if (shortcut is null || Disabled || !IsVisibleInTree() || !shortcut.IsPressed(input)) return;
        GetViewport().SetInputAsHandled();
        pick();
    }

    public override void _Draw()
    {
        if (_isMarked || (IsHovered() && !Disabled)) DrawLine(new Vector2(0, Size.Y - 3), new Vector2(Size.X, Size.Y - 3), new Color(MenuStyle.Light, _isMarked ? 1 : 0.5f), 2);
    }

    /// <summary>Choices beside each other at the right edge of the picture, with a word in front of them if there is one.</summary>
    public static HBoxContainer Line(string title, params Control[] choices)
    {
        var line = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.End };
        line.AddThemeConstantOverride("separation", 18);
        if (title.Length > 0) line.AddChild(MenuStyle.BattleText(title, 15, MenuStyle.FaintLight));
        foreach (var choice in choices) line.AddChild(choice);
        return line;
    }
}
