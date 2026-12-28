using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Flat overlay: the selected squads and their men, controls and the selection box.</summary>
public partial class Hud(IGameSession session, ArmyView army) : CanvasLayer
{
    private const double SecondsBetweenUpdates = 0.2;

    private static readonly Color Ink = new("2f332d");
    private static readonly Color Quiet = new("6b6e64");
    private static readonly Color Warning = new("a8660f");
    private static readonly Color Alarm = new("a0362a");

    private readonly Label _title = new();
    private readonly GridContainer _table = new() { Columns = 4 };
    private readonly Label _paused = new() { Text = "Pause", Visible = false };
    private readonly Label _framesPerSecond = new();
    private readonly Panel _box = new() { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
    private double _untilUpdate;

    public Formation Formation { get; set; } = Formation.Wedge;

    public override void _Ready()
    {
        var selection = new VBoxContainer();
        _title.LabelSettings = Letters(16, Ink);
        _table.AddThemeConstantOverride("h_separation", 18);
        _table.AddThemeConstantOverride("v_separation", 1);
        selection.AddChild(_title);
        selection.AddChild(_table);
        AddPanel(selection, Control.LayoutPreset.BottomLeft);
        AddPanel(new Label
        {
            Text = "Linksklick oder Rahmen: auswählen\nRechtsklick: gehen, doppelt: laufen\nAlt+Rechtsklick: schleichen\nRechts ziehen: Blickrichtung\n"
                + "F: Formation   X: Halt   P: Pause\nStrg+1–9: Gruppe speichern\nWASD oder Mausrad gedrückt: Kamera schieben\nQ/E: Vierteldrehung, mit Umschalt frei\nMausrad: Zoom",
            LabelSettings = Letters(14, Quiet),
        }, Control.LayoutPreset.BottomRight);
        _framesPerSecond.LabelSettings = Letters(14, Quiet);
        AddPanel(_framesPerSecond, Control.LayoutPreset.TopRight);

        _paused.LabelSettings = new LabelSettings { FontSize = 40, FontColor = Ink, OutlineSize = 10, OutlineColor = new Color("f1ede3") };
        AddChild(_paused);
        _paused.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterTop, margin: 60);

        _box.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color("4f94cf", 0.15f),
            BorderColor = new Color("4f94cf"),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
        });
        AddChild(_box);
    }

    public override void _Process(double delta)
    {
        _framesPerSecond.Text = $"{Engine.GetFramesPerSecond():0} Bilder/s";
        _untilUpdate -= delta;
        if (_untilUpdate <= 0) Refresh();
    }

    public void ShowPaused(bool paused) => _paused.Visible = paused;

    public void ShowBox(Rect2? box)
    {
        _box.Visible = box.HasValue;
        if (box is not { } rect) return;
        _box.Position = rect.Position;
        _box.Size = rect.Size;
    }

    /// <summary>Shows the present selection: one squad man by man, several with a line each.</summary>
    public void Refresh()
    {
        _untilUpdate = SecondsBetweenUpdates;
        foreach (var cell in _table.GetChildren())
        {
            _table.RemoveChild(cell);
            cell.QueueFree();
        }
        var formation = Formation switch
        {
            Formation.Wedge => "Keil",
            Formation.Line => "Linie",
            _ => "Reihe",
        };
        var squads = session.Current.Squads.Where(squad => army.Selected.Contains(squad.Id)).ToList();
        _title.Text = squads.Count switch
        {
            0 => $"Kein Trupp ausgewählt   Formation: {formation}",
            1 => $"{ArmyView.TypeName(squads[0].Type)}   Formation: {formation}",
            _ => $"{squads.Count} Trupps   Formation: {formation}",
        };
        var men = session.Current.Soldiers.Where(man => man.Details is not null).ToLookup(man => man.SquadId);
        if (squads.Count == 1)
        {
            foreach (var (man, number) in men[squads[0].Id].Select((man, index) => (man, index + 1))) AddMan(man, number);
            return;
        }
        foreach (var squad in squads)
        {
            var all = men[squad.Id].ToList();
            AddRow(squad.Trouble is null ? Ink : Alarm, ArmyView.TypeName(squad.Type),
                $"{all.Count(man => man.Wound < Wound.Critical)} von {all.Count}", squad.Trouble ?? "Einsatzbereit", "");
        }
    }

    private void AddMan(SoldierState man, int number)
    {
        var details = man.Details!;
        var name = man.Weapon == WeaponType.MachineGun ? $"{number} MG" : $"{number} Gewehr";
        var (condition, color) = Describe(man, details);
        if (man.Wound >= Wound.Critical)
        {
            AddRow(color, name, condition, "", "");
            return;
        }
        AddRow(color, name, condition, $"{details.Rounds} Schuss, {details.SpareMagazines} Magazine", details.Doing ?? "");
    }

    private static (string Text, Color Color) Describe(SoldierState man, SoldierDetails details)
    {
        switch (man.Wound)
        {
            case Wound.Dead: return ("Gefallen", Quiet);
            case Wound.Critical: return ("Bewusstlos", Alarm);
        }
        var (text, color) = (details.Spirit, details.Pressure) switch
        {
            (Spirit.Broken, _) => ("Gebrochen", Alarm),
            (_, Pressure.Paralysed) => ("Gelähmt", Alarm),
            (_, Pressure.Pinned) => ("Niedergehalten", Warning),
            (Spirit.Wavering, _) => ("Wankt", Warning),
            (_, Pressure.Pressed) => ("Unter Druck", Warning),
            _ => ("Ruhig", Ink),
        };
        return man.Wound switch
        {
            Wound.Severe => ($"{text}, schwer verwundet" + (details.IsBleeding ? ", blutet" : ""), Alarm),
            Wound.Light => ($"{text}, leicht verwundet", color == Ink ? Warning : color),
            _ => (text, color),
        };
    }

    private void AddRow(Color color, params string[] texts)
    {
        foreach (var text in texts) _table.AddChild(new Label { Text = text, LabelSettings = Letters(14, color) });
    }

    private static LabelSettings Letters(int size, Color color) => new() { FontSize = size, FontColor = color };

    private void AddPanel(Control content, Control.LayoutPreset place)
    {
        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        content.MouseFilter = Control.MouseFilterEnum.Ignore;
        panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color("f1ede3", 0.9f),
            ContentMarginLeft = 14,
            ContentMarginRight = 14,
            ContentMarginTop = 10,
            ContentMarginBottom = 10,
            CornerRadiusTopLeft = 4,
            CornerRadiusTopRight = 4,
            CornerRadiusBottomLeft = 4,
            CornerRadiusBottomRight = 4,
        });
        panel.AddChild(content);
        AddChild(panel);
        panel.SetAnchorsAndOffsetsPreset(place, margin: 16);
        panel.GrowHorizontal = place is Control.LayoutPreset.BottomLeft ? Control.GrowDirection.End : Control.GrowDirection.Begin;
        panel.GrowVertical = place is Control.LayoutPreset.TopRight ? Control.GrowDirection.End : Control.GrowDirection.Begin;
    }
}
