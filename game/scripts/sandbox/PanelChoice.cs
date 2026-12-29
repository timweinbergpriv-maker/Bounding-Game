using System;
using Godot;

namespace Bounding.Game;

/// <summary>A small button in a panel of the battle display. What is chosen has the colour for that.</summary>
public sealed partial class PanelChoice(string text, Action pick, Shortcut? shortcut = null, int size = 13) : Button
{
    private bool _isMarked;

    public bool IsMarked
    {
        get => _isMarked;
        set
        {
            if (_isMarked == value) return;
            _isMarked = value;
            Dress();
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
        Dress();
        Pressed += pick;
    }

    private void Dress() => MenuStyle.Dress(this, size, ButtonLook.Plate, _isMarked, across: 9, down: 3);

    public override void _UnhandledKeyInput(InputEvent input)
    {
        if (shortcut is null || Disabled || !IsVisibleInTree() || !shortcut.IsPressed(input)) return;
        GetViewport().SetInputAsHandled();
        pick();
    }

    /// <summary>Choices beside each other at the right edge of the picture, with a word in front of them if there is one.</summary>
    public static HBoxContainer Line(string title, params Control[] choices)
    {
        var line = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.End };
        line.AddThemeConstantOverride("separation", 6);
        if (title.Length > 0)
        {
            var name = MenuStyle.Text(title, 13, MenuStyle.FaintLight);
            name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            line.AddChild(name);
        }
        foreach (var choice in choices) line.AddChild(choice);
        return line;
    }
}
