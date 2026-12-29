using System;
using Godot;

namespace Bounding.Game;

/// <summary>A page of the menu that covers what is behind it: a title, room for the content and the actions at the bottom.</summary>
public abstract partial class MenuPage(string title, Action close) : Control
{
    protected const int Left = 83;
    protected const int Right = 80;
    protected const int Bottom = 130;

    /// <summary>Below the title.</summary>
    protected const int Top = 200;

    private readonly HBoxContainer _actions = new();

    /// <summary>What Escape and the way back do.</summary>
    protected Action Close => close;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var haze = new ColorRect { Color = new Color(MenuStyle.Paper, GetParent() is MenuPage ? 1 : 0.97f) };
        AddChild(haze);
        haze.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(new Heading(title, 108, MenuStyle.Ink) { Position = new Vector2(80, 64) });

        _actions.AddThemeConstantOverride("separation", 48);
        AddChild(_actions);
        _actions.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomLeft, margin: 60);
        _actions.GrowVertical = GrowDirection.Begin;
        _actions.OffsetLeft += Left - 60;
        Fill();
    }

    public override void _UnhandledInput(InputEvent input)
    {
        if (!input.IsActionPressed("ui_cancel")) return;
        GetViewport().SetInputAsHandled();
        close();
    }

    protected abstract void Fill();

    /// <summary>What most players will do next.</summary>
    protected MenuEntry AddMain(string text, string help, Action pressed)
    {
        var entry = new MenuEntry(text, MenuStyle.Ink, MenuStyle.FaintInk, pressed).Explain(help);
        entry.SizeFlagsVertical = SizeFlags.ShrinkEnd;
        _actions.AddChild(entry);
        entry.GrabFocus();
        return entry;
    }

    protected ChoiceEntry AddAction(string text, string help, Action pressed)
    {
        var entry = new ChoiceEntry(text, 20, pressed).Explain(help);
        entry.SizeFlagsVertical = SizeFlags.ShrinkEnd;
        _actions.AddChild(entry);
        return entry;
    }

    /// <summary>A column of the page that scrolls when it is too long for the window.</summary>
    /// <param name="from">Its left edge as a share of the width of the page.</param>
    protected VBoxContainer AddColumn(float from, float to, int top = Top, int separation = 0)
    {
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true };
        MenuStyle.MakePlain(scroll.GetVScrollBar(), MenuStyle.Ink);
        AddChild(scroll);
        scroll.AnchorLeft = from;
        scroll.AnchorRight = to;
        scroll.AnchorBottom = 1;
        scroll.OffsetLeft = from == 0 ? Left : 40;
        scroll.OffsetRight = to == 1 ? -Right : -20;
        scroll.OffsetTop = top;
        scroll.OffsetBottom = -Bottom;
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", separation);
        scroll.AddChild(column);
        return column;
    }

    /// <summary>Opens a page above this one, which waits until it is closed.</summary>
    protected void Open(Func<Action, MenuPage> create)
    {
        MenuPage page = null!;
        var focus = GetViewport().GuiGetFocusOwner();
        page = create(() =>
        {
            page.QueueFree();
            SetProcessUnhandledInput(true);
            if (IsInstanceValid(focus)) focus?.GrabFocus();
        });
        SetProcessUnhandledInput(false);
        AddChild(page);
    }

    protected static Label Paragraph(string text, int size, Color color, bool isBold = false)
    {
        var label = MenuStyle.Text(text, size, color);
        if (isBold) label.LabelSettings.Font = MenuStyle.Bold;
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        return label;
    }

    protected static ColorRect Rule() =>
        new() { Color = new Color(MenuStyle.Ink, 0.2f), CustomMinimumSize = new Vector2(0, 1), MouseFilter = MouseFilterEnum.Ignore };
}
