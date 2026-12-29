using Godot;

namespace Bounding.Game;

/// <summary>What a click does while a place is being chosen, and why it may not be this one. It stands above the plate of the squads.</summary>
public partial class ClickHint : CanvasLayer
{
    private readonly Label _hint = MenuStyle.Text("", 16, MenuStyle.Light);
    private readonly Label _problem = MenuStyle.Text("", 15, MenuStyle.Alarm);

    public ClickHint()
    {
        Layer = 1;
        Visible = false;
        var lines = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        lines.AddThemeConstantOverride("separation", 2);
        foreach (var label in new[] { _problem, _hint })
        {
            label.LabelSettings.Font = MenuStyle.Bold;
            label.HorizontalAlignment = HorizontalAlignment.Center;
            lines.AddChild(label);
        }
        var plate = new HudPlate(16, 8) { MouseFilter = Control.MouseFilterEnum.Ignore };
        plate.AddChild(lines);
        AddChild(plate);
        plate.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterBottom);
        plate.GrowHorizontal = Control.GrowDirection.Both;
        plate.GrowVertical = Control.GrowDirection.Begin;
        plate.OffsetBottom = plate.OffsetTop = -190;
        Plate = plate;
    }

    private HudPlate Plate { get; }

    public void Say(string hint, string problem = "")
    {
        if (_hint.Text == hint && _problem.Text == problem && Visible) return;
        Visible = true;
        (_hint.Text, _problem.Text) = (hint, problem);
        _problem.Visible = problem.Length > 0;
        Plate.ResetSize();
    }
}
