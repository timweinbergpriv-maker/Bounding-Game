using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>One goal with a box in front that is ticked when it is met.</summary>
public partial class GoalLine : HBoxContainer
{
    private const float BoxSize = 13;

    private readonly Control _box = new() { CustomMinimumSize = new Vector2(BoxSize + 6, 0), MouseFilter = MouseFilterEnum.Ignore };
    private readonly Label _text;
    private GoalState _state;

    public GoalLine(Goal goal, float width)
    {
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", 8);
        _text = MenuStyle.BattleText(goal.IsOptional ? Words.Of($"{GuideText.Fill(goal.Text)} (freiwillig)") : GuideText.Fill(goal.Text), 17, MenuStyle.Light, bold: true);
        _text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _text.CustomMinimumSize = new Vector2(width - BoxSize - 14, 0);
        AddChild(_box);
        AddChild(_text);
        _box.Draw += DrawBox;
    }

    public GoalState State
    {
        set
        {
            if (value == _state) return;
            _state = value;
            _text.Modulate = new Color(1, 1, 1, value == GoalState.Open ? 1 : 0.65f);
            _box.QueueRedraw();
        }
    }

    private void DrawBox()
    {
        var box = new Rect2(1, 5, BoxSize, BoxSize);
        _box.DrawRect(box, MenuStyle.Light, false, 1.5f);
        var centre = box.GetCenter();
        if (_state == GoalState.Met)
            _box.DrawPolyline([centre + new Vector2(-4, 0), centre + new Vector2(-1, 4), centre + new Vector2(8, -8)], MenuStyle.Light, 2.5f, true);
        else if (_state == GoalState.Failed)
            _box.DrawLine(centre + new Vector2(-4, 0), centre + new Vector2(4, 0), MenuStyle.Alarm, 2.5f, true);
    }
}
