using System;
using Godot;

namespace Bounding.Game;

/// <summary>The alternatives of one setting side by side in a common frame, all of the same width.</summary>
public partial class ChoiceRow : PanelContainer
{
    private readonly Setting _setting;
    private readonly HBoxContainer _entries = new();

    public ChoiceRow(Setting setting, int size, Action<int> pick)
    {
        _setting = setting;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        AddThemeStyleboxOverride("panel", MenuStyle.Plate(Colors.Transparent, MenuStyle.Line, 1, 1));
        _entries.AddThemeConstantOverride("separation", 1);
        AddChild(_entries);
        for (var i = 0; i < setting.Options.Count; i++)
        {
            var choice = i;
            _entries.AddChild(new ChoiceEntry(setting.Options[i], size, () =>
            {
                pick(choice);
                MarkChoice();
            }, ButtonLook.Segment) { SizeFlagsHorizontal = SizeFlags.ExpandFill }.Explain(setting.HelpFor(choice)));
        }
        MarkChoice();
    }

    /// <summary>In a battle the arrow keys belong to the camera.</summary>
    public ChoiceRow WithoutFocus()
    {
        foreach (var entry in _entries.GetChildren()) ((ChoiceEntry)entry).FocusMode = FocusModeEnum.None;
        return this;
    }

    public void MarkChoice()
    {
        for (var i = 0; i < _entries.GetChildCount(); i++) _entries.GetChild<ChoiceEntry>(i).Chosen = i == _setting.Choice;
    }
}
