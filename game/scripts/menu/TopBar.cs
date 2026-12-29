using System;
using System.Collections.Generic;
using Godot;

namespace Bounding.Game;

/// <summary>The bar along the upper edge of every menu: the way back, the name of the page and its tabs. The open tab carries the dashes.</summary>
public partial class TopBar : PanelContainer
{
    public const int Height = 60;

    private const int TextSize = 16;

    private readonly HBoxContainer _tabs = new();
    private readonly HBoxContainer _right = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill, Alignment = BoxContainer.AlignmentMode.End };
    private readonly List<Tab> _all = [];

    /// <param name="back">The way back. Without it the bar begins with its tabs.</param>
    public TopBar(string title = "", Action? back = null)
    {
        var ground = MenuStyle.Plate(new Color(MenuStyle.Night, 0.9f));
        (ground.BorderColor, ground.BorderWidthBottom, ground.ContentMarginLeft, ground.ContentMarginRight) = (MenuStyle.Line, 1, back is null ? 42 : 20, 24);
        AddThemeStyleboxOverride("panel", ground);
        CustomMinimumSize = new Vector2(0, Height);
        var row = new HBoxContainer();
        AddChild(row);
        if (back is not null)
        {
            row.AddChild(new IconButton(Glyph.Back, back).Explain("Zurück. Die Taste Esc geht auch."));
            row.AddChild(Space(10));
            var name = MenuStyle.Caption(title, 20, MenuStyle.Light);
            name.LabelSettings.Font = MenuStyle.Bold;
            name.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            row.AddChild(name);
            row.AddChild(Space(26));
        }
        _tabs.AddThemeConstantOverride("separation", 0);
        row.AddChild(_tabs);
        _right.AddThemeConstantOverride("separation", 8);
        row.AddChild(_right);
    }

    public override void _Ready() => SetAnchorsAndOffsetsPreset(LayoutPreset.TopWide);

    /// <summary>Adds a tab, which shows what belongs to it when it is opened.</summary>
    public Button AddTab(string name, string help, Action show)
    {
        Tab tab = null!;
        tab = new Tab(name, () =>
        {
            foreach (var other in _all) other.IsOpen = other == tab;
            show();
        });
        _all.Add(tab);
        _tabs.AddChild(tab.Explain(help));
        return tab;
    }

    /// <summary>Opens a tab as a click on it would.</summary>
    public void Open(int tab) => _all[tab].EmitSignal(BaseButton.SignalName.Pressed);

    /// <summary>Puts something at the right end.</summary>
    public void AddRight(Control control)
    {
        control.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _right.AddChild(control);
    }

    private static Control Space(float width) => new() { CustomMinimumSize = new Vector2(width, 0), MouseFilter = MouseFilterEnum.Ignore };

    private sealed partial class Tab : Button
    {
        private const float Side = 19;
        private readonly string _name;
        private bool _isOpen;

        public Tab(string name, Action pressed)
        {
            _name = name;
            foreach (var state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled" }) AddThemeStyleboxOverride(state, new StyleBoxEmpty());
            var focus = MenuStyle.Plate(Colors.Transparent, new Color(MenuStyle.Amber, 0.6f));
            focus.DrawCenter = false;
            AddThemeStyleboxOverride("focus", focus);
            MouseDefaultCursorShape = CursorShape.PointingHand;
            Pressed += pressed;
            MouseEntered += QueueRedraw;
            MouseExited += QueueRedraw;
        }

        public bool IsOpen
        {
            get => _isOpen;
            set
            {
                _isOpen = value;
                QueueRedraw();
            }
        }

        private string Capitals => Words.Of(_name).ToUpper();

        public override void _Notification(int what)
        {
            if (what == NotificationReady || what == NotificationTranslationChanged)
                CustomMinimumSize = new Vector2(MenuStyle.Caps.GetStringSize(Capitals, fontSize: TextSize).X + 2 * Side, Height - 1);
        }

        public override void _Draw()
        {
            if (_isOpen) DrawRect(new Rect2(Vector2.Zero, Size), new Color(MenuStyle.Amber, 0.13f));
            DrawString(MenuStyle.Caps, new Vector2(Side, Size.Y / 2 + TextSize * 0.35f), Capitals, fontSize: TextSize, modulate: _isOpen || IsHovered() ? MenuStyle.Light : MenuStyle.FaintLight);
            if (_isOpen) MenuStyle.DrawDashes(this, new Vector2(Side, Size.Y - 13), Size.X - 2 * Side, 4, 2.5f, MenuStyle.Amber, dashes: 6);
        }
    }
}
