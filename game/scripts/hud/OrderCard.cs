using System;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>The card at the target: how the squads carry out this one order.</summary>
public partial class OrderCard : PanelContainer
{
    private const float DistanceToTarget = 28;

    private readonly VBoxContainer _rows = new();
    private readonly Label _title = MenuStyle.Text("", 16, MenuStyle.FaintLight);
    private Setting _approach = null!;
    private Setting _freedom = null!;
    private Setting _fireRule = null!;
    private Setting _formation = null!;
    private Action<Order>? _give;
    private System.Numerics.Vector2 _target;

    public OrderCard()
    {
        Visible = false;
        AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(MenuStyle.Night, 0.86f),
            ContentMarginLeft = 22,
            ContentMarginRight = 22,
            ContentMarginTop = 14,
            ContentMarginBottom = 16,
        });
        var content = new VBoxContainer();
        content.AddChild(_title);
        content.AddChild(_rows);
        AddChild(content);
    }

    public bool IsOpen => Visible;

    /// <summary>Opens the card next to a point of the screen, filled with the player's defaults.</summary>
    public void Open(Vector2 screen, System.Numerics.Vector2 target, string title, Formation formation, Action<Order> give)
    {
        (_target, _give) = (target, give);
        _title.Text = title;
        _approach = GameSettings.OrderApproach.Copy();
        _freedom = GameSettings.OrderFreedom.Copy();
        _fireRule = GameSettings.OrderFireRule.Copy();
        _formation = new Setting("formation", "Formation", ["Keil", "Linie", "Reihe"], (int)formation);

        foreach (var row in _rows.GetChildren())
        {
            _rows.RemoveChild(row);
            row.QueueFree();
        }
        foreach (var setting in new[] { _approach, _freedom, _fireRule, _formation }) AddRow(setting);
        AddButtons();

        Visible = true;
        ResetSize();
        var room = GetViewportRect().Size - Size - new Vector2(16, 16);
        // Beside the target, not on it: to the left when there is no room on the right.
        var x = screen.X + DistanceToTarget > room.X ? screen.X - DistanceToTarget - Size.X : screen.X + DistanceToTarget;
        Position = new Vector2(x, screen.Y - 40).Clamp(new Vector2(16, 16), room);
    }

    public void Close()
    {
        Visible = false;
        _give = null;
    }

    public override void _Input(InputEvent input)
    {
        if (!Visible) return;
        if (input.IsActionPressed("ui_cancel")) Close();
        else if (input is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Enter or Key.KpEnter }) Give();
        else return;
        GetViewport().SetInputAsHandled();
    }

    private void Give()
    {
        var give = _give;
        Close();
        give?.Invoke(new Order(_target, null,
            _formation.Pick(Formation.Wedge, Formation.Line, Formation.Column),
            ApproachOf(_approach), FreedomOf(_freedom), FireRuleOf(_fireRule)));
    }

    public static Approach ApproachOf(Setting setting) => setting.Pick(Approach.Fast, Approach.Careful, Approach.Stealthy);
    public static Freedom FreedomOf(Setting setting) => setting.Pick(Freedom.Tight, Freedom.Normal, Freedom.Free);
    public static FireRule FireRuleOf(Setting setting) =>
        setting.Pick(FireRule.Free, FireRule.OnSight, FireRule.ReturnFire, FireRule.Hold);

    private void AddRow(Setting setting)
    {
        var row = new HBoxContainer();
        var name = MenuStyle.Text(setting.Label, 16, MenuStyle.FaintLight);
        name.CustomMinimumSize = new Vector2(110, 0);
        name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(name);
        row.AddChild(WithoutFocus(new ChoiceRow(setting, 16, choice => setting.Choice = choice, isLight: true)));
        _rows.AddChild(row);
    }

    private void AddButtons()
    {
        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
        row.AddThemeConstantOverride("separation", 30);
        row.AddChild(new ChoiceEntry("Abbrechen", 16, Close, isLight: true));
        var give = new Button { Text = "Befehl geben", MouseDefaultCursorShape = CursorShape.PointingHand };
        foreach (var (state, color) in new[] { ("normal", MenuStyle.Light), ("hover", MenuStyle.Paper), ("pressed", MenuStyle.FaintLight) })
        {
            give.AddThemeStyleboxOverride(state, new StyleBoxFlat
            {
                BgColor = color, ContentMarginLeft = 18, ContentMarginRight = 18, ContentMarginTop = 6, ContentMarginBottom = 6,
            });
        }
        foreach (var state in new[] { "font_color", "font_hover_color", "font_pressed_color" }) give.AddThemeColorOverride(state, MenuStyle.Ink);
        give.AddThemeFontOverride("font", MenuStyle.Bold);
        give.AddThemeFontSizeOverride("font_size", 16);
        give.Pressed += Give;
        row.AddChild(give);
        _rows.AddChild(new Control { CustomMinimumSize = new Vector2(0, 6) });
        _rows.AddChild(WithoutFocus(row));
    }

    /// <summary>The arrow keys belong to the camera during a battle.</summary>
    private static Control WithoutFocus(Control row)
    {
        foreach (var child in row.GetChildren())
            if (child is Button button) button.FocusMode = FocusModeEnum.None;
        return row;
    }
}
