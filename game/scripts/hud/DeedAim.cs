using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// Lets the player choose the place for a deed that he has picked on the plate of the selected squads. It hears
/// clicks before the selection does.
/// </summary>
public partial class DeedAim(BattleViews views, ArmyView army, Hud hud, Planning planning) : Node
{
    private readonly ClickHint _hint = new();
    private Deed? _deed;

    public bool IsActive => _deed is not null;

    public override void _Ready()
    {
        AddChild(_hint);
        hud.DeedWanted += Begin;
    }

    public override void _Process(double delta)
    {
        if (_deed is not { } deed) return;
        if (army.Selected.Count == 0) Cancel();
        else _hint.Say(Words.Of($"{OrderCard.NameOf(deed)}: Klicke auf die Stelle. Rechtsklick bricht ab."));
    }

    public override void _UnhandledInput(InputEvent input)
    {
        if (_deed is not { } deed) return;
        switch (input)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } click:
                GetViewport().SetInputAsHandled();
                if (!click.Pressed || views.GroundAt(click.Position) is not { } ground) break;
                planning.Send(new ActCommand(SquadsFor(deed), deed, ground.ToSim()));
                Cancel();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true }:
            case InputEventKey { Pressed: true } when input.IsActionPressed("ui_cancel"):
                GetViewport().SetInputAsHandled();
                Cancel();
                break;
        }
    }

    public void Cancel()
    {
        _deed = null;
        _hint.Visible = false;
        hud.ShowAim(null);
    }

    private void Begin(Deed deed)
    {
        hud.OrderCard.Close();
        // A second click on the same button takes it back.
        var isSame = _deed == deed;
        Cancel();
        if (isSame) return;
        if (!SquadPlate.NeedsPlace(deed))
        {
            planning.Send(new ActCommand([.. army.Selected], deed, default));
            return;
        }
        _deed = deed;
        hud.ShowAim(deed);
    }

    /// <summary>Only drone teams fly.</summary>
    private int[] SquadsFor(Deed deed) => deed is Deed.Scout or Deed.DroneStrike ? hud.OrderCard.FliersAmong([.. army.Selected]) : [.. army.Selected];
}
