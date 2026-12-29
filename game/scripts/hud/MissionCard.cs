using System;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>What the player can do with a mission that stands on the map.</summary>
public enum MissionDeed
{
    Move,
    Redraw,
    Turn,
    Remove,
}

/// <summary>The card next to a mission on the map: how it is going, and the ways to change or end it.</summary>
public partial class MissionCard : PanelContainer
{
    private const float DistanceToHandle = 26;

    private readonly Label _title = MenuStyle.Text("", 18, MenuStyle.Light);
    private readonly Label _state = MenuStyle.Text("", 16, MenuStyle.FaintLight);
    private readonly HBoxContainer _deeds = new();
    private Action<MissionDeed>? _act;

    public MissionCard()
    {
        Visible = false;
        AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(MenuStyle.Night, 0.86f),
            ContentMarginLeft = 22,
            ContentMarginRight = 22,
            ContentMarginTop = 14,
            ContentMarginBottom = 12,
        });
        _title.AddThemeFontOverride("font", MenuStyle.Bold);
        _deeds.AddThemeConstantOverride("separation", 22);
        var content = new VBoxContainer();
        content.AddChild(_title);
        content.AddChild(_state);
        content.AddChild(new Control { CustomMinimumSize = new Vector2(0, 4) });
        content.AddChild(_deeds);
        AddChild(content);
    }

    public bool IsOpen => Visible;

    /// <summary>The number of the mission the card is about.</summary>
    public int Key { get; private set; } = -1;

    /// <summary>Opens the card beside a point of the screen.</summary>
    public void Open(Vector2 screen, MissionSketch mission, Action<MissionDeed> act)
    {
        (Key, _act) = (mission.Key, act);
        foreach (var entry in _deeds.GetChildren())
        {
            _deeds.RemoveChild(entry);
            entry.QueueFree();
        }
        Add("Verschieben", MissionDeed.Move, "Klicke danach auf die neue Stelle. Die Trupps ziehen mit dem Auftrag um.");
        Add("Neu zeichnen", MissionDeed.Redraw, "Zeichne den Auftrag noch einmal neu. Die Trupps bleiben dabei.");
        if (mission.Kind == MissionKind.HoldLine)
            Add("Front wenden", MissionDeed.Turn, "Dreht die Linie um. Die Trupps schauen dann zur anderen Seite, die kleinen Striche zeigen wohin.");
        Add("Löschen", MissionDeed.Remove, "Beendet den Auftrag. Die Trupps bleiben stehen und sind wieder frei. Die Taste Entf geht auch.");
        Show(mission);

        Visible = true;
        ResetSize();
        var room = GetViewportRect().Size - Size - new Vector2(16, 16);
        var x = screen.X + DistanceToHandle > room.X ? screen.X - DistanceToHandle - Size.X : screen.X + DistanceToHandle;
        Position = new Vector2(x, screen.Y - Size.Y - 12).Clamp(new Vector2(16, 16), room);
    }

    /// <summary>Brings the text up to date while the card is open.</summary>
    public void Show(MissionSketch mission)
    {
        _title.Text = mission.Name;
        _state.Text = mission.Squads == 0 && !mission.IsWaiting ? mission.Status : mission.Summary;
    }

    public void Close()
    {
        Visible = false;
        _act = null;
        Key = -1;
    }

    public override void _Input(InputEvent input)
    {
        if (!Visible || Controls.AreTaken) return;
        if (input.IsActionPressed("ui_cancel")) Close();
        else if (input is InputEventKey { Pressed: true, Echo: false, Keycode: Godot.Key.Delete }) Do(MissionDeed.Remove);
        else return;
        GetViewport().SetInputAsHandled();
    }

    private void Add(string text, MissionDeed deed, string help)
    {
        var entry = new ChoiceEntry(text, 16, () => Do(deed), isLight: true, isAction: true).Explain(help);
        // The arrow keys belong to the camera during a battle.
        entry.FocusMode = FocusModeEnum.None;
        _deeds.AddChild(entry);
    }

    private void Do(MissionDeed deed)
    {
        var act = _act;
        Close();
        act?.Invoke(deed);
    }
}
