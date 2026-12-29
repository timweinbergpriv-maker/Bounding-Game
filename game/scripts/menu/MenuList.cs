using System.Collections.Generic;
using Godot;

namespace Bounding.Game;

/// <summary>
/// The entries of a main menu, one below the other. When they need more height than there is, they become
/// smaller and move closer together, and when even that is not enough the list scrolls. The last entry is the
/// way out and stays in sight all the same.
/// </summary>
public partial class MenuList : VBoxContainer
{
    private const int LargestText = 28;
    private const int SmallestText = 20;
    private const int WidestGap = 8;
    private const int Width = 560;
    private const int SpaceBelow = 40;

    private readonly ScrollContainer _scroll = new();
    private readonly VBoxContainer _content = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill };
    private readonly List<MenuEntry> _entries = [];
    private readonly Vector2 _corner;
    private MenuEntry? _last;

    public MenuList(Vector2 corner, Color color)
    {
        _corner = corner;
        _scroll.HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled;
        _scroll.FollowFocus = true;
        // Only the entries catch the mouse, not the empty space beside them.
        MouseFilter = _scroll.MouseFilter = _content.MouseFilter = MouseFilterEnum.Ignore;
        MenuStyle.MakePlain(_scroll.GetVScrollBar(), color);
        AddChild(_scroll);
        _scroll.AddChild(_content);
        Resized += Arrange;
    }

    public override void _Ready()
    {
        SetAnchorsPreset(LayoutPreset.LeftWide);
        OffsetLeft = _corner.X;
        OffsetTop = _corner.Y;
        OffsetRight = _corner.X + Width;
        OffsetBottom = -SpaceBelow;
        Arrange();
    }

    public void Add(MenuEntry entry)
    {
        _entries.Add(entry);
        _content.AddChild(entry);
        Arrange();
    }

    /// <summary>Adds the entry that never scrolls out of sight.</summary>
    public void AddLast(MenuEntry entry)
    {
        AddChild(_last = entry);
        Arrange();
    }

    private void Arrange()
    {
        if (!IsInsideTree() || _entries.Count == 0) return;
        var size = LargestText;
        while (size > SmallestText && HeightWith(size) + LastWith(size) > Size.Y) size--;
        foreach (var entry in _entries) entry.TextSize = size;
        if (_last is not null) _last.TextSize = size;
        _content.AddThemeConstantOverride("separation", GapWith(size));
        AddThemeConstantOverride("separation", GapWith(size));
        _scroll.CustomMinimumSize = new Vector2(0, Mathf.Max(0, Mathf.Min(HeightWith(size), Size.Y - LastWith(size))));
    }

    private float HeightWith(int size) => _entries.Count * (MenuEntry.HeightWith(size) + GapWith(size)) - GapWith(size);

    private float LastWith(int size) => _last is null ? 0 : MenuEntry.HeightWith(size) + GapWith(size);

    private static int GapWith(int size) => WidestGap * (size - SmallestText) / (LargestText - SmallestText);
}
