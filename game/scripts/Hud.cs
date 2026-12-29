using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Net;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Flat overlay in white on darkened edges: squads, situation, map and the men of the selection.</summary>
public partial class Hud(IGameSession session, ArmyView army, Situation situation, BattleViews views) : CanvasLayer
{
    private const double SecondsBetweenUpdates = 0.2;
    private const int Margin = 20;

    private const int BarRoom = 96;
    private const int MiniMapSize = 184;

    /// <summary>What the radio needs above the small map when it is full, with a gap.</summary>
    private const float RadioRoom = 175;

    private readonly SquadScroll _squadList = new();
    private readonly List<Rect2> _areas = [];
    private readonly List<Control> _top = [];
    private readonly Dictionary<int, SquadEntry> _squads = [];
    private readonly SquadNames _names = new(session);
    private OperationPanel? _operation;
    private NewsLines? _news;
    private readonly Label _time = MenuStyle.BattleText("", 18, MenuStyle.Light, bold: true);
    private readonly Label _strength = MenuStyle.BattleText("", 17, MenuStyle.FaintLight);
    private readonly Label _framesPerSecond = MenuStyle.BattleText("", 15, MenuStyle.FaintLight);
    private readonly HBoxContainer _men = new();
    private readonly Label _line = MenuStyle.BattleText("", 16, MenuStyle.FaintLight);
    private readonly VBoxContainer _paused = new() { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly Heading _pausedTitle = new("Pause", 56, MenuStyle.Light) { SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter, MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly Label _pausedHint = MenuStyle.BattleText("", 16, MenuStyle.Light, bold: true);
    private readonly Panel _box = new() { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
    private Control _topShade = null!;
    private Control _bottomShade = null!;
    private readonly Button _plans = new KeyButton(Controls.ShowPlans, [Controls.ShowPlans.Label]);
    private readonly Button _reach = new KeyButton(Controls.ShowReach, [Controls.ShowReach.Label]);
    private readonly HBoxContainer _missions = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly Dictionary<MissionKind, KeyButton> _missionButtons = [];
    private readonly Dictionary<ScreenPart, Control> _parts = [];
    private readonly HBoxContainer _cardRow = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly KeyButton _handOver = new(Controls.HandOver, ["Übergeben"]) { TextSize = 16, Air = 3, Visible = false };
    private readonly Label _conduct = MenuStyle.BattleText("", 15, MenuStyle.FaintLight);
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

    /// <summary>Raised in an operation when the player wants to choose a place for a building.</summary>
    public event Action<StructureKind>? BuildWanted;

    /// <summary>Raised in an operation when the player wants to choose a target for the artillery.</summary>
    public event Action<FireKind>? FireWanted;

    /// <summary>What stands in the upper right corner instead of the supply of an operation.</summary>
    public Control? Corner { get; init; }

    /// <summary>What stands beside the clock.</summary>
    public Control? BesideClock { get; init; }

    /// <summary>True while a match is only being set up: then there are no squads to lead and no time to show.</summary>
    /// <summary>A bar of its own below the clock. What else stands there moves down.</summary>
    public Control? BelowClock { get; init; }

    /// <summary>What the players of a network match write to each other. It sits above the buttons in the lower right corner.</summary>
    public ChatBox? Chat { get; init; }

    /// <summary>Places that the players of the own side point out to each other, for the small map.</summary>
    public TeamPointers? Pointers { get; init; }

    private bool IsSetup => session is SandboxSetup;

    /// <summary>Where the commands of the overlay go. During a pause they wait there.</summary>
    public Action<Command> Send { get; set; } = session.Send;

    public override void _Ready()
    {
        AddShade();
        AddChild(new SoftShade(() => _squadList.Visible ? _squadList.GetGlobalRect() : null));
        if (BelowClock is not null) AddChild(new SoftShade(() => BelowClock.GetGlobalRect()));

        _squadList.Position = new Vector2(Margin, Margin);
        AddChild(_squadList);
        ListSquads();

        var numbers = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        numbers.AddThemeConstantOverride("separation", 26);
        numbers.AddChild(_time);
        numbers.AddChild(_strength);
        if (ConditionText.Of(session.Map) is { } conditions) numbers.AddChild(MenuStyle.BattleText(conditions, 16, MenuStyle.FaintLight));
        Add(numbers, Control.LayoutPreset.CenterTop, Control.GrowDirection.Both, Control.GrowDirection.End);
        if (BesideClock is not null) numbers.AddChild(BesideClock);
        numbers.AddChild(_framesPerSecond);
        _top.Add(numbers);
        _paused.AddThemeConstantOverride("separation", 10);
        _paused.AddChild(_pausedTitle);
        (_pausedHint.LabelSettings.OutlineSize, _pausedHint.LabelSettings.OutlineColor) = (10, new Color(MenuStyle.Night, 0.85f));
        _paused.AddChild(_pausedHint);
        Add(_paused, Control.LayoutPreset.CenterTop, Control.GrowDirection.Both, Control.GrowDirection.End);
        _paused.OffsetTop += 44;
        if (BelowClock is not null)
        {
            Add(BelowClock, Control.LayoutPreset.CenterTop, Control.GrowDirection.Both, Control.GrowDirection.End);
            BelowClock.OffsetTop += 34;
            _paused.OffsetTop += BarRoom;
            _top.Add(BelowClock);
        }
        if (session.Current.Operation is not null) AddOperation();
        if (Corner is not null)
        {
            AddChild(new SoftShade(() => Corner.GetGlobalRect()));
            Add(Corner, Control.LayoutPreset.TopRight, Control.GrowDirection.Begin, Control.GrowDirection.End);
            _top.Add(Corner);
        }

        var miniMap = new MiniMap(session, army, situation, views) { CustomMinimumSize = new Vector2(MiniMapSize, MiniMapSize), Pointers = Pointers };
        Add(miniMap, Control.LayoutPreset.BottomLeft, Control.GrowDirection.End, Control.GrowDirection.Begin);

        var view = new KeyButton(Controls.ToggleMap, ["Ansicht: 3D", "Ansicht: Karte"], () => views.IsMap ? 1 : 0);
        view.Pressed += () => views.Switch(!views.IsMap);
        var buttons = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        buttons.AddThemeConstantOverride("separation", 28);
        buttons.AddChild(_reach);
        buttons.AddChild(_plans);
        buttons.AddChild(view);
        Add(buttons, Control.LayoutPreset.BottomRight, Control.GrowDirection.Begin, Control.GrowDirection.Begin);

        var radio = new RadioLog(session, squad => SquadPicked?.Invoke(squad, false));
        Add(radio, Control.LayoutPreset.BottomLeft, Control.GrowDirection.End, Control.GrowDirection.Begin);
        radio.OffsetTop = radio.OffsetBottom = -(Margin + MiniMapSize + 14);

        var selection = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _men.MouseFilter = Control.MouseFilterEnum.Ignore;
        _men.AddThemeConstantOverride("separation", 10);
        selection.AddThemeConstantOverride("separation", 6);
        selection.AddChild(_men);
        selection.AddChild(_line);
        var card = new KeyButton(Controls.OpenCard, [Controls.OpenCard.Label]) { TextSize = 16, Air = 3 };
        card.Pressed += () => CardWanted?.Invoke();
        _cardRow.AddThemeConstantOverride("separation", 24);
        _cardRow.AddChild(card);
        _handOver.Pressed += () => HandOverWanted?.Invoke();
        _cardRow.AddChild(_handOver);
        _cardRow.AddChild(_conduct);
        selection.AddChild(_cardRow);
        Add(selection, Control.LayoutPreset.BottomLeft, Control.GrowDirection.End, Control.GrowDirection.Begin);
        selection.OffsetLeft = selection.OffsetRight = Margin + MiniMapSize + 32;

        _missions.AddThemeConstantOverride("separation", 28);
        _missions.AddChild(new FoldButton("Aufträge", GameSettings.MissionMenu,
            "Klappt die Knöpfe für Aufträge ein oder wieder aus. Die Tasten dafür gehen auch, wenn sie eingeklappt sind."));
        foreach (var (kind, shortcut) in new[] { (MissionKind.HoldLine, Controls.MissionLine), (MissionKind.SecureArea, Controls.MissionArea), (MissionKind.Attack, Controls.MissionAttack) })
        {
            var button = new KeyButton(shortcut, [MissionPlans.NameOf(kind)]);
            button.Pressed += () => MissionPicked?.Invoke(kind);
            _missionButtons[kind] = button;
            _missions.AddChild(button);
        }
        // One row above the buttons for the plans and the view.
        Add(_missions, Control.LayoutPreset.BottomRight, Control.GrowDirection.Begin, Control.GrowDirection.Begin);
        _missions.OffsetTop = _missions.OffsetBottom = -(Margin + 38);
        GameSettings.Changed += FoldMissions;
        FoldMissions();
        if (Chat is not null)
        {
            // Above both rows of buttons.
            Add(Chat, Control.LayoutPreset.BottomRight, Control.GrowDirection.Begin, Control.GrowDirection.Begin);
            Chat.OffsetTop = Chat.OffsetBottom = -(Margin + 2 * 38 + 10);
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
            (ScreenPart.SquadList, _squadList), (ScreenPart.MiniMap, miniMap), (ScreenPart.Radio, radio), (ScreenPart.Men, selection),
            (ScreenPart.PlansButton, _plans), (ScreenPart.ReachButton, _reach), (ScreenPart.ViewButton, view), (ScreenPart.CardButton, card),
            (ScreenPart.MissionButtons, _missions),
        }) _parts[part] = control;
        if (_operation is not null) _parts[ScreenPart.Operation] = _operation;
        if (!session.CanCommand) _missions.Hide();
        if (IsSetup)
        {
            foreach (var part in new Control[] { _squadList, numbers, radio, selection, _missions, _plans, _reach }) part.Hide();
            // The row hangs on its right end, so it has to be told to shrink.
            buttons.ResetSize();
        }
        Refresh();
    }

    public override void _ExitTree() => GameSettings.Changed -= FoldMissions;

    public override void _Process(double delta)
    {
        FitShade();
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

    /// <summary>Lower left corner of the order card without a target: beside the radio and above the men, so it hides neither.</summary>
    public Vector2 CardCorner => new(420, _time.GetViewportRect().Size.Y - 150);

    public void ShowPaused(bool paused)
    {
        _paused.Visible = paused;
        // Both stand below the clock.
        if (_news is not null) _news.Visible = !paused;
    }

    /// <summary>Underlines the kind of mission that is being drawn.</summary>
    private void FoldMissions()
    {
        foreach (var button in _missionButtons.Values) button.Visible = GameSettings.MissionMenu.Choice == 0;
        // The row hangs on its right end, so it has to be told to shrink.
        _missions.ResetSize();
    }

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
        var seconds = (int)((session.Current.Operation?.Result?.Tick ?? session.Current.Tick) * Simulation.TickSeconds);
        var own = session.Current.Soldiers.Where(man => man.Player == session.Player).ToList();
        _time.Text = $"{seconds / 60}:{seconds % 60:00}";
        _strength.Text = session.Current.Sandbox is { } sandbox
            ? Words.Of($"Deine Seite {sandbox.Fit[0]} von {sandbox.Men[0]}, Gegner {sandbox.Fit[1]} von {sandbox.Men[1]}")
            : Words.Of($"Einsatzfähig {own.Count(man => man.Wound < Wound.Critical)} von {own.Count}");
        _framesPerSecond.Visible = GameSettings.ShowFrameRate.Pick(true, false);
        _framesPerSecond.Text = Words.Of($"{Engine.GetFramesPerSecond():0} Bilder/s");

        ListSquads();
        _operation?.Refresh();
        var men = own.ToLookup(man => man.SquadId);
        foreach (var squad in session.Current.Squads.Where(squad => _squads.ContainsKey(squad.Id)))
        {
            var key = Groups.Where(group => group.Value.Contains(squad.Id)).Select(group => Controls.Squads[group.Key - 1]).FirstOrDefault();
            _squads[squad.Id].Show(key, men[squad.Id].Count(man => man.Wound < Wound.Critical), squad.Trouble, squad.Drill, army.Selected.Contains(squad.Id), DroneView.StockOf(session.Current.Air, squad.Id) ?? VehicleView.StateOf(session.Current, squad.Id), army.Leads(squad.Id));
        }
        // In an operation new squads keep coming, so those of whom nobody lives make room.
        var listed = _squads.Where(entry => entry.Value.Visible = session.Current.Operation is null || men[entry.Key].Any(man => man.Wound != Wound.Dead)).Select(entry => entry.Value).ToList();
        _squadList.Arrange(listed, _time.GetViewportRect().Size.Y - 2 * Margin - MiniMapSize - RadioRoom);
        ShowSelection(army.Selected.SelectMany(squad => men[squad]).ToList());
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
        AddChild(new SoftShade(() => _operation!.IsOpen ? _operation.GetGlobalRect() : null));
        _operation = new OperationPanel(session) { Send = command => Send(command) };
        _operation.BuildWanted += kind => BuildWanted?.Invoke(kind);
        _operation.FireWanted += kind => FireWanted?.Invoke(kind);
        Add(_operation, Control.LayoutPreset.TopRight, Control.GrowDirection.Begin, Control.GrowDirection.End);

        _news = new NewsLines(session);
        Add(_news, Control.LayoutPreset.CenterTop, Control.GrowDirection.Both, Control.GrowDirection.End);
        _news.OffsetTop += 34 + (BelowClock is null ? 0 : BarRoom);
        _top.Add(_news);
    }

    private void ShowSelection(List<SoldierState> men)
    {
        _cardRow.Visible = men.Count > 0 && session.CanCommand;
        _handOver.Visible = session is ISharedLead { IsShared: true };
        if (men.Count > 0) _conduct.Text = Conducts.Describe([.. army.Selected.Select(session.ConductOf)]);
        var isOneSquad = army.Selected.Count == 1;
        // New men have taken the places of the fallen. Those are not listed any more, the earliest first.
        if (isOneSquad && men.Count > 0 && session.Current.Squads.FirstOrDefault(squad => squad.Id == men[0].SquadId) is { Player: >= 0 } one)
            for (var i = 0; i < men.Count && men.Count > Balance.Default.Squads[one.Type].Size;)
            {
                if (men[i].Wound == Wound.Dead) men.RemoveAt(i);
                else i++;
            }
        var count = isOneSquad ? men.Count : 0;
        while (_men.GetChildCount() < count) _men.AddChild(new ManFigure());
        for (var i = count; i < _men.GetChildCount(); i++) _men.GetChild<ManFigure>(i).Visible = false;

        if (!isOneSquad || men.Count == 0)
        {
            _line.Text = men.Count == 0 ? "" : Words.Of($"{army.Selected.Count} Trupps ausgewählt.");
            return;
        }
        // The man under the mouse, otherwise the one who needs attention most.
        var chosen = 0;
        for (var i = 1; i < count; i++)
            if (ManText.Urgency(men[i]) > ManText.Urgency(men[chosen])) chosen = i;
        for (var i = 0; i < count; i++)
        {
            var figure = _men.GetChild<ManFigure>(i);
            if (figure.Visible && figure.GetGlobalRect().HasPoint(figure.GetGlobalMousePosition())) chosen = i;
        }
        for (var i = 0; i < count; i++)
        {
            var figure = _men.GetChild<ManFigure>(i);
            figure.Visible = true;
            figure.Show(men[i], i == chosen);
        }
        _line.Text = VehicleView.Describe(session.Current, men) ?? ManText.Describe(men[chosen]);
    }

    /// <summary>Darkens the edges of the picture, so that white text can stand there without boxes.</summary>
    private void AddShade()
    {
        var top = MenuStyle.Fade(MenuStyle.Night, [0, 0.4f, 1], [0.75f, 0.5f, 0], Vector2.Zero, Vector2.Down);
        var bottom = MenuStyle.Fade(MenuStyle.Night, [0, 0.5f, 1], [0, 0.45f, 0.75f], Vector2.Zero, Vector2.Down);
        var corner = MenuStyle.Fade(MenuStyle.Night, [0, 0.6f, 1], [0.7f, 0.55f, 0], Vector2.Down, Vector2.One, radial: true);
        foreach (var (shade, place) in new[] { (top, Control.LayoutPreset.TopWide), (bottom, Control.LayoutPreset.BottomWide), (corner, Control.LayoutPreset.BottomLeft) })
        {
            AddChild(shade);
            shade.SetAnchorsAndOffsetsPreset(place);
        }
        (_topShade, _bottomShade) = (top, bottom);
        FitShade();
        corner.OffsetRight = 560;
        corner.OffsetTop = -480;
    }

    /// <summary>On the map the shade is lower, because it would darken signs at the edge of the sheet, and the title stands dark on the paper.</summary>
    private void FitShade()
    {
        _topShade.OffsetBottom = Mathf.Lerp(110, 80, views.Share);
        _bottomShade.OffsetTop = Mathf.Lerp(-230, -130, views.Share);
        _pausedTitle.Outline = 0.85f * views.Share;
    }

    private void Add(Control content, Control.LayoutPreset place, Control.GrowDirection horizontal, Control.GrowDirection vertical)
    {
        AddChild(content);
        content.SetAnchorsAndOffsetsPreset(place, margin: Margin);
        content.GrowHorizontal = horizontal;
        content.GrowVertical = vertical;
    }
}
