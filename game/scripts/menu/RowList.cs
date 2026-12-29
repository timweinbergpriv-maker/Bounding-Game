using System;
using System.Collections.Generic;
using Godot;

namespace Bounding.Game;

/// <summary>
/// Labelled rows under small headings. In a low window, or with large text, the rows move closer
/// together, and when even that is not enough the list scrolls. So it never runs into what stands below it.
/// </summary>
public partial class RowList : ScrollContainer
{
    private const int TextSize = 17;
    private const int BarSpace = 16;
    private const float Height = 44;
    private const float Lowest = 33;
    private const float HeadingHeight = 46;
    private const float LowestHeading = 28;
    private const int Gap = 3;

    /// <summary>The group is null for the heading of one.</summary>
    private sealed record Part(Control Control, string? Group, float Height, float Lowest);

    private readonly VBoxContainer _content = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill };
    private readonly MarginContainer _frame = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill };
    private readonly List<Part> _parts = [];

    public RowList()
    {
        HorizontalScrollMode = ScrollMode.Disabled;
        FollowFocus = true;
        _content.AddThemeConstantOverride("separation", Gap);
        _frame.AddChild(_content);
        AddChild(_frame);
        MenuStyle.MakePlain(GetVScrollBar());
        Resized += Arrange;
    }

    /// <param name="group">The heading below which the row stands. It appears before the first row of a group.</param>
    /// <param name="pointed">Called when the mouse or the focus comes to the row.</param>
    public void Add(string group, string label, Control content, Action pointed)
    {
        if (_parts.Count == 0 || _parts[^1].Group != group)
        {
            var heading = MenuStyle.Caption(group);
            heading.VerticalAlignment = VerticalAlignment.Bottom;
            Take(new Part(heading, null, _parts.Count == 0 ? LowestHeading : HeadingHeight, LowestHeading));
        }
        Take(new Part(new Row(label, content, pointed), group, Height, Lowest));
        Arrange();
    }

    public void Clear() => KeepFirst(0);

    /// <summary>Removes all rows but the first ones, and the headings that have none left.</summary>
    public void KeepFirst(int count)
    {
        var kept = 0;
        for (var rows = 0; kept < _parts.Count && rows < count; kept++)
            if (_parts[kept].Group is not null) rows++;
        for (var i = _parts.Count - 1; i >= kept; i--)
        {
            _content.RemoveChild(_parts[i].Control);
            _parts[i].Control.QueueFree();
        }
        _parts.RemoveRange(kept, _parts.Count - kept);
        ScrollVertical = 0;
        Arrange();
    }

    private void Take(Part part)
    {
        _parts.Add(part);
        _content.AddChild(part.Control);
    }

    private void Arrange()
    {
        if (!IsInsideTree() || _parts.Count == 0) return;
        float full = 0, least = 0;
        foreach (var part in _parts)
        {
            full += part.Height + Gap;
            least += part.Lowest + Gap;
        }
        var share = full <= Size.Y ? 1 : Mathf.Clamp((Size.Y - least) / (full - least), 0, 1);
        foreach (var part in _parts) part.Control.CustomMinimumSize = new Vector2(0, Mathf.Floor(Mathf.Lerp(part.Lowest, part.Height, share)));
        _frame.AddThemeConstantOverride("margin_right", least > Size.Y ? BarSpace : 0);
    }

    /// <summary>One setting: its name on the left and what changes it on the right. The one with the focus stands out.</summary>
    private sealed partial class Row : PanelContainer
    {
        private static readonly StyleBoxFlat Plain = MenuStyle.Plate(MenuStyle.Row, Colors.Transparent, 16);
        private static readonly StyleBoxFlat Pointed = MenuStyle.Plate(new Color(MenuStyle.Amber, 0.12f), MenuStyle.Amber, 16);

        private readonly Control _content;

        public Row(string label, Control content, Action pointed)
        {
            _content = content;
            AddThemeStyleboxOverride("panel", Plain);
            var line = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            AddChild(line);
            var name = MenuStyle.Text(label, TextSize, MenuStyle.Light);
            name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            name.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            line.AddChild(name);
            content.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            line.AddChild(content);
            MouseEntered += pointed;
            content.MouseEntered += pointed;
            content.FocusEntered += () =>
            {
                AddThemeStyleboxOverride("panel", Pointed);
                pointed();
            };
            content.FocusExited += () => AddThemeStyleboxOverride("panel", Plain);
        }

        public override void _GuiInput(InputEvent input)
        {
            if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) _content.GrabFocus();
        }
    }
}
