using System.Linq;
using Godot;

namespace Bounding.Game;

/// <summary>Explains the setting under the mouse or with the focus: what it is about and what each alternative means.</summary>
public partial class HelpPane : VBoxContainer
{
    private Setting? _setting;
    private int _choice = -1;

    public HelpPane()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", 10);
    }

    public void Show(Setting setting)
    {
        if (_setting == setting && _choice == setting.Choice) return;
        (_setting, _choice) = (setting, setting.Choice);
        Show(setting.Label, setting.Help);
        if (setting == GameSettings.OwnColor || setting == GameSettings.EnemyColor) AddChild(new SideSample());
        if (setting == GameSettings.Quality) AddChild(Paragraph(Words.Of($"Vorschlag für diesen Rechner: {setting.Options[PictureQuality.Suggested]}"), MenuStyle.FaintLight));
        // Where the alternatives explain themselves there is nothing more to say.
        if (Enumerable.Range(0, setting.Options.Count).All(option => setting.HelpFor(option) == setting.Help)) return;
        AddChild(MenuStyle.Rule());
        AddChild(MenuStyle.Caption(setting.Options[_choice], 15, MenuStyle.Amber));
        AddChild(Paragraph(setting.HelpFor(_choice), MenuStyle.Light));
    }

    public void Show(string title, string help)
    {
        foreach (var child in GetChildren())
        {
            RemoveChild(child);
            child.QueueFree();
        }
        var name = MenuStyle.Text(title, 28, MenuStyle.Light);
        name.LabelSettings.Font = MenuStyle.Bold;
        name.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        AddChild(name);
        AddChild(Paragraph(help, MenuStyle.FaintLight));
    }

    /// <summary>Follows a setting that has just been changed.</summary>
    public void Refresh()
    {
        if (_setting is { } setting) Show(setting);
    }

    private static Label Paragraph(string text, Color color)
    {
        var label = MenuStyle.Text(text, 17, color);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        return label;
    }
}
