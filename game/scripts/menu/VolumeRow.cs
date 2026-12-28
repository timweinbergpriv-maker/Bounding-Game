using System;
using Godot;

namespace Bounding.Game;

/// <summary>A volume as a row of dashes. Click, drag, mouse wheel or arrow keys change it.</summary>
public partial class VolumeRow : Control
{
    private readonly Setting _setting;
    private readonly Action<int> _pick;
    private readonly float _step;
    private readonly int _textSize;
    private readonly Color _color;
    private readonly Color _faint;

    /// <summary>The small one is for the overlay of the battle: white, and the arrow keys stay with the camera.</summary>
    public VolumeRow(Setting setting, Action<int> pick, bool isSmall = false)
    {
        (_setting, _pick) = (setting, pick);
        (_step, _textSize) = isSmall ? (11, 13) : (30, 18);
        (_color, _faint) = isSmall ? (MenuStyle.Light, MenuStyle.FaintLight) : (MenuStyle.Ink, MenuStyle.FaintInk);
        CustomMinimumSize = new Vector2(Steps * _step + NumberWidth, 2 * _textSize);
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        this.Explain(setting.Help);
        FocusMode = isSmall ? FocusModeEnum.None : FocusModeEnum.All;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        FocusEntered += QueueRedraw;
        FocusExited += QueueRedraw;
        MouseEntered += QueueRedraw;
        MouseExited += QueueRedraw;
    }

    private float NumberWidth => _textSize * 3.3f;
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
            var thickness = isOn ? pointedAt ? _step * 0.27f + 1 : _step * 0.2f + 1 : 1.5f;
            DrawRect(new Rect2(i * _step, middle - thickness / 2, _step * 0.87f, thickness), isOn ? _color : _faint);
        }
        var text = _setting.Choice == 0 ? "Aus" : _setting.Options[_setting.Choice];
        DrawString(MenuStyle.Regular, new Vector2(Steps * _step, middle + _textSize / 3f), text, HorizontalAlignment.Right,
            NumberWidth, _textSize, pointedAt ? _color : _faint);
    }

    /// <summary>Left of the first dash is silence.</summary>
    private int StepAt(float x) => Mathf.CeilToInt((x + 1) / _step);
}
