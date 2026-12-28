using System;
using Godot;

namespace Bounding.Game;

/// <summary>One of several alternatives side by side. The chosen one is underlined. An action stands in full color, because nothing is chosen.</summary>
public partial class ChoiceEntry : Button
{
    private readonly Color _color;
    private readonly Color _faint;
    private bool _chosen;

    public ChoiceEntry(string text, int size, Action pressed, bool isLight = false, bool isAction = false)
    {
        _color = isLight ? MenuStyle.Light : MenuStyle.Ink;
        _faint = isAction ? _color : isLight ? MenuStyle.FaintLight : MenuStyle.FaintInk;
        Text = text;
        SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        MenuStyle.MakePlain(this, size, _faint, _faint, marginBelow: 6, marginAbove: 6);
        AddThemeColorOverride("font_hover_color", _color);
        AddThemeColorOverride("font_focus_color", _color);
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
            AddThemeColorOverride("font_color", value ? _color : _faint);
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        var pointedAt = HasFocus() || IsHovered();
        if (!_chosen && !pointedAt) return;
        var thickness = _chosen ? pointedAt ? 4 : 2.5f : 1;
        DrawRect(new Rect2(0, Size.Y - 4, Size.X, thickness), _color);
    }
}
