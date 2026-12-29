using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Bounding.Game;

/// <summary>
/// The own squads in the upper left corner. With many of them the lines move closer together, and
/// when even that is not enough the list scrolls, so that it never runs into the radio below it.
/// </summary>
public partial class SquadScroll : ScrollContainer
{
    private const float LineHeight = 25;
    private const float LowestLine = 19;
    private const int BarSpace = 16;

    private readonly VBoxContainer _content = new() { MouseFilter = MouseFilterEnum.Ignore };

    public SquadScroll()
    {
        HorizontalScrollMode = ScrollMode.Disabled;
        MouseFilter = MouseFilterEnum.Ignore;
        _content.AddThemeConstantOverride("separation", 0);
        AddChild(_content);
        MenuStyle.MakePlain(GetVScrollBar(), MenuStyle.Light);
    }

    public void Add(SquadEntry entry) => _content.AddChild(entry);

    /// <param name="listed">The entries that show.</param>
    /// <param name="room">Pixels from the top of the list down to what stands below it.</param>
    public void Arrange(IReadOnlyCollection<SquadEntry> listed, float room)
    {
        var nameWidth = listed.Select(entry => entry.NameWidth).DefaultIfEmpty().Max();
        var height = Mathf.Clamp(Mathf.Floor(room / Mathf.Max(1, listed.Count)), LowestLine, LineHeight);
        foreach (var entry in listed) entry.Align(nameWidth, height);
        var isLong = listed.Count * height > room;
        // Only a list that scrolls keeps the wheel from the camera.
        MouseFilter = isLong ? MouseFilterEnum.Pass : MouseFilterEnum.Ignore;
        VerticalScrollMode = isLong ? ScrollMode.Auto : ScrollMode.Disabled;
        Size = new Vector2(listed.Select(entry => entry.CustomMinimumSize.X).DefaultIfEmpty().Max() + (isLong ? BarSpace : 0), Mathf.Min(room, listed.Count * height));
    }
}
