using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Flat overlay: selection, formation, controls and the selection box.</summary>
public partial class Hud : CanvasLayer
{
    private readonly Label _selection = new();
    private readonly Label _paused = new() { Text = "Pause", Visible = false };
    private readonly Label _framesPerSecond = new();
    private readonly Panel _box = new() { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };

    public override void _Ready()
    {
        AddPanel(_selection, Control.LayoutPreset.BottomLeft);
        AddPanel(new Label
        {
            Text = "Linksklick oder Rahmen: auswählen\nRechtsklick: gehen, doppelt: laufen\nAlt+Rechtsklick: schleichen\nRechts ziehen: Blickrichtung\n"
                + "F: Formation   X: Halt   P: Pause\nStrg+1–9: Gruppe speichern\nWASD, Q/E, Mausrad: Kamera",
            LabelSettings = new LabelSettings { FontSize = 14, FontColor = new Color("c9cdc6") },
        }, Control.LayoutPreset.BottomRight);
        AddPanel(_framesPerSecond, Control.LayoutPreset.TopRight);

        _paused.LabelSettings = new LabelSettings { FontSize = 40, OutlineSize = 10, OutlineColor = Colors.Black };
        AddChild(_paused);
        _paused.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterTop, margin: 60);

        _box.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color("5fa8e8", 0.15f),
            BorderColor = new Color("5fa8e8"),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
        });
        AddChild(_box);
    }

    public override void _Process(double delta) => _framesPerSecond.Text = $"{Engine.GetFramesPerSecond():0} Bilder/s";

    public void ShowPaused(bool paused) => _paused.Visible = paused;

    public void ShowBox(Rect2? box)
    {
        _box.Visible = box.HasValue;
        if (box is not { } rect) return;
        _box.Position = rect.Position;
        _box.Size = rect.Size;
    }

    public void ShowSelection(IReadOnlyCollection<SquadType> squads, Formation formation)
    {
        var lines = squads.GroupBy(type => type).OrderBy(group => group.Key)
            .Select(group => $"{group.Count()} × {ArmyView.TypeName(group.Key)}")
            .DefaultIfEmpty("Kein Trupp ausgewählt");
        var name = formation switch
        {
            Formation.Wedge => "Keil",
            Formation.Line => "Linie",
            _ => "Reihe",
        };
        _selection.Text = string.Join("\n", lines) + $"\nFormation: {name}";
    }

    private void AddPanel(Label content, Control.LayoutPreset place)
    {
        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color("14181a", 0.78f),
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
