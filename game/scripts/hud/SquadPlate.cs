using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Net;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// The selected squads in the middle of the lower edge: who they are, how their men are, and all they can be told
/// without a target. What needs one stands on the <see cref="OrderCard"/> at the target, and only there.
/// </summary>
public partial class SquadPlate : HudPlate
{
    private const float LeastWidth = 680;

    private readonly IGameSession _session;
    private readonly ArmyView _army;
    private readonly SquadNames _names;
    private readonly Label _name = MenuStyle.Text("", 21, MenuStyle.Light);
    private readonly Label _kind = MenuStyle.Text("", 13, MenuStyle.FaintLight);
    private readonly HBoxContainer _men = new() { MouseFilter = MouseFilterEnum.Ignore };
    private readonly Label _about = MenuStyle.Text("", 13, MenuStyle.Light);
    private readonly VBoxContainer _conduct = new() { Visible = false, MouseFilter = MouseFilterEnum.Ignore };
    private readonly List<(Setting Setting, ChoiceRow Row)> _choices = [];
    private readonly VBoxContainer _deeds = new() { MouseFilter = MouseFilterEnum.Ignore };
    private readonly KeyButton _dismount;
    private readonly KeyButton _handOver;

    public SquadPlate(IGameSession session, ArmyView army, SquadNames names)
    {
        (_session, _army, _names) = (session, army, names);
        CustomMinimumSize = new Vector2(LeastWidth, 0);
        var rows = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        rows.AddThemeConstantOverride("separation", 0);
        AddChild(rows);

        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        head.AddThemeConstantOverride("separation", 14);
        var title = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(118, 0), Alignment = BoxContainer.AlignmentMode.Center };
        title.AddThemeConstantOverride("separation", -2);
        _name.LabelSettings.Font = MenuStyle.Bold;
        title.AddChild(_name);
        title.AddChild(_kind);
        head.AddChild(title);
        _men.AddThemeConstantOverride("separation", 1);
        head.AddChild(_men);
        _about.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _about.MaxLinesVisible = 3;
        _about.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _about.VerticalAlignment = VerticalAlignment.Center;
        _about.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _about.SizeFlagsVertical = SizeFlags.Fill;
        _about.LabelSettings.LineSpacing = -1;
        head.AddChild(_about);
        rows.AddChild(Inset(head, 12, 6));

        _conduct.AddThemeConstantOverride("separation", 5);
        var conduct = Inset(_conduct, 12, 9);
        _conduct.VisibilityChanged += () => conduct.Visible = _conduct.Visible;
        conduct.Visible = false;
        rows.AddChild(MenuStyle.Rule());
        rows.AddChild(conduct);
        AddChoices();

        var line = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        line.AddThemeConstantOverride("separation", 0);
        _deeds.AddThemeConstantOverride("separation", 0);
        _deeds.AddChild(MenuStyle.Rule());
        _deeds.AddChild(line);
        rows.AddChild(_deeds);
        Conduct = Add(Controls.OpenCard, "Verhalten", ToggleConduct);
        Add(Controls.Stop, "Anhalten", () => Send(new StopCommand([.. _army.Selected])));
        Add(Controls.Recover, "Bergen", () => Do(Deed.Recover));
        Add(Controls.BreakAway, "Zurückziehen", () => Do(Deed.BreakAway));
        _dismount = Add(Controls.Dismount, "Absitzen", () => Do(Deed.Dismount));
        _handOver = Add(Controls.HandOver, "Übergeben", () => HandOverWanted?.Invoke());
        Reach = Add(Controls.ShowReach, "Schussfeld", () => { });
        head.AddChild(new FoldButton(Fold.Plate, isLow: true, ShowDeeds));
        Visible = false;

