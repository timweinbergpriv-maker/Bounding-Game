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
    private const float LineHeight = 22;
    private const float LowestLine = 17;
    private const float Gap = 1;
    private const int BarSpace = 12;

    private readonly VBoxContainer _content = new() { MouseFilter = MouseFilterEnum.Ignore };

    public SquadScroll()
    {
        HorizontalScrollMode = ScrollMode.Disabled;
        MouseFilter = MouseFilterEnum.Ignore;
        _content.AddThemeConstantOverride("separation", (int)Gap);
        AddChild(_content);
        MenuStyle.MakePlain(GetVScrollBar());
    }

    /// <summary>What so many squads need with their lines close together.</summary>
    public static float LeastHeight(int squads) => squads * (LowestLine + Gap);

    public void Add(SquadEntry entry) => _content.AddChild(entry);

    /// <param name="listed">The entries that show.</param>
    /// <param name="isShut">With nothing but the keys and the signs.</param>
    /// <param name="room">Pixels from the top of the list down to what stands below it.</param>
    public void Arrange(IReadOnlyCollection<SquadEntry> listed, float room, bool isShut)
    {
        var height = Mathf.Clamp(Mathf.Floor(room / Mathf.Max(1, listed.Count)) - Gap, LowestLine, LineHeight);
        foreach (var entry in listed) entry.Arrange(height, isShut);
        var isLong = listed.Count * (height + Gap) > room;
        // Only a list that scrolls keeps the wheel from the camera.
        MouseFilter = isLong ? MouseFilterEnum.Pass : MouseFilterEnum.Ignore;
        VerticalScrollMode = isLong ? ScrollMode.Auto : ScrollMode.Disabled;
        var width = listed.Select(entry => entry.CustomMinimumSize.X).DefaultIfEmpty().Max();
        CustomMinimumSize = new Vector2(width + (isLong ? BarSpace : 0), Mathf.Min(room, listed.Count * (height + Gap)));
        ResetSize();
    }
}
