using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Net;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>The selected squads in the middle of the lower edge: who they are, how their men are, how they go about orders, and what they can do.</summary>
public partial class SquadPlate : HudPlate
{
    private const float LeastWidth = 780;

    /// <summary>In this order. All but the marked ones need a place, which is chosen with a click afterwards.</summary>
    private static readonly (Shortcut Shortcut, Deed Deed)[] Deeds =
    [
        (Controls.Suppress, Deed.Suppress), (Controls.Smoke, Deed.Smoke), (Controls.Storm, Deed.Storm), (Controls.Grenade, Deed.Grenade),
        (Controls.Bombard, Deed.Bombard), (Controls.Scout, Deed.Scout), (Controls.DroneStrike, Deed.DroneStrike),
        (Controls.Recover, Deed.Recover), (Controls.BreakAway, Deed.BreakAway), (Controls.Dismount, Deed.Dismount),
    ];

    private readonly IGameSession _session;
    private readonly ArmyView _army;
    private readonly SquadNames _names;
    private readonly Label _name = MenuStyle.Text("", 24, MenuStyle.Light);
    private readonly Label _kind = MenuStyle.Text("", 14, MenuStyle.FaintLight);
    private readonly HBoxContainer _men = new() { MouseFilter = MouseFilterEnum.Ignore };
    private readonly Label _line = MenuStyle.Text("", 15, MenuStyle.Light);
    private readonly HBoxContainer _deeds = new() { MouseFilter = MouseFilterEnum.Ignore };
    private readonly Dictionary<Deed, KeyButton> _buttons = [];
    private readonly KeyButton _handOver = new(Controls.HandOver, ["Übergeben"]) { SizeFlagsHorizontal = SizeFlags.ExpandFill };

    public SquadPlate(IGameSession session, ArmyView army, SquadNames names)
    {
        (_session, _army, _names) = (session, army, names);
        CustomMinimumSize = new Vector2(LeastWidth, 0);
        var rows = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        rows.AddThemeConstantOverride("separation", 0);
        AddChild(rows);

        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        head.AddThemeConstantOverride("separation", 18);
        var title = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(150, 0), Alignment = BoxContainer.AlignmentMode.Center };
        title.AddThemeConstantOverride("separation", -2);
        _name.LabelSettings.Font = MenuStyle.Bold;
        title.AddChild(_name);
        title.AddChild(_kind);
        head.AddChild(title);
        _men.AddThemeConstantOverride("separation", 2);
        _men.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        head.AddChild(_men);
        Conduct = new ConductButton(() => CardWanted?.Invoke());
        head.AddChild(Conduct);
        rows.AddChild(Inset(head, 14, 8));

        _line.ClipText = true;
        _line.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        var line = Inset(_line, 14, 0);
        line.AddThemeConstantOverride("margin_bottom", 8);
        rows.AddChild(line);

        _deeds.AddThemeConstantOverride("separation", 0);
        rows.AddChild(MenuStyle.Rule());
        rows.AddChild(_deeds);
        foreach (var (shortcut, deed) in Deeds)
        {
            // Without the order card the number keys select squads.
            var button = new KeyButton(shortcut, [shortcut.Label]) { ShowsKey = false, SizeFlagsHorizontal = SizeFlags.ExpandFill };
            button.Pressed += () => DeedWanted?.Invoke(deed);
            _buttons[deed] = button;
            _deeds.AddChild(button);
        }
        _handOver.Pressed += () => HandOverWanted?.Invoke();
        _deeds.AddChild(_handOver);
        Visible = false;
    }

    public ConductButton Conduct { get; }

    public event Action? CardWanted;
    public event Action? HandOverWanted;

    /// <summary>Raised with what the selected squads are to do.</summary>
    public event Action<Deed>? DeedWanted;

    /// <summary>Whether a deed only makes sense at a place.</summary>
    public static bool NeedsPlace(Deed deed) => deed is not (Deed.Recover or Deed.BreakAway or Deed.Dismount);

    /// <summary>Marks the deed whose place is being chosen.</summary>
    public void Mark(Deed? aimed)
    {
        foreach (var (deed, button) in _buttons) button.IsMarked = deed == aimed;
    }

    /// <param name="men">All men of the selected squads.</param>
    public void Show(List<SoldierState> men)
    {
        Visible = men.Count > 0;
        if (men.Count == 0) return;
        var squads = _session.Current.Squads.Where(squad => _army.Selected.Contains(squad.Id)).ToList();
        var canCommand = _session.CanCommand;
        _deeds.Visible = Conduct.Visible = canCommand;
        _handOver.Visible = _session is ISharedLead { IsShared: true };
        _buttons[Deed.Bombard].Visible = _army.HasHeavyWeapon;
        _buttons[Deed.Dismount].Visible = _army.CanDismount;
        _buttons[Deed.Scout].Visible = _buttons[Deed.DroneStrike].Visible = squads.Any(squad => squad.Type == SquadType.Drone);
        var conducts = Conducts.Choices([], [.. _army.Selected.Select(_session.ConductOf)])
            .Select(choice => choice.Setting.Choice < 0 ? Words.Of($"{choice.Setting.Label} gemischt") : Words.Of(choice.Setting.Options[choice.Setting.Choice])).ToList();
        // How they go and when they fire, then how free they are and how they stand.
        Conduct.Show(Words.Of($"Vorgehen: {conducts[0]}, Feuer: {conducts[2]}"), Words.Of($"Eigenständig: {conducts[1]}, {conducts[3]}"));

        if (squads is not [var one])
        {
            foreach (var figure in _men.GetChildren()) ((Control)figure).Visible = false;
            _name.Text = Words.Of($"{_army.Selected.Count} Trupps");
            _kind.Text = Words.Of($"{men.Count(man => man.IsFit)} von {men.Count} einsatzfähig");
            _line.Text = string.Join(", ", squads.Where(squad => _names.TryGetValue(squad.Id, out _)).Select(squad => _names[squad.Id]));
            return;
        }
        var size = Balance.Default.Squads[one.Type].Size;
        _name.Text = _names.TryGetValue(one.Id, out var name) ? name : "";
        _kind.Text = Words.Of($"{ArmyView.TypeName(one.Type)}, {men.Count(man => man.IsFit)} von {size}");
        ShowMen(men, size);
    }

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
        _line.Text = VehicleView.Describe(_session.Current, men) ?? ManText.Describe(men[chosen]);
    }
}
