using Godot;

namespace Bounding.Game;

/// <summary>First screen of the game: picture, name and main menu.</summary>
public partial class TitleScreen : Control
{
    public const string Scene = "res://scenes/Title.tscn";

    private readonly Control _front = new() { MouseFilter = MouseFilterEnum.Ignore };
    private MenuEntry _settings = null!;

    public override void _Ready()
    {
        GameSettings.Load(GetWindow());

        var picture = new TextureRect
        {
            Texture = GD.Load<Texture2D>("res://ui/title.jpg"),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
        };
        AddChild(picture);
        picture.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        AddChild(_front);
        _front.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        // Haze on the left keeps the text readable without a box.
        var haze = new TextureRect
        {
            Texture = new GradientTexture2D
            {
                Gradient = new Gradient
                {
                    Offsets = [0, 0.45f, 1],
                    Colors = [new Color(MenuStyle.Paper, 0.86f), new Color(MenuStyle.Paper, 0.72f), new Color(MenuStyle.Paper, 0)],
                },
            },
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
        };
        _front.AddChild(haze);
        haze.SetAnchorsAndOffsetsPreset(LayoutPreset.LeftWide);
        haze.OffsetRight = 917;

        _front.AddChild(new Heading("BOUNDING", 208, MenuStyle.Ink) { Position = new Vector2(80, 54) });

        var menu = new VBoxContainer { Position = new Vector2(83, 350) };
        menu.AddThemeConstantOverride("separation", 8);
        _front.AddChild(menu);
        var battle = Entry("Gefecht", () => GetTree().ChangeSceneToFile(Main.Scene));
        _settings = Entry("Einstellungen", OpenSettings);
        menu.AddChild(battle);
        menu.AddChild(Entry("Mehrspieler", null));
        menu.AddChild(Entry("Übungsplatz", null));
        menu.AddChild(Entry("Aufzeichnungen", null));
        menu.AddChild(_settings);
        menu.AddChild(Entry("Beenden", () => GetTree().Quit()));
        battle.GrabFocus();
    }

    private static MenuEntry Entry(string text, System.Action? pressed) =>
        new(text, MenuStyle.Ink, new Color(MenuStyle.Ink, 0.5f), pressed);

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
