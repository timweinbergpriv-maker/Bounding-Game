using System;
using System.Collections.Generic;
using Godot;

namespace Bounding.Game;

/// <summary>How the camera moves, all keys and the mouse gestures. A click on a key waits for the new one.</summary>
/// <param name="say">Shows the player a sentence, such as which shortcut has lost its key.</param>
public partial class KeyList(Action<string> say) : VBoxContainer
{
    /// <summary>What the mouse does is fixed.</summary>
    private static readonly (string Label, string Gesture)[] Mouse =
    [
        ("Trupp auswählen", "Linksklick"),
        ("Mehrere Trupps auswählen", "Mit links einen Rahmen ziehen"),
        ("Trupp zur Auswahl hinzufügen", "Umschalt + Linksklick"),
        ("Vorrücken", "Rechtsklick"),
        ("Vorrücken und Blickrichtung festlegen", "Mit rechts klicken und ziehen"),
        ("Schnell vorrücken", "Doppelklick rechts"),
        ("Schleichen", "Alt + Rechtsklick"),
        ("Befehl hinten anhängen", "Umschalt + Befehl geben"),
        ("Befehlskarte öffnen", "Rechte Maustaste halten"),
        ("Kamera verschieben", "Mausrad drücken und ziehen"),
        ("Zoomen", "Mausrad drehen"),
    ];

    private readonly Dictionary<Shortcut, ChoiceEntry> _keys = [];
    private readonly List<Stepper> _steppers = [];
    private Shortcut? _waiting;

    public override void _Ready()
    {
        AddThemeConstantOverride("separation", 3);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        AddGroup("Kamera");
        foreach (var setting in GameSettings.Camera)
        {
            var stepper = new Stepper(setting, choice => GameSettings.Change(GetWindow(), setting, choice));
            _steppers.Add(stepper);
            AddRow(setting.Label, stepper).Explain(setting.Help);
        }
        foreach (var (name, shortcuts) in Controls.Groups)
        {
            AddGroup(name);
            foreach (var shortcut in shortcuts)
            {
                var key = new ChoiceEntry("", 16, () => Wait(shortcut)).Explain("Klicken und dann die neue Taste drücken.");
                // Wide enough to hit, even with a single letter on it.
                key.CustomMinimumSize = new Vector2(210, 0);
                _keys[shortcut] = key;
                AddRow(shortcut.Label, key).Explain(shortcut.Help);
            }
        }
        AddGroup("Maus und feste Tasten");
        foreach (var (label, gesture) in Mouse) AddRow(label, MenuStyle.Text(gesture, 17, MenuStyle.FaintLight));
        AddRow("Menü öffnen", MenuStyle.Text("Esc", 17, MenuStyle.FaintLight));
        ShowKeys();
    }

    public override void _Input(InputEvent input)
    {
        if (_waiting is not { } shortcut) return;
        if (input is InputEventMouseButton { Pressed: true })
        {
            _waiting = null;
            ShowKeys();
            say("");
            return;
        }
        if (input is not InputEventKey { Pressed: true, Echo: false } press) return;
        GetViewport().SetInputAsHandled();
        var key = press.PhysicalKeycode;
        if (key != Key.Escape && !Controls.IsAllowed(key))
        {
            say("Diese Taste ist fest vergeben. Bitte drück eine andere, oder Esc zum Abbrechen.");
            return;
        }
        _waiting = null;
        say("");
        if (key != Key.Escape && Controls.Assign(shortcut, key) is { } loser)
            say(Words.Of($"{shortcut.KeyName} war mit „{loser.Label}“ belegt. „{loser.Label}“ liegt jetzt auf {loser.KeyName}."));
        GameSettings.Keep();
        ShowKeys();
    }

    public void ShowKeys()
    {
        foreach (var stepper in _steppers) stepper.QueueRedraw();
        foreach (var (shortcut, entry) in _keys)
        {
            entry.Text = shortcut == _waiting ? "Neue Taste drücken …" : shortcut.KeyName;
            entry.Chosen = shortcut == _waiting;
            if (shortcut.Key == Key.None && shortcut != _waiting) entry.AddThemeColorOverride("font_color", MenuStyle.Alarm);
        }
    }

    private void Wait(Shortcut shortcut)
    {
        _waiting = shortcut;
        ShowKeys();
        say(Words.Of($"Neue Taste für „{shortcut.Label}“ drücken, oder Esc zum Abbrechen."));
    }

    private void AddGroup(string name)
    {
        var title = MenuStyle.Caption(name);
        title.CustomMinimumSize = new Vector2(0, GetChildCount() == 0 ? 28 : 46);
        title.VerticalAlignment = VerticalAlignment.Bottom;
        AddChild(title);
    }

    private PanelContainer AddRow(string label, Control content)
    {
        var plate = new PanelContainer { CustomMinimumSize = new Vector2(0, 40) };
        plate.AddThemeStyleboxOverride("panel", MenuStyle.Plate(MenuStyle.Row, across: 16));
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        var name = MenuStyle.Text(label, 17, MenuStyle.Light);
        name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        content.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(name);
        row.AddChild(content);
        plate.AddChild(row);
        AddChild(plate);
        return plate;
    }
}
