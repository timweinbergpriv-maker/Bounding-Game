using System;
using Godot;

namespace Bounding.Game;

/// <summary>One of several alternatives side by side. The chosen one is underlined.</summary>
public partial class ChoiceEntry : Button
{
    private bool _chosen;

    public ChoiceEntry(string text, int size, Action pressed)
    {
        Text = text;
        SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        MenuStyle.MakePlain(this, size, MenuStyle.FaintInk, MenuStyle.FaintInk, marginBelow: 6, marginAbove: 6);
        AddThemeColorOverride("font_hover_color", MenuStyle.Ink);
        AddThemeColorOverride("font_focus_color", MenuStyle.Ink);
        Pressed += pressed;
        MouseEntered += QueueRedraw;
        MouseExited += QueueRedraw;
    }

    public bool Chosen
    {
        get => _chosen;
        set
        {
            _chosen = value;
            AddThemeColorOverride("font_color", value ? MenuStyle.Ink : MenuStyle.FaintInk);
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        var pointedAt = HasFocus() || IsHovered();
        if (!_chosen && !pointedAt) return;
        var thickness = _chosen ? pointedAt ? 4 : 2.5f : 1;
        DrawRect(new Rect2(0, Size.Y - 4, Size.X, thickness), MenuStyle.Ink);
    }
}
