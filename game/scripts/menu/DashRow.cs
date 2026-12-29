using System;
using Godot;

namespace Bounding.Game;

/// <summary>A volume or a number of things as a row of dashes. Click, drag or arrow keys change it, the mouse wheel too for a volume.</summary>
public partial class DashRow : Control
{
    private readonly Setting _setting;
    private readonly Action<int> _pick;
    private readonly Func<int>? _most;
    private readonly string _nothing;
    private readonly float _widestStep;
    private readonly float _width;
    private readonly int _textSize;
    private readonly Color _color;
    private readonly Color _faint;

    /// <param name="isSmall">For the overlay of the battle: white, and the arrow keys stay with the camera.</param>
    /// <param name="most">The highest choice at the moment, where that depends on other settings.</param>
    /// <param name="nothing">What stands there instead of the first option.</param>
    public DashRow(Setting setting, Action<int> pick, bool isSmall = false, Func<int>? most = null, string nothing = "Aus")
    {
        (_setting, _pick, _most, _nothing) = (setting, pick, most, nothing);
        (_widestStep, _textSize) = isSmall ? (9, 13) : (21, 16);
        (_color, _faint) = isSmall ? (MenuStyle.Light, new Color(MenuStyle.Light, 0.4f)) : (MenuStyle.Amber, new Color(MenuStyle.Light, 0.4f));
        _width = 10 * _widestStep;
        CustomMinimumSize = new Vector2(_width + NumberWidth + (isSmall ? 0 : 14), 1.9f * _textSize);
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        if (isSmall) this.Explain(setting.Help);
        FocusMode = isSmall ? FocusModeEnum.None : FocusModeEnum.All;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        FocusEntered += QueueRedraw;
        FocusExited += QueueRedraw;
        MouseEntered += QueueRedraw;
        MouseExited += QueueRedraw;
    }

    private float NumberWidth => _textSize * 3.3f;
    /// <summary>Numbers stand in a long list, where the wheel has to scroll.</summary>
    private bool LeavesWheel => _most is not null;

    private int Steps => _most?.Invoke() ?? _setting.Options.Count - 1;
    private float Step => Mathf.Min(_widestStep, _width / Mathf.Max(1, Steps));

    /// <summary>Few dashes stand on the right, beside the number.</summary>
    private float Left => _width - Steps * Step;

    public override void _GuiInput(InputEvent input)
    {
        var wanted = input switch
        {
            InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click => StepAt(click.Position.X),
            InputEventMouseMotion motion when (motion.ButtonMask & MouseButtonMask.Left) != 0 => StepAt(motion.Position.X),
            InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp } when !LeavesWheel => _setting.Choice + 1,
            InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown } when !LeavesWheel => _setting.Choice - 1,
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
            var thickness = isOn ? pointedAt ? _widestStep * 0.27f + 1 : _widestStep * 0.2f + 1 : 1.5f;
            DrawRect(new Rect2(Left + i * Step, middle - thickness / 2, Step * 0.87f, thickness), isOn ? _color : _faint);
        }
        var text = Words.Of(_setting.Choice == 0 ? _nothing : _setting.Options[_setting.Choice]);
        DrawString(MenuStyle.Regular, new Vector2(_width, middle + _textSize / 3f), text, HorizontalAlignment.Right,
            NumberWidth, _textSize, MenuStyle.Light);
    }

    /// <summary>Left of the first dash is nothing.</summary>
    private int StepAt(float x) => Mathf.CeilToInt((x - Left + 1) / Step);
}
