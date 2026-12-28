using System;
using Godot;

namespace Bounding.Game;

/// <summary>A volume as a row of dashes. Click, drag, mouse wheel or arrow keys change it.</summary>
public partial class VolumeRow : Control
{
    private const float DashWidth = 26;
    private const float DashStep = 30;
    private const float NumberWidth = 60;

    private readonly Setting _setting;
    private readonly Action<int> _pick;

    public VolumeRow(Setting setting, Action<int> pick)
    {
        (_setting, _pick) = (setting, pick);
        CustomMinimumSize = new Vector2(Steps * DashStep + NumberWidth, 36);
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        FocusMode = FocusModeEnum.All;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        FocusEntered += QueueRedraw;
        FocusExited += QueueRedraw;
        MouseEntered += QueueRedraw;
        MouseExited += QueueRedraw;
    }

    private int Steps => _setting.Options.Count - 1;

    public override void _GuiInput(InputEvent input)
    {
        var wanted = input switch
        {
            InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click => StepAt(click.Position.X),
            InputEventMouseMotion motion when (motion.ButtonMask & MouseButtonMask.Left) != 0 => StepAt(motion.Position.X),
            InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp } => _setting.Choice + 1,
            InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown } => _setting.Choice - 1,
            _ when input.IsActionPressed("ui_right", allowEcho: true) => _setting.Choice + 1,
            _ when input.IsActionPressed("ui_left", allowEcho: true) => _setting.Choice - 1,
            _ => -100,
        };
        if (wanted == -100) return;
        AcceptEvent();
        wanted = Mathf.Clamp(wanted, 0, Steps);
        if (wanted == _setting.Choice) return;
        _pick(wanted);
        QueueRedraw();
    }

    public override void _Draw()
    {
        var pointedAt = HasFocus() || GetGlobalRect().HasPoint(GetGlobalMousePosition());
        var middle = Size.Y / 2;
        for (var i = 0; i < Steps; i++)
        {
            var isOn = i < _setting.Choice;
            var thickness = isOn ? pointedAt ? 8 : 6 : 1.5f;
            DrawRect(new Rect2(i * DashStep, middle - thickness / 2, DashWidth, thickness), isOn ? MenuStyle.Ink : MenuStyle.FaintInk);
        }
        var text = _setting.Choice == 0 ? "Aus" : _setting.Options[_setting.Choice];
        DrawString(MenuStyle.Regular, new Vector2(Steps * DashStep, middle + 6), text, HorizontalAlignment.Right,
            NumberWidth, 18, pointedAt ? MenuStyle.Ink : MenuStyle.FaintInk);
    }

    /// <summary>Left of the first dash is silence.</summary>
    private static int StepAt(float x) => Mathf.CeilToInt((x + 1) / DashStep);
}
