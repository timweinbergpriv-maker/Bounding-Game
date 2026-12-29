using System;
using Godot;

namespace Bounding.Game;

/// <summary>A volume or a number of things as a row of dashes. Click, drag or arrow keys change it, the mouse wheel too for a volume.</summary>
public partial class DashRow : Control
{
    private const float WidestStep = 21;
    private const float Width = 10 * WidestStep;
    private const int TextSize = 16;
    private const float NumberWidth = TextSize * 3.3f;

    private static readonly Color Color = MenuStyle.Amber;
    private static readonly Color Faint = new(MenuStyle.Light, 0.4f);

    private readonly Setting _setting;
    private readonly Action<int> _pick;
    private readonly Func<int>? _most;
    private readonly string _nothing;

    /// <param name="most">The highest choice at the moment, where that depends on other settings.</param>
    /// <param name="nothing">What stands there instead of the first option.</param>
    public DashRow(Setting setting, Action<int> pick, Func<int>? most = null, string nothing = "Aus")
    {
        (_setting, _pick, _most, _nothing) = (setting, pick, most, nothing);
        CustomMinimumSize = new Vector2(Width + NumberWidth + 14, 1.9f * TextSize);
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        FocusMode = FocusModeEnum.All;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        FocusEntered += QueueRedraw;
        FocusExited += QueueRedraw;
        MouseEntered += QueueRedraw;
        MouseExited += QueueRedraw;
    }

    /// <summary>Numbers stand in a long list, where the wheel has to scroll.</summary>
    private bool LeavesWheel => _most is not null;

    private int Steps => _most?.Invoke() ?? _setting.Options.Count - 1;
    private float Step => Mathf.Min(WidestStep, Width / Mathf.Max(1, Steps));

    /// <summary>Few dashes stand on the right, beside the number.</summary>
    private float Left => Width - Steps * Step;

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
            var thickness = isOn ? pointedAt ? WidestStep * 0.27f + 1 : WidestStep * 0.2f + 1 : 1.5f;
            DrawRect(new Rect2(Left + i * Step, middle - thickness / 2, Step * 0.87f, thickness), isOn ? Color : Faint);
        }
        var text = Words.Of(_setting.Choice == 0 ? _nothing : _setting.Options[_setting.Choice]);
        DrawString(MenuStyle.Regular, new Vector2(Width, middle + TextSize / 3f), text, HorizontalAlignment.Right,
            NumberWidth, TextSize, MenuStyle.Light);
    }

    /// <summary>Left of the first dash is nothing.</summary>
    private int StepAt(float x) => Mathf.CeilToInt((x - Left + 1) / Step);
}
