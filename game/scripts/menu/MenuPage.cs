using System;
using Godot;

namespace Bounding.Game;

/// <summary>A page of the menu that covers what is behind it: the bar with the way back, room for the content and the actions at the bottom.</summary>
public abstract partial class MenuPage(string title, Action close) : Control
{
    protected const int Left = 60;
    protected const int Right = 60;

    /// <summary>Room for the actions at the lower edge.</summary>
    protected const int Bottom = 116;

    /// <summary>Below the bar.</summary>
    protected const int Top = TopBar.Height + 36;

    private const int ActionHeight = 50;
    private const float Haze = 0.94f;

    private readonly HBoxContainer _actions = new() { Alignment = BoxContainer.AlignmentMode.End, MouseFilter = MouseFilterEnum.Ignore };

    /// <summary>For what the page has to say, such as that something has gone wrong. It stands beside the actions.</summary>
    protected Label Message { get; } = MenuStyle.Text("", 17, MenuStyle.Amber);

    /// <summary>The bar of the page. A page that is a tab of the main menu has none, because that of the main menu stays above it.</summary>
    protected TopBar Bar { get; private set; } = null!;

    /// <summary>The page is a tab of the main menu.</summary>
    public bool IsTab { get; init; }

    /// <summary>What Escape and the way back do.</summary>
    protected Action Close => close;

    /// <summary>A part of the page through which the picture behind it can be seen, or null.</summary>
    protected virtual Control? Window => null;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var ground = new PageGround(GetParent() is MenuPage ? 1 : Haze, Window, IsTab ? TopBar.Height : 0);
        AddChild(ground);
        // The clicks above it belong to the bar of the main menu.
        if (IsTab) MouseFilter = MouseFilterEnum.Ignore;
        else AddChild(Bar = new TopBar(title, close));

        AddChild(Message);
        Message.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        Message.VerticalAlignment = VerticalAlignment.Center;
        Message.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomWide);
        (Message.OffsetLeft, Message.OffsetRight, Message.OffsetTop, Message.OffsetBottom) = (Left, -620, -Bottom + 20, -30);

        _actions.AddThemeConstantOverride("separation", 10);
        AddChild(_actions);
        _actions.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomRight);
        (_actions.GrowHorizontal, _actions.GrowVertical) = (GrowDirection.Begin, GrowDirection.Begin);
        (_actions.OffsetRight, _actions.OffsetBottom) = (-Right, -36);
        Fill();
    }

    public override void _UnhandledInput(InputEvent input)
    {
        if (!input.IsActionPressed("ui_cancel")) return;
        GetViewport().SetInputAsHandled();
        close();
    }

    protected abstract void Fill();

    /// <summary>What most players will do next. It stands at the right end, whenever it is added.</summary>
    protected MenuEntry AddMain(string text, string help, Action pressed)
    {
        var entry = new MenuEntry(text, pressed, isMain: true).Fitted(220).Explain(help);
        entry.SizeFlagsVertical = SizeFlags.ShrinkEnd;
        entry.Alignment = HorizontalAlignment.Center;
        _actions.AddChild(entry);
        entry.GrabFocus();
        return entry;
    }

    protected MenuEntry AddAction(string text, string help, Action pressed)
    {
        var entry = new MenuEntry(text, pressed, height: ActionHeight).Fitted().Explain(help);
        entry.SizeFlagsVertical = SizeFlags.ShrinkEnd;
        entry.Alignment = HorizontalAlignment.Center;
        _actions.AddChild(entry);
        // The first one of all stands to the left, the main one always on the right.
        foreach (var other in _actions.GetChildren())
        {
            if (other is not MenuEntry { IsMain: true }) continue;
            _actions.MoveChild(other, -1);
            break;
        }
        return entry;
    }

    /// <summary>A column of the page that scrolls when it is too long for the window.</summary>
    /// <param name="from">Its left edge as a share of the width of the page.</param>
    protected VBoxContainer AddColumn(float from, float to, int top = Top, int separation = 0, int bottom = Bottom)
    {
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true };
        MenuStyle.MakePlain(scroll.GetVScrollBar());
        AddChild(scroll);
        scroll.AnchorLeft = from;
        scroll.AnchorRight = to;
        scroll.AnchorBottom = 1;
        scroll.OffsetLeft = from == 0 ? Left : 24;
        scroll.OffsetRight = to == 1 ? -Right : -16;
        scroll.OffsetTop = top;
        scroll.OffsetBottom = -bottom;
        // The bar for scrolling stands beside the content, not on it.
        var frame = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        frame.AddThemeConstantOverride("margin_right", 14);
        scroll.AddChild(frame);
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", separation);
        frame.AddChild(column);
        return column;
    }

    /// <summary>A column follows the focus by itself, but not before it knows how long it is.</summary>
    protected async void BringIntoView(Control entry)
    {
        for (var frame = 0; frame < 2; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (IsInstanceValid(entry) && entry.IsInsideTree() && entry.HasFocus()) entry.GetParent().GetParent().GetParent<ScrollContainer>().EnsureControlVisible(entry);
    }

    /// <summary>Goes back to the beginning of a column.</summary>
    protected static void ToTop(VBoxContainer column) => column.GetParent().GetParent<ScrollContainer>().ScrollVertical = 0;

    /// <summary>A sentence or two about the page, below the bar.</summary>
    protected void AddIntro(string text, float below = 0)
    {
        var label = Paragraph(text, 18, MenuStyle.FaintLight);
        AddChild(label);
        label.SetAnchorsPreset(LayoutPreset.TopWide);
        (label.OffsetLeft, label.OffsetRight, label.OffsetTop) = (Left, -Right, TopBar.Height + 26 + below);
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

    protected static ColorRect Rule() => MenuStyle.Rule();

    /// <summary>Darkens the picture behind the page, except where there is a window in it.</summary>
    private sealed partial class PageGround(float strength, Control? window, float top) : Control
    {
        private Rect2 _shown;

        public override void _Ready()
        {
            SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            OffsetTop = top;
            MouseFilter = MouseFilterEnum.Stop;
        }

        public override void _Process(double delta)
        {
            var now = window is { Visible: true } ? window.GetGlobalRect() : default;
            if (now == _shown) return;
            _shown = now;
            QueueRedraw();
        }

        public override void _Draw()
        {
            var color = new Color(MenuStyle.Night, strength);
            if (_shown.Size == Vector2.Zero)
            {
                DrawRect(new Rect2(Vector2.Zero, Size), color);
                return;
            }
            var (from, to) = (_shown.Position - new Vector2(0, top), _shown.End - new Vector2(0, top));
            DrawRect(new Rect2(0, 0, Size.X, from.Y), color);
            DrawRect(new Rect2(0, to.Y, Size.X, Size.Y - to.Y), color);
            DrawRect(new Rect2(0, from.Y, from.X, _shown.Size.Y), color);
            DrawRect(new Rect2(to.X, from.Y, Size.X - to.X, _shown.Size.Y), color);
            DrawRect(new Rect2(from, _shown.Size), MenuStyle.Line, filled: false, 1);
        }
    }
}
