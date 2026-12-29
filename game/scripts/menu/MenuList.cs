using Godot;

namespace Bounding.Game;

/// <summary>The entries of a main menu, one below the other. What is hidden leaves no gap.</summary>
public partial class MenuList : VBoxContainer
{
    public MenuList()
    {
        // Only the entries catch the mouse, not the empty space beside them.
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", 7);
    }

    public MenuEntry Add(string text, string help, System.Action pressed, string note = "", bool isMain = false)
    {
        var entry = new MenuEntry(text, pressed, note, isMain).Explain(help);
        AddChild(entry);
        return entry;
    }

    /// <summary>What follows stands at the lower end of the list.</summary>
    public void AddSpace() => AddChild(new Control { SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
}
