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
    private const int MiniMapSize = MiniMap.Side;

    private readonly SquadScroll _squadList = new();
    private List<SquadEntry> _listed = [];
    private RadioLog _radio = null!;
    private readonly HudStack _squadPart = new(2);
    private readonly Label _squadCaption = MenuStyle.Caption("Deine Trupps", 11);
    private readonly List<Rect2> _areas = [];
    private readonly List<Control> _top = [];
    private readonly Dictionary<int, SquadEntry> _squads = [];
    private readonly Dictionary<int, int> _squadOf = [];
    private readonly SquadNames _names = new(session);
    private OperationPanel? _operation;
    private NewsLines? _news;
    private LessonHint? _lessonHint;
    private readonly VBoxContainer _middle = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
    private StandingBar _standing = null!;
    private SquadPlate _plate = null!;
    private readonly VBoxContainer _paused = new() { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly Heading _pausedTitle = new("Pause", 56, MenuStyle.Light) { SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter, MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly Label _pausedHint = MenuStyle.BattleText("", 16, MenuStyle.Light, bold: true);
    private readonly Panel _box = new() { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly Button _plans = new KeyButton(Controls.ShowPlans, ["Pläne"]);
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
    public bool ShowsReach => _plate.Reach.ButtonPressed || Controls.ShowReach.IsHeld;

    /// <summary>The number keys and the squads they select.</summary>
    public IReadOnlyDictionary<int, int[]> Groups { get; set; } = new Dictionary<int, int[]>();

    /// <summary>Raised with a squad that was clicked in the list; true adds it to the selection.</summary>
    public event Action<int, bool>? SquadPicked;

    /// <summary>The player wants to give the selected squads to the other player on his side.</summary>
    public event Action? HandOverWanted;

    /// <summary>Raised in an operation when the player wants to choose a place for a building.</summary>
    public event Action<StructureKind>? BuildWanted;

    /// <summary>Raised in an operation when the player wants to choose a target for the artillery.</summary>
    public event Action<FireKind>? FireWanted;

    /// <summary>The nearest place at which a road of the player is closed, seen from a site it leads to.</summary>
    public Func<System.Numerics.Vector2, System.Numerics.Vector2> ClosedRoadNear { get; set; } = site => site;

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
        var squadHead = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _squadCaption.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _squadCaption.ClipText = true;
        squadHead.AddChild(_squadCaption);
        squadHead.AddChild(new FoldButton(Fold.Squads, isLow: false, () =>
        {
            // The rest of the display is not there yet when the button first applies itself.
            if (_plate is not null) Refresh();
        }));
        var squadPlate = new HudPlate(7, 0);
        squadPlate.AddChild(squadHead);
        _squadPart.AddChild(squadPlate);
        _squadPart.AddChild(_squadList);
        _squadPart.Position = new Vector2(Margin, Margin);
        AddChild(_squadPart);
        ListSquads();

        // One below the other: the clock, a bar of the match, and what has just happened.
        _middle.AddThemeConstantOverride("separation", 16);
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
        if (LessonHint.IsWantedIn(session))
        {
            _lessonHint = new LessonHint(session);
            _middle.AddChild(_lessonHint);
            _top.Add(_lessonHint);
        }
        if (Corner is not null)
        {
            var corner = HudPlate.Under(Corner, 12, 12);
            Add(corner, Control.LayoutPreset.TopRight, Control.GrowDirection.Begin, Control.GrowDirection.End);
            _top.Add(corner);
        }

        var radio = _radio = new RadioLog(session, squad => SquadPicked?.Invoke(squad, false), Show);
        var (land, view) = CreateMap();
        var corners = new HudStack(6);
        corners.AddChild(radio);
        corners.AddChild(land);
        corners.ItemRectChanged += ShareEdge;
        Add(corners, Control.LayoutPreset.BottomLeft, Control.GrowDirection.End, Control.GrowDirection.Begin);

        _plate = new SquadPlate(session, army, _names);
        _plate.HandOverWanted += () => HandOverWanted?.Invoke();
        _plate.Send = command => Send(command);
        Add(_plate, Control.LayoutPreset.CenterBottom, Control.GrowDirection.Both, Control.GrowDirection.Begin);

        var missions = AddMissions();
        if (Chat is not null)
        {
            Add(Chat, Control.LayoutPreset.BottomRight, Control.GrowDirection.Begin, Control.GrowDirection.Begin);
            Chat.OffsetTop = Chat.OffsetBottom = -(Margin + missions.GetCombinedMinimumSize().Y + 10);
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
            (ScreenPart.SquadList, _squadPart), (ScreenPart.MiniMap, land), (ScreenPart.Radio, radio), (ScreenPart.Men, _plate),
            (ScreenPart.PlansButton, _plans), (ScreenPart.ReachButton, _plate.Reach), (ScreenPart.ViewButton, view), (ScreenPart.CardButton, _plate.Conduct),
            (ScreenPart.MissionButtons, missions),
        }) _parts[part] = control;
        if (_operation is not null) _parts[ScreenPart.Operation] = _operation;
        if (!session.CanCommand) missions.Hide();
        if (IsSetup)
        {
            foreach (var part in new Control[] { _squadPart, _standing, radio, missions, _plans }) part.Hide();
        }
        Refresh();
    }

    /// <summary>The small map below the buttons that belong to it: the large map, and what the squads are up to.</summary>
    private (Control Part, Control View) CreateMap()
    {
        var view = new KeyButton(Controls.ToggleMap, ["Karte", "3D"], () => views.IsMap ? 1 : 0) { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        view.Pressed += () => views.Switch(!views.IsMap);
        _plans.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        var map = new MiniMap(session, army, situation, views) { CustomMinimumSize = new Vector2(MiniMapSize, MiniMapSize), Pointers = Pointers };
        var head = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        head.AddThemeConstantOverride("separation", 0);
        foreach (var part in new Control[] { view, _plans, new FoldButton(Fold.Map, isLow: true, () => map.Visible = !Fold.Map.IsShut) }) head.AddChild(part);
        var rows = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(MiniMapSize, 0) };
        rows.AddThemeConstantOverride("separation", 0);
        rows.AddChild(head);
        rows.AddChild(map);
        var plate = new HudPlate { SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin };
        plate.AddChild(rows);
        return (plate, view);
    }

    /// <summary>What can be drawn on the ground for all free squads, in the lower right corner.</summary>
    private HudPlate AddMissions()
    {
        var rows = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        rows.AddThemeConstantOverride("separation", 0);
        var kinds = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        kinds.AddThemeConstantOverride("separation", 0);
        var head = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        var caption = MenuStyle.Caption("Aufträge", 12);
        caption.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        head.AddChild(caption);
        head.AddChild(new FoldButton(Fold.Missions, isLow: true, () => kinds.Visible = !Fold.Missions.IsShut));
        rows.AddChild(HudPlate.Inset(head, 9, 3));
        rows.AddChild(kinds);
        foreach (var (kind, shortcut) in new[] { (MissionKind.HoldLine, Controls.MissionLine), (MissionKind.SecureArea, Controls.MissionArea), (MissionKind.Attack, Controls.MissionAttack) })
        {
            var button = new KeyButton(shortcut, [MissionPlans.NameOf(kind)]);
            button.Pressed += () => MissionPicked?.Invoke(kind);
            _missionButtons[kind] = button;
            kinds.AddChild(MenuStyle.Rule());
            kinds.AddChild(button);
        }
        var missions = new HudPlate { CustomMinimumSize = new Vector2(176, 0) };
        missions.AddChild(rows);
        Add(missions, Control.LayoutPreset.BottomRight, Control.GrowDirection.Begin, Control.GrowDirection.Begin);
        return missions;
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
    public Rect2 PlaceOf(ScreenPart part)
    {
        // A button on a folded plate does not show, but the plate does.
        var place = _parts[part];
        while (!place.IsVisibleInTree() && place.GetParent() is Control around) place = around;
        return place.GetGlobalRect();
    }

    /// <summary>Where the overlay lies on the screen just now, so that signs and names keep out of it.</summary>
    public IReadOnlyList<Rect2> Areas => _areas;

    /// <summary>True while it can be set how the selected squads go about their orders.</summary>
    public bool IsConductOpen => _plate.IsConductOpen;

    public void ToggleConduct() => _plate.ToggleConduct();

    /// <summary>Tells the selected squads to do something where they are.</summary>
    public void Do(Deed deed) => _plate.Do(deed);

    public void ShowPaused(bool paused)
    {
        _paused.Visible = paused;
        // All of them stand below the clock.
        if (_news is not null) _news.Visible = !paused;
        if (_lessonHint is not null) _lessonHint.IsHeld = paused;
    }

    /// <summary>Marks the kind of mission that is being drawn.</summary>
    public void ShowMission(MissionKind? drawn)
    {
        foreach (var (kind, button) in _missionButtons) button.IsMarked = kind == drawn;
    }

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
        var own = Allies.OwnMen(session);
        _standing.Refresh();
        ListSquads();
        _operation?.Refresh();
        var men = own.ToLookup(man => man.SquadId);
        // The last man of a squad goes over to another one. Its selection is his from then on.
        var hasChangedSquad = false;
        foreach (var man in own)
        {
            hasChangedSquad |= _squadOf.TryGetValue(man.Id, out var before) && before != man.SquadId;
            _squadOf[man.Id] = man.SquadId;
        }
        if (hasChangedSquad) army.Select([.. army.Selected]);
        foreach (var squad in session.Current.Squads.Where(squad => _squads.ContainsKey(squad.Id)))
        {
            var key = Groups.Where(group => group.Value.Contains(squad.Id)).Select(group => Controls.Squads[group.Key - 1]).FirstOrDefault();
            _squads[squad.Id].Show(key, men[squad.Id].Count(man => man.IsFit), squad.Trouble, squad.Drill, army.Selected.Contains(squad.Id), DroneView.StockOf(session.Current.Air, squad.Id) ?? VehicleView.StateOf(session.Current, squad.Id), army.Leads(squad.Id),
                Seasoning.Of(men[squad.Id].Where(man => man.IsFit && man.Details is not null).Select(man => man.Details!.Experience)));
        }
        // In an operation new squads keep coming, so those of whom nobody lives make room.
        _listed = _squads.Where(entry => entry.Value.Visible = session.Current.Operation is null || men[entry.Key].Any(man => man.Wound != Wound.Dead)).Select(entry => entry.Value).ToList();
        ShareEdge();
        _squadCaption.Text = Fold.Squads.IsShut ? "" : "Deine Trupps";
        _squadPart.Visible = !IsSetup && _listed.Count > 0;
        _plate.Show(IsSetup ? [] : [.. army.Selected.SelectMany(squad => men[squad])]);
    }

    /// <summary>The list of squads takes what the radio below it leaves. The radio grows with every message, so this follows it at once.</summary>
    private void ShareEdge()
    {
        var top = _squadList.GlobalPosition.Y;
        _radio.Room = LeftEdge.ForMessages(_radio.End - _radio.HeadHeight - top, SquadScroll.LeastHeight(_listed.Count));
        _squadList.Arrange(_listed, LeftEdge.ForList(top, _radio.GlobalPosition.Y), Fold.Squads.IsShut);
    }

    /// <summary>Gives every own squad its line. In an operation squads join while it runs.</summary>
    private void ListSquads()
    {
        foreach (var squad in session.Current.Squads)
        {
            if (squad.Player != session.Player || _squads.ContainsKey(squad.Id) || Allies.NameOf(session, squad.Id) is not null) continue;
            var entry = new SquadEntry(squad.Type, _names[squad.Id], add => SquadPicked?.Invoke(squad.Id, add));
            _squads[squad.Id] = entry;
            _squadList.Add(entry);
        }
    }

    /// <summary>Supply, new squads and buildings in the upper right corner, and news below the clock.</summary>
    private void AddOperation()
    {
        _operation = new OperationPanel(session, site => views.LookAt(ClosedRoadNear(site))) { Send = command => Send(command) };
        _operation.BuildWanted += kind => BuildWanted?.Invoke(kind);
        _operation.FireWanted += kind => FireWanted?.Invoke(kind);
        Add(_operation, Control.LayoutPreset.TopRight, Control.GrowDirection.Begin, Control.GrowDirection.End);

        _news = new NewsLines(session, Show);
        _news.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        _middle.AddChild(_news);
        _top.Add(_news);
    }

    /// <summary>Takes the player to where something has happened. A road is shown where it is closed, for that is where something can be done.</summary>
    private void Show(NewsEvent news) => views.LookAt(news.News == News.RoadCut ? ClosedRoadNear(news.Place) : news.Place);

    private void Add(Control content, Control.LayoutPreset place, Control.GrowDirection horizontal, Control.GrowDirection vertical)
    {
        AddChild(content);
        content.SetAnchorsAndOffsetsPreset(place, margin: Margin);
        content.GrowHorizontal = horizontal;
        content.GrowVertical = vertical;
    }
}
