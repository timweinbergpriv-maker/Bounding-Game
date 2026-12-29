using System;
using Godot;

namespace Bounding.Game;

/// <summary>One of a few large alternatives side by side: a name and, below it, what one gets.</summary>
public partial class ModeCard : Button
{
    public const int Height = 66;

    private const int NameSize = 20;
    private const int NoteSize = 15;
    private const float Side = 18;

    private static readonly StyleBoxFlat Plain = MenuStyle.Plate(MenuStyle.Panel, MenuStyle.Line);
    private static readonly StyleBoxFlat Pointed = MenuStyle.Plate(MenuStyle.Panel, new Color(MenuStyle.Amber, 0.6f));
    private static readonly StyleBoxFlat Picked = MenuStyle.Plate(new Color("352a13"), MenuStyle.Amber);

    private readonly string _name;
    private readonly string _note;
    private bool _isChosen;

    public ModeCard(string name, string note, Action pressed)
    {
        (_name, _note) = (name, note);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        CustomMinimumSize = new Vector2(0, Height);
        MouseDefaultCursorShape = CursorShape.PointingHand;
        Pressed += pressed;
        Dress();
    }

    public bool IsChosen
    {
        get => _isChosen;
        set
        {
            _isChosen = value;
            Dress();
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        DrawString(MenuStyle.Bold, new Vector2(Side, 28), Words.Of(_name), HorizontalAlignment.Left, Size.X - 2 * Side, NameSize, MenuStyle.Light);
        DrawString(MenuStyle.Regular, new Vector2(Side, 51), Words.Of(_note), HorizontalAlignment.Left, Size.X - 2 * Side, NoteSize, _isChosen ? MenuStyle.Light : MenuStyle.FaintLight);
    }

    private void Dress()
    {
        foreach (var state in new[] { "normal", "disabled" }) AddThemeStyleboxOverride(state, _isChosen ? Picked : Plain);
        foreach (var state in new[] { "hover", "pressed", "hover_pressed", "focus" }) AddThemeStyleboxOverride(state, _isChosen ? Picked : Pointed);
    }
}
