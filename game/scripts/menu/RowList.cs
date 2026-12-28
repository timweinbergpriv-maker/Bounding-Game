using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Bounding.Game;

/// <summary>
/// Labelled rows with a thin line below each. In a low window, or with large text, the rows move closer
/// together, and when even that is not enough the list scrolls. So it never runs into what stands below it.
/// </summary>
public partial class RowList : ScrollContainer
{
    private const int TextSize = 18;
    private const int BarSpace = 18;

    private readonly VBoxContainer _content = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill };
    private readonly MarginContainer _frame = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill };
    private readonly List<(Control Row, ColorRect Line, float Height, float Lowest)> _rows = [];

    public RowList()
    {
        HorizontalScrollMode = ScrollMode.Disabled;
        FollowFocus = true;
        _content.AddThemeConstantOverride("separation", 0);
        _frame.AddChild(_content);
        AddChild(_frame);

        var bar = GetVScrollBar();
        bar.AddThemeStyleboxOverride("scroll", new StyleBoxEmpty { ContentMarginLeft = 2, ContentMarginRight = 2 });
        bar.AddThemeStyleboxOverride("scroll_focus", new StyleBoxEmpty());
        foreach (var (state, alpha) in new[] { ("grabber", 0.35f), ("grabber_highlight", 0.6f), ("grabber_pressed", 0.8f) })
            bar.AddThemeStyleboxOverride(state, new StyleBoxFlat { BgColor = new Color(MenuStyle.Ink, alpha) });
        Resized += Arrange;
    }

    /// <param name="help">Shown when the mouse rests on the row.</param>
    /// <param name="height">Height with enough room.</param>
    /// <param name="lowest">Height the row may shrink to before the list scrolls.</param>
    public void Add(string label, string help, Control content, float height, float lowest)
    {
        var row = new HBoxContainer().Explain(help);
        var name = MenuStyle.Text(label, TextSize, MenuStyle.Ink);
        name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(name);
        row.AddChild(content);
        var line = new ColorRect { Color = new Color(MenuStyle.Ink, 0.2f), MouseFilter = MouseFilterEnum.Ignore };
        _content.AddChild(row);
        _content.AddChild(line);
        _rows.Add((row, line, height, lowest));
        Arrange();
    }

    public void Clear() => KeepFirst(0);

    /// <summary>Removes all rows but the first ones.</summary>
    public void KeepFirst(int count)
    {
        foreach (var (row, line, _, _) in _rows.Skip(count))
        {
            foreach (var part in new[] { row, line })
            {
                _content.RemoveChild(part);
                part.QueueFree();
            }
        }
        _rows.RemoveRange(Math.Min(count, _rows.Count), Math.Max(0, _rows.Count - count));
        ScrollVertical = 0;
        Arrange();
    }

    private void Arrange()
    {
        if (!IsInsideTree() || _rows.Count == 0) return;
        // A line thinner than a pixel of the screen would vanish in some places.
        var thickness = Mathf.Max(1, 1 / GetViewport().GetStretchTransform().Scale.Y);
        float full = 0, least = 0;
        foreach (var row in _rows)
        {
            full += row.Height + thickness;
            least += row.Lowest + thickness;
        }
        var share = full <= Size.Y ? 1 : Mathf.Clamp((Size.Y - least) / (full - least), 0, 1);
        foreach (var row in _rows)
        {
            row.Row.CustomMinimumSize = new Vector2(0, Mathf.Floor(Mathf.Lerp(row.Lowest, row.Height, share)));
            row.Line.CustomMinimumSize = new Vector2(0, thickness);
        }
        _frame.AddThemeConstantOverride("margin_right", least > Size.Y ? BarSpace : 0);
    }
}
