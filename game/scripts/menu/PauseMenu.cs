using Godot;

namespace Bounding.Game;

/// <summary>
/// Menu over a running match. While it is open the whole match stands still, unless others
/// play in it: then only this player's view waits and the match goes on.
/// </summary>
public partial class PauseMenu(bool matchGoesOn = false) : CanvasLayer
{
    private readonly Control _front = new();
    private MenuEntry _continue = null!;
    private MenuEntry _settings = null!;

    public override void _Ready()
    {
        Layer = 10;
        ProcessMode = ProcessModeEnum.Always;
        Visible = false;

        AddChild(_front);
        _front.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var shade = new ColorRect { Color = new Color(MenuStyle.Night, 0.72f), MouseFilter = Control.MouseFilterEnum.Ignore };
        _front.AddChild(shade);
        shade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        _front.AddChild(new Heading(matchGoesOn ? "Menü" : "Pause", 150, MenuStyle.Light) { Position = new Vector2(80, 120) });
        var menu = new VBoxContainer { Position = new Vector2(83, 350) };
        menu.AddThemeConstantOverride("separation", 8);
        _front.AddChild(menu);
        _continue = Entry("Weiter", Close);
        _settings = Entry("Einstellungen", OpenSettings);
        menu.AddChild(_continue);
        menu.AddChild(_settings);
        if (!matchGoesOn) menu.AddChild(EndsMatch("Neu beginnen", () => GetTree().ReloadCurrentScene()));
        menu.AddChild(EndsMatch("Zum Titelbildschirm", () => GetTree().ChangeSceneToFile(TitleScreen.Scene)));
    }

    public override void _Notification(int what)
    {
        // Leaving the window would stop nothing in a match with others, so the menu stays away.
        if (what == NotificationApplicationFocusOut && IsNodeReady() && !Visible && !matchGoesOn && GameSettings.PauseInBackground.Pick(true, false)) Open();
    }

    public override void _UnhandledInput(InputEvent input)
    {
        if (!input.IsActionPressed("ui_cancel")) return;
        GetViewport().SetInputAsHandled();
        if (Visible) Close();
        else Open();
    }

    private void Open()
    {
        Visible = true;
        GetTree().Paused = true;
        _continue.GrabFocus();
    }

    private void Close()
    {
        Visible = false;
        GetTree().Paused = false;
    }

    private static MenuEntry Entry(string text, System.Action pressed) =>
        new(text, MenuStyle.Light, MenuStyle.FaintLight, pressed);

    /// <summary>Matches cannot be saved yet, so ending one takes a second click.</summary>
    private MenuEntry EndsMatch(string text, System.Action end)
    {
        MenuEntry entry = null!;
        var asked = false;
        entry = Entry(text, () =>
        {
            if (!asked)
            {
                asked = true;
                entry.Text = $"{text}? Das Gefecht geht verloren.";
                return;
            }
            GetTree().Paused = false;
            end();
        });
        entry.FocusExited += () =>
        {
            asked = false;
            entry.Text = text;
        };
        return entry;
    }

    private void OpenSettings()
    {
        _front.Hide();
        SettingsScreen screen = null!;
        screen = new SettingsScreen(() =>
        {
            screen.QueueFree();
            _front.Show();
            _settings.GrabFocus();
        });
        AddChild(screen);
    }
}
