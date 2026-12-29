using System;
using Godot;

namespace Bounding.Game;

/// <summary>The arrow at the right end of a plate that folds it and opens it again. It points to where the plate will go.</summary>
public partial class FoldButton : Button
{
    private readonly Fold _fold;
    private readonly bool _isLow;
    private readonly Action _changed;

    /// <param name="isLow">For a plate at the lower edge, which folds downwards.</param>
    /// <param name="changed">Called at once and after every change, to show or hide what folds.</param>
    public FoldButton(Fold fold, bool isLow, Action changed)
    {
        (_fold, _isLow, _changed) = (fold, isLow, changed);
        FocusMode = FocusModeEnum.None;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        CustomMinimumSize = new Vector2(24, 24);
        MenuStyle.Dress(this, 12, ButtonLook.Bare, across: 0, down: 0);
        Pressed += fold.Toggle;
    }

    public override void _Ready()
    {
        GameSettings.Changed += Apply;
        Apply();
    }

    public override void _ExitTree() => GameSettings.Changed -= Apply;

    public override void _Draw()
    {
        var tip = _fold.IsShut == _isLow ? -2.6f : 2.6f;
        var middle = Size / 2;
        DrawPolyline([middle + new Vector2(-5, -tip), middle + new Vector2(0, tip), middle + new Vector2(5, -tip)], MenuStyle.Light, 1.8f, true);
    }

    private void Apply()
    {
        TooltipText = Hints.Compose(_fold.IsShut ? "Klappt die Tafel wieder auf." : "Klappt die Tafel ein. Das bleibt auch im nächsten Gefecht so.");
        _changed();
        QueueRedraw();
    }
}
