using System;
using Godot;

namespace Bounding.Game;

/// <summary>The alternatives of one setting side by side.</summary>
public partial class ChoiceRow : HBoxContainer
{
    private readonly Setting _setting;

    public ChoiceRow(Setting setting, int size, Action<int> pick, bool isLight = false)
    {
        _setting = setting;
        AddThemeConstantOverride("separation", size * 3 / 2);
        for (var i = 0; i < setting.Options.Count; i++)
        {
            var choice = i;
            AddChild(new ChoiceEntry(setting.Options[i], size, () =>
            {
                pick(choice);
                MarkChoice();
            }, isLight) { SizeFlagsVertical = SizeFlags.ShrinkCenter }.Explain(setting.HelpFor(choice)));
        }
        MarkChoice();
    }

    public void MarkChoice()
    {
        for (var i = 0; i < GetChildCount(); i++) GetChild<ChoiceEntry>(i).Chosen = i == _setting.Choice;
    }
}
