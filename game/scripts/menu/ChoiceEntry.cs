using System;
using Godot;

namespace Bounding.Game;

/// <summary>A button with a word on it. As one of several alternatives it shows whether it is the chosen one.</summary>
public partial class ChoiceEntry : Button
{
    private readonly int _size;
    private readonly ButtonLook _look;
    private bool _chosen;

    public ChoiceEntry(string text, int size, Action pressed, ButtonLook look = ButtonLook.Plate)
    {
        (_size, _look) = (size, look);
        Text = text;
        SizeFlagsHorizontal = look == ButtonLook.Line ? SizeFlags.ExpandFill : SizeFlags.ShrinkBegin;
        Alignment = look == ButtonLook.Line ? HorizontalAlignment.Left : HorizontalAlignment.Center;
        MenuStyle.Dress(this, size, look);
        Pressed += pressed;
    }

    public bool Chosen
    {
        get => _chosen;
        set
        {
            if (_chosen == value) return;
            _chosen = value;
            MenuStyle.Dress(this, _size, _look, value);
        }
    }
}
