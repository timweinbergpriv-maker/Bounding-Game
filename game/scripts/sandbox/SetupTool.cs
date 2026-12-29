using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

/// <summary>
/// Puts squads of both sides on the practice ground, moves, turns and removes them with the mouse. It comes last in
/// the scene, so that it hears clicks before everything else.
/// </summary>
public partial class SetupTool(SandboxSetup setup, BattleViews views, ArmyView army) : Node3D
{
    private const float ClickRadius = 32;
    private const float DragPixels = 8;
    private const float MinFacingDrag = 2;
    private const float Turn = Mathf.Pi / 4;

    private readonly PlaceMarks _marks = new(setup.Map);
    private readonly CanvasLayer _layer = new() { Layer = 2 };
    private readonly Label _hint = MenuStyle.BattleText("", 16, MenuStyle.Light, bold: true);
    private readonly Label _problem = MenuStyle.BattleText("", 15, MenuStyle.Alarm, bold: true);

    private Vector2 _pressedAt;
    private SimVector? _pressedOn;
    private bool _isMoving;

    /// <summary>The side that is being set up.</summary>
    public int Side { get; private set; }

    /// <summary>The kind of squad that follows the mouse, or null while squads are being moved.</summary>
    public SquadType? Type { get; private set; }

    /// <summary>The key of the squad that was clicked, or null.</summary>
    public int? Chosen { get; private set; }

