using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Net;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>What lies over the battlefield, on dark plates at its edges: squads, clock, supply, radio, map and the selection.</summary>
public partial class Hud(IGameSession session, ArmyView army, Situation situation, BattleViews views) : CanvasLayer
{
    private const double SecondsBetweenUpdates = 0.2;
    private const int Margin = 15;
    private const int MiniMapSize = 184;

    /// <summary>What the radio needs above the small map when it is full, with a gap.</summary>
    private const float RadioRoom = 190;

    private readonly SquadScroll _squadList = new();
    private readonly List<Rect2> _areas = [];
    private readonly List<Control> _top = [];
    private readonly Dictionary<int, SquadEntry> _squads = [];
    private readonly SquadNames _names = new(session);
    private OperationPanel? _operation;
    private NewsLines? _news;
    private readonly VBoxContainer _middle = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
    private StandingBar _standing = null!;
    private SquadPlate _plate = null!;
    private readonly VBoxContainer _paused = new() { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly Heading _pausedTitle = new("Pause", 56, MenuStyle.Light) { SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter, MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly Label _pausedHint = MenuStyle.BattleText("", 16, MenuStyle.Light, bold: true);
    private readonly Panel _box = new() { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly Button _plans = new KeyButton(Controls.ShowPlans, ["Pläne"]);
    private readonly Button _reach = new KeyButton(Controls.ShowReach, ["Schussfeld"]);
    private readonly Dictionary<MissionKind, KeyButton> _missionButtons = [];
    private readonly Dictionary<ScreenPart, Control> _parts = [];
    private double _untilUpdate;

    public OrderCard OrderCard { get; } = new();
    public MissionCard MissionCard { get; } = new();

    /// <summary>Raised when the player picks a kind of mission to draw on the map.</summary>
    public event Action<MissionKind>? MissionPicked;

    /// <summary>True as long as the player holds the button or the key for the plans of all squads.</summary>
    public bool ShowsAllPlans => _plans.ButtonPressed || Controls.ShowPlans.IsHeld;

    /// <summary>True as long as the player wants to see how far the selected squads can fire.</summary>
    public bool ShowsReach => _reach.ButtonPressed || Controls.ShowReach.IsHeld;

    /// <summary>The number keys and the squads they select.</summary>
    public IReadOnlyDictionary<int, int[]> Groups { get; set; } = new Dictionary<int, int[]>();

    /// <summary>Raised with a squad that was clicked in the list; true adds it to the selection.</summary>
    public event Action<int, bool>? SquadPicked;

    /// <summary>Raised when the player wants the order card without a target.</summary>
    public event Action? CardWanted;

    /// <summary>The player wants to give the selected squads to the other player on his side.</summary>
    public event Action? HandOverWanted;

    /// <summary>Raised with what the selected squads are to do, when the player picks it on their plate.</summary>
    public event Action<Deed>? DeedWanted;

    /// <summary>Raised in an operation when the player wants to choose a place for a building.</summary>
    public event Action<StructureKind>? BuildWanted;

    /// <summary>Raised in an operation when the player wants to choose a target for the artillery.</summary>
    public event Action<FireKind>? FireWanted;

    /// <summary>What stands in the upper right corner instead of the supply of an operation.</summary>
    public Control? Corner { get; init; }

    /// <summary>What stands beside the clock.</summary>
    public Control? BesideClock { get; init; }

    /// <summary>A bar of its own below the clock. What else stands there moves down.</summary>
    public Control? BelowClock { get; init; }

    /// <summary>What the players of a network match write to each other. It sits above the buttons in the lower right corner.</summary>
    public ChatBox? Chat { get; init; }

    /// <summary>Places that the players of the own side point out to each other, for the small map.</summary>
    public TeamPointers? Pointers { get; init; }

    /// <summary>True while a match is only being set up: then there are no squads to lead and no time to show.</summary>
    private bool IsSetup => session is SandboxSetup;

    /// <summary>Where the commands of the overlay go. During a pause they wait there.</summary>
    public Action<Command> Send { get; set; } = session.Send;

    public override void _Ready()
    {
        _squadList.Position = new Vector2(Margin, Margin);
        AddChild(_squadList);
        ListSquads();

        // One below the other: the clock, a bar of the match, and what has just happened.
        _middle.AddThemeConstantOverride("separation", 8);
        Add(_middle, Control.LayoutPreset.CenterTop, Control.GrowDirection.Both, Control.GrowDirection.End);
        _standing = new StandingBar(session, BesideClock) { SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter };
        _middle.AddChild(_standing);
        _top.Add(_standing);
        if (BelowClock is not null)
        {
            var bar = HudPlate.Under(BelowClock);
            bar.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
            _middle.AddChild(bar);
            _top.Add(bar);
        }
        _paused.AddThemeConstantOverride("separation", 10);
        _paused.AddChild(_pausedTitle);
        _pausedHint.HorizontalAlignment = HorizontalAlignment.Center;
        (_pausedHint.LabelSettings.OutlineSize, _pausedHint.LabelSettings.OutlineColor) = (10, new Color(MenuStyle.Night, 0.85f));
        _paused.AddChild(_pausedHint);
        _middle.AddChild(_paused);
        if (session.Current.Operation is not null) AddOperation();
        if (Corner is not null)
        {
            var corner = HudPlate.Under(Corner, 12, 12);
            Add(corner, Control.LayoutPreset.TopRight, Control.GrowDirection.Begin, Control.GrowDirection.End);
            _top.Add(corner);
        }

        var miniMap = new MiniMap(session, army, situation, views) { CustomMinimumSize = new Vector2(MiniMapSize, MiniMapSize), Pointers = Pointers };
        Add(miniMap, Control.LayoutPreset.BottomLeft, Control.GrowDirection.End, Control.GrowDirection.Begin);
        var radio = new RadioLog(session, squad => SquadPicked?.Invoke(squad, false));
        Add(radio, Control.LayoutPreset.BottomLeft, Control.GrowDirection.End, Control.GrowDirection.Begin);
        radio.OffsetTop = radio.OffsetBottom = -(Margin + MiniMapSize + 6);

        _plate = new SquadPlate(session, army, _names);
        _plate.CardWanted += () => CardWanted?.Invoke();
        _plate.HandOverWanted += () => HandOverWanted?.Invoke();
        _plate.DeedWanted += deed => DeedWanted?.Invoke(deed);
        Add(_plate, Control.LayoutPreset.CenterBottom, Control.GrowDirection.Both, Control.GrowDirection.Begin);

        var (tools, missions, view) = AddTools();
        if (Chat is not null)
        {
            Add(Chat, Control.LayoutPreset.BottomRight, Control.GrowDirection.Begin, Control.GrowDirection.Begin);
            Chat.OffsetTop = Chat.OffsetBottom = -(Margin + tools.GetCombinedMinimumSize().Y + 10);
            _top.Add(Chat);
        }

        var line = new Color(MenuStyle.Light, 0.9f);
        _box.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(MenuStyle.Light, 0.1f),
            BorderColor = line,
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
        });
        AddChild(_box);
        AddChild(OrderCard);
        AddChild(MissionCard);
        foreach (var (part, control) in new (ScreenPart, Control)[]
        {
            (ScreenPart.SquadList, _squadList), (ScreenPart.MiniMap, miniMap), (ScreenPart.Radio, radio), (ScreenPart.Men, _plate),
            (ScreenPart.PlansButton, _plans), (ScreenPart.ReachButton, _reach), (ScreenPart.ViewButton, view), (ScreenPart.CardButton, _plate.Conduct),
            (ScreenPart.MissionButtons, missions),
        }) _parts[part] = control;
        if (_operation is not null) _parts[ScreenPart.Operation] = _operation;
        _top.Add(tools);
        if (!session.CanCommand) missions.Hide();
        if (IsSetup)
        {
            foreach (var part in new Control[] { _squadList, _standing, radio, missions, _plans, _reach }) part.Hide();
            // The buttons hang on their right end, so they have to be told to shrink.
            tools.ResetSize();
        }
        Refresh();
    }

    /// <summary>Missions, plans and the view in the lower right corner.</summary>
    private (Control All, Control Missions, Control View) AddTools()
    {
        var missions = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        missions.AddThemeConstantOverride("separation", 0);
        foreach (var (kind, shortcut) in new[] { (MissionKind.HoldLine, Controls.MissionLine), (MissionKind.SecureArea, Controls.MissionArea), (MissionKind.Attack, Controls.MissionAttack) })
        {
            var button = new KeyButton(shortcut, [MissionPlans.NameOf(kind)]);
            button.Pressed += () => MissionPicked?.Invoke(kind);
            _missionButtons[kind] = button;
            missions.AddChild(button);
        }
        var view = new KeyButton(Controls.ToggleMap, ["Karte", "3D-Ansicht"], () => views.IsMap ? 1 : 0);
        view.Pressed += () => views.Switch(!views.IsMap);
        var sights = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        sights.AddThemeConstantOverride("separation", 0);
        foreach (var button in new[] { _reach, _plans, view }) sights.AddChild(button);
        var columns = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        columns.AddThemeConstantOverride("separation", 0);
        columns.AddChild(missions);
        columns.AddChild(sights);
        var tools = new HudPlate();
        tools.AddChild(columns);
        Add(tools, Control.LayoutPreset.BottomRight, Control.GrowDirection.Begin, Control.GrowDirection.Begin);
        return (tools, missions, view);
    }

    public override void _Process(double delta)
    {
        // On the map the title stands on bright paper.
        _pausedTitle.Outline = 0.85f * views.Share;
        _areas.Clear();
        foreach (var part in _parts.Values.Concat(_top))
            if (part.IsVisibleInTree() && part.Size is { X: > 1, Y: > 1 }) _areas.Add(part.GetGlobalRect());
        _untilUpdate -= delta;
        if (_untilUpdate <= 0) Refresh();
    }

    /// <summary>How far down the upper right corner is taken by the supply of an operation.</summary>
    public float CornerHeight => _operation?.GetGlobalRect().End.Y ?? 0;

    /// <summary>Where a part of the overlay is on the screen, for a text that points at it.</summary>
    public Rect2 PlaceOf(ScreenPart part) => _parts[part].GetGlobalRect();

    /// <summary>Where the overlay lies on the screen just now, so that signs and names keep out of it.</summary>
    public IReadOnlyList<Rect2> Areas => _areas;

    /// <summary>Lower left corner of the order card without a target: right above the plate of the squads it is for.</summary>
    public Vector2 CardCorner => _plate.GetGlobalRect().Position - new Vector2(0, 8);

    public void ShowPaused(bool paused)
    {
        _paused.Visible = paused;
        // Both stand below the clock.
        if (_news is not null) _news.Visible = !paused;
    }

    /// <summary>Marks the kind of mission that is being drawn.</summary>
    public void ShowMission(MissionKind? drawn)
    {
        foreach (var (kind, button) in _missionButtons) button.IsMarked = kind == drawn;
    }

    /// <summary>Marks the deed whose place is being chosen.</summary>
    public void ShowAim(Deed? aimed) => _plate.Mark(aimed);

    /// <summary>Says something in a line below the clock, where the news of the operation stand.</summary>
    public void Tell(string text) => _news?.Tell(text);

    public void ShowBox(Rect2? box)
    {
        _box.Visible = box.HasValue;
        if (box is not { } rect) return;
        _box.Position = rect.Position;
        _box.Size = rect.Size;
    }

    public void Refresh()
    {
        _untilUpdate = SecondsBetweenUpdates;
        _pausedHint.Text = Controls.Pause.Key == Key.None
            ? "Die Pause hat keine Taste mehr. Unter „Einstellungen“, „Steuerung“ kannst du eine festlegen."
            : !session.CanCommand ? Words.Of($"Weiter mit: {Controls.Pause.KeyName}.")
            : Words.Of($"Weiter mit: {Controls.Pause.KeyName}. Deine Befehle gelten, sobald es weitergeht.");
        var own = session.Current.Soldiers.Where(man => man.Player == session.Player).ToList();
        _standing.Refresh();
        ListSquads();
        _operation?.Refresh();
        var men = own.ToLookup(man => man.SquadId);
        foreach (var squad in session.Current.Squads.Where(squad => _squads.ContainsKey(squad.Id)))
        {
            var key = Groups.Where(group => group.Value.Contains(squad.Id)).Select(group => Controls.Squads[group.Key - 1]).FirstOrDefault();
            _squads[squad.Id].Show(key, men[squad.Id].Count(man => man.IsFit), squad.Trouble, squad.Drill, army.Selected.Contains(squad.Id), DroneView.StockOf(session.Current.Air, squad.Id) ?? VehicleView.StateOf(session.Current, squad.Id), army.Leads(squad.Id));
        }
        // In an operation new squads keep coming, so those of whom nobody lives make room.
        var listed = _squads.Where(entry => entry.Value.Visible = session.Current.Operation is null || men[entry.Key].Any(man => man.Wound != Wound.Dead)).Select(entry => entry.Value).ToList();
        _squadList.Arrange(listed, _squadList.GetViewportRect().Size.Y - 2 * Margin - MiniMapSize - RadioRoom);
        _plate.Show(IsSetup ? [] : [.. army.Selected.SelectMany(squad => men[squad])]);
    }

    /// <summary>Gives every own squad its line. In an operation squads join while it runs.</summary>
    private void ListSquads()
    {
        foreach (var squad in session.Current.Squads)
        {
            if (squad.Player != session.Player || _squads.ContainsKey(squad.Id)) continue;
            var entry = new SquadEntry(squad.Type, _names[squad.Id], add => SquadPicked?.Invoke(squad.Id, add));
            _squads[squad.Id] = entry;
            _squadList.Add(entry);
        }
    }

    /// <summary>Supply, new squads and buildings in the upper right corner, and news below the clock.</summary>
    private void AddOperation()
    {
        _operation = new OperationPanel(session) { Send = command => Send(command) };
        _operation.BuildWanted += kind => BuildWanted?.Invoke(kind);
        _operation.FireWanted += kind => FireWanted?.Invoke(kind);
        Add(_operation, Control.LayoutPreset.TopRight, Control.GrowDirection.Begin, Control.GrowDirection.End);

        _news = new NewsLines(session);
        _news.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        _middle.AddChild(_news);
        _top.Add(_news);
    }

    private void Add(Control content, Control.LayoutPreset place, Control.GrowDirection horizontal, Control.GrowDirection vertical)
    {
        AddChild(content);
        content.SetAnchorsAndOffsetsPreset(place, margin: Margin);
        content.GrowHorizontal = horizontal;
        content.GrowVertical = vertical;
    }
}