        KeyButton Add(Shortcut shortcut, string text, Action press)
        {
            var button = new KeyButton(shortcut, [text]) { SizeFlagsHorizontal = SizeFlags.ExpandFill, IsCentred = true }.Pressing(press);
            line.AddChild(button);
            return button;
        }
    }

    /// <summary>The button that opens how the squads go about their orders.</summary>
    public KeyButton Conduct { get; }

    /// <summary>Shows the field of fire as long as it is held.</summary>
    public KeyButton Reach { get; }

    /// <summary>True while it can be set how the squads go about their orders.</summary>
    public bool IsConductOpen => _conduct.Visible && IsVisibleInTree();

    public event Action? HandOverWanted;

    /// <summary>Where commands go. During a pause they wait there.</summary>
    public Action<Command> Send { get; set; } = _ => { };

    /// <summary>What only makes sense where the squads are, not at a target.</summary>
    public static Shortcut? ShortcutOf(Deed deed) => deed switch
    {
        Deed.Recover => Controls.Recover,
        Deed.BreakAway => Controls.BreakAway,
        Deed.Dismount => Controls.Dismount,
        _ => null,
    };

    /// <summary>Tells the selected squads to do something where they are.</summary>
    public void Do(Deed deed)
    {
        if (_army.Selected.Count == 0 || !_session.CanCommand || deed == Deed.Dismount && !_army.CanDismount) return;
        Send(new ActCommand([.. _army.Selected], deed, default));
    }

    public void ToggleConduct()
    {
        if (!Visible || !_session.CanCommand) return;
        _conduct.Visible = !_conduct.Visible;
        Conduct.IsMarked = _conduct.Visible;
    }

    public override void _Input(InputEvent input)
    {
        if (!IsConductOpen || Controls.AreTaken || !input.IsActionPressed("ui_cancel")) return;
        ToggleConduct();
        GetViewport().SetInputAsHandled();
    }

    /// <param name="men">All men of the selected squads.</param>
    public void Show(List<SoldierState> men)
    {
        Visible = men.Count > 0;
        if (men.Count == 0) return;
        var squads = _session.Current.Squads.Where(squad => _army.Selected.Contains(squad.Id)).ToList();
        ShowDeeds();
        _handOver.Visible = _session is ISharedLead { IsShared: true };
        _dismount.Visible = _army.CanDismount;
        if (_conduct.Visible) ShowChoices();

        if (squads is not [var one])
        {
            foreach (var figure in _men.GetChildren()) ((Control)figure).Visible = false;
            _name.Text = Words.Of($"{_army.Selected.Count} Trupps");
            _kind.Text = Words.Of($"{men.Count(man => man.IsFit)} von {men.Count} einsatzfähig") + FormationNow();
            _about.Text = string.Join(", ", squads.Where(squad => _names.TryGetValue(squad.Id, out _)).Select(squad => _names[squad.Id]));
            return;
        }
        var size = Balance.Default.Squads[one.Type].Size;
        _name.Text = _names.TryGetValue(one.Id, out var name) ? name : "";
        _kind.Text = Words.Of($"{ArmyView.TypeName(one.Type)}, {men.Count(man => man.IsFit)} von {size}") + FormationNow();
        ShowMen(men, size);
    }

    /// <summary>The key for it works without opening anything, so what it has done has to show.</summary>
    private string FormationNow()
    {
        var (setting, _) = ChoicesNow()[^1];
        return setting.Choice < 0 ? "" : ", " + Words.Of(setting.Options[setting.Choice]);
    }

    private void ShowDeeds() => _deeds.Visible = _session.CanCommand && !Fold.Plate.IsShut;

    private void AddChoices()
    {
        foreach (var (setting, _) in Conducts.Choices([], []))
        {
            var index = _choices.Count;
            var line = new HBoxContainer().Explain(setting.Help);
            var name = MenuStyle.Text(setting.Label, 13, MenuStyle.FaintLight);
            name.CustomMinimumSize = new Vector2(104, 0);
            line.AddChild(name);
            // The arrow keys belong to the camera during a battle.
            var row = new ChoiceRow(setting, 13, choice =>
            {
                setting.Choice = choice;
                Send(ChoicesNow()[index].Change(choice));
            }).WithoutFocus();
            row.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            line.AddChild(row);
            _conduct.AddChild(line);
            _choices.Add((setting, row));
        }
        _conduct.VisibilityChanged += () =>
        {
            if (_conduct.Visible) ShowChoices();
        };
    }

    private void ShowChoices()
    {
        foreach (var ((setting, row), now) in _choices.Zip(ChoicesNow()))
        {
            if (setting.Choice == now.Setting.Choice) continue;
            setting.Choice = now.Setting.Choice;
            row.MarkChoice();
        }
    }

    private List<(Setting Setting, Func<int, ConductCommand> Change)> ChoicesNow() =>
        [.. Conducts.Choices([.. _army.Selected], [.. _army.Selected.Select(_session.ConductOf)])];

    private void ShowMen(List<SoldierState> men, int size)
    {
        // New men have taken the places of the fallen. Those are not listed any more, the earliest first.
        for (var i = 0; i < men.Count && men.Count > size;)
        {
            if (men[i].Wound == Wound.Dead) men.RemoveAt(i);
            else i++;
        }
        while (_men.GetChildCount() < men.Count) _men.AddChild(new ManFigure());
        // The man under the mouse, otherwise the one who needs attention most.
        var chosen = 0;
        for (var i = 1; i < men.Count; i++)
            if (ManText.Urgency(men[i]) > ManText.Urgency(men[chosen])) chosen = i;
        for (var i = 0; i < men.Count; i++)
        {
            var figure = _men.GetChild<ManFigure>(i);
            if (figure.Visible && figure.GetGlobalRect().HasPoint(figure.GetGlobalMousePosition())) chosen = i;
        }
        for (var i = 0; i < _men.GetChildCount(); i++)
        {
            var figure = _men.GetChild<ManFigure>(i);
            figure.Visible = i < men.Count;
            if (figure.Visible) figure.Show(men[i], i == chosen);
        }
        _about.Text = VehicleView.Describe(_session.Current, men) ?? ManText.Describe(men[chosen]);
        // A third line only when it is needed, otherwise the plate stays low.
        _about.CustomMinimumSize = new Vector2(0, _about.GetLineCount() > 2 ? 3 * _about.GetLineHeight() : 0);
    }
}