    public override void _Ready()
    {
        AddChild(_marks);
        AddChild(_layer);
        var lines = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.End };
        lines.AddThemeConstantOverride("separation", 4);
        _hint.HorizontalAlignment = _problem.HorizontalAlignment = HorizontalAlignment.Center;
        lines.AddChild(_problem);
        lines.AddChild(_hint);
        _layer.AddChild(lines);
        lines.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterBottom, margin: 28);
        lines.GrowHorizontal = Control.GrowDirection.Both;
        lines.GrowVertical = Control.GrowDirection.Begin;
    }

    public void ChooseSide(int side)
    {
        Side = side;
        Chosen = null;
    }

    /// <summary>A second click on the same kind puts it away again.</summary>
    public void Pick(SquadType type)
    {
        Type = Type == type ? null : type;
        Chosen = null;
        _pressedOn = null;
    }

    public void Remove()
    {
        if (Chosen is not { } key) return;
        Chosen = null;
        setup.Change(setup.Plan.Remove(key));
    }

    /// <summary>What was just taken back may have been the squad that is chosen.</summary>
    public void Undo()
    {
        setup.Undo();
        if (Find(Chosen) is null) Chosen = null;
    }

    public override void _Process(double delta)
    {
        var mouse = GetViewport().GetMousePosition();
        // A button that was released over the overlay does not report here.
        if (_pressedOn is not null && !Input.IsMouseButtonPressed(MouseButton.Left)) (_pressedOn, _isMoving) = (null, false);
        var isOverPanel = GetViewport().GuiGetHoveredControl() is not null && _pressedOn is null;
        var ghost = isOverPanel ? null : Ghost(mouse);
        var shown = ghost ?? Find(Chosen);
        var places = shown is null ? [] : Outline(shown);
        _marks.Show(places);
        views.Marks.Preview = places;

        _problem.Text = ghost is not null && !setup.CanPut(ghost.Type, ghost.Place) ? "Hier ist kein Platz."
            : Type is { } wanted && !setup.Plan.HasRoomFor(Side, wanted) ? Words.Of($"Mehr als {SandboxPlan.MostMen} Soldaten passen nicht auf eine Seite.")
            : "";
        _hint.Text = Type is { } type ? Words.Of($"{ArmyView.TypeName(type)}: Ein Klick setzt den Trupp. Ziehe dabei, um die Blickrichtung zu bestimmen. Rechtsklick hört auf.")
            : Find(Chosen) is { } chosen ? Words.Of($"{ArmyView.TypeName(chosen.Type)}: Ziehen verschiebt den Trupp. {NameOf(Controls.TurnBuilding)} dreht ihn, {NameOf(Controls.RemoveSquad)} nimmt ihn weg.")
            : setup.Plan.Squads.Length > 0 ? "Klicke einen Trupp an, um ihn zu ändern, oder wähle rechts einen neuen aus."
            : "Wähle rechts einen Trupp aus und setze ihn auf das Gelände.";
    }

    public override void _UnhandledInput(InputEvent input)
    {
        switch (input)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } button:
                GetViewport().SetInputAsHandled();
                if (button.Pressed) Press(button.Position);
                else Release(button.Position);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right } button:
                GetViewport().SetInputAsHandled();
                if (button.Pressed) PutAway();
                break;
            case InputEventMouseMotion motion:
                if (_pressedOn is not null && Type is null && motion.Position.DistanceTo(_pressedAt) > DragPixels) _isMoving = true;
                break;
            case InputEventKey when Controls.TurnBuilding.IsPressed(input) && Chosen is { } key:
                GetViewport().SetInputAsHandled();
                setup.Change(setup.Plan.Change(key, squad => squad with { Facing = squad.Facing + Turn }));
                break;
            case InputEventKey { Pressed: true } when input.IsActionPressed("ui_cancel") && (Type is not null || Chosen is not null):
                GetViewport().SetInputAsHandled();
                PutAway();
                break;
        }
    }

    private static string NameOf(Shortcut shortcut) => shortcut.Key == Key.None ? Words.Of("(keine Taste)") : Words.Of(shortcut.KeyName);

    private SandboxSquad? Find(int? key) => key is null ? null : setup.Plan.Squads.FirstOrDefault(squad => squad.Key == key);

    private void PutAway()
    {
        (Type, Chosen, _pressedOn, _isMoving) = (null, null, null, false);
    }

    private void Press(Vector2 screen)
    {
        if (views.GroundAt(screen) is not { } ground) return;
        (_pressedAt, _pressedOn, _isMoving) = (screen, ground.ToSim(), false);
        if (Type is null) Chosen = SquadAt(screen);
        if (Find(Chosen) is { } squad) Side = squad.Player;
    }

    private void Release(Vector2 screen)
    {
        var ghost = _pressedOn is null ? null : Ghost(screen);
        (_pressedOn, _isMoving) = (null, false);
        if (ghost is null || !setup.CanPut(ghost.Type, ghost.Place)) return;
        setup.Change(Type is null ? setup.Plan.Change(ghost.Key, _ => ghost) : setup.Plan.Add(ghost.Player, ghost.Type, ghost.Place, ghost.Facing));
    }

    /// <summary>The squad as it would stand if the button were let go there. Null if nothing is being put or moved.</summary>
    private SandboxSquad? Ghost(Vector2 screen)
    {
        if (views.GroundAt(screen) is not { } hit) return null;
        var ground = hit.ToSim();
        if (Type is { } type)
        {
            var place = _pressedOn ?? ground;
            var isTurning = _pressedOn is not null && screen.DistanceTo(_pressedAt) > DragPixels && SimVector.Distance(ground, place) > MinFacingDrag;
            return new SandboxSquad(-1, Side, type, place, isTurning ? Formations.Facing(ground - place) : TowardsEnemy(place));
        }
        // It stays where it was taken hold of under the mouse.
        return _isMoving && _pressedOn is { } from && Find(Chosen) is { } squad ? squad with { Place = squad.Place + ground - from } : null;
    }

    /// <summary>Towards the squads of the other side, or where that side usually begins.</summary>
    private float TowardsEnemy(SimVector place)
    {
        var others = setup.Plan.Squads.Where(squad => squad.Player != Side).ToList();
        var enemy = others.Count == 0 ? Armies.Start(setup.Map, 1 - Side) : others.MinBy(squad => SimVector.Distance(squad.Place, place))!.Place;
        return SimVector.Distance(enemy, place) < 1 ? 0 : Formations.Facing(enemy - place);
    }

    /// <summary>The squad of either side whose man or sign is there.</summary>
    private int? SquadAt(Vector2 screen)
    {
        if (views.SquadAt(screen) is { } own) return own;
        if (views.EnemyAt(screen) is { } enemy)
            return setup.Current.Soldiers.Where(man => man.Player != setup.Player).MinBy(man => SimVector.Distance(man.Position, enemy)) is { SquadId: var squad } ? squad : null;
        var near = setup.Current.Soldiers.Select(man => (man.SquadId, Chest: army.PlaceOf(man) + Vector3.Up * man.Height * 0.65f))
            .Where(man => !views.IsBehind(man.Chest)).Select(man => (man.SquadId, Distance: views.ToScreen(man.Chest).DistanceTo(screen)))
            .Where(man => man.Distance < ClickRadius).OrderBy(man => man.Distance).ToList();
        return near.Count == 0 ? null : near[0].SquadId;
    }

    /// <summary>One arrow for every man, or the four corners and the front of a vehicle.</summary>
    private static List<(SimVector Place, float Facing)> Outline(SandboxSquad squad)
    {
        var values = Balance.Default.Squads[squad.Type];
        if (values.Vehicle is null) return [.. Formations.Slots(Conduct.Standard.Formation, values.Size, squad.Place, squad.Facing).Select(place => (place, squad.Facing))];
        var (ahead, right) = (Formations.Direction(squad.Facing), Formations.Right(squad.Facing));
        return [.. new[] { (-3.5f, -2f), (-3.5f, 2f), (3.5f, -2f), (3.5f, 2f), (5.5f, 0f) }.Select(corner => (squad.Place + ahead * corner.Item1 + right * corner.Item2, squad.Facing))];
    }
}
