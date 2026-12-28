using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>The signs above the squads on the battlefield and, from nearby, those above single men.</summary>
public partial class SignLayer(IGameSession session, ArmyView army, Situation situation, CameraRig camera) : Control
{
    private const float SquadHeight = 26;
    private const float ManHeight = 19;

    /// <summary>Metres from the camera at which the signs of single men fade out.</summary>
    private const float ManFades = 55;
    private const float ManGone = 75;

    /// <summary>Metres from the camera to the ground beyond which only selected squads tell what they do.</summary>
    private const float NotesGone = 60;

    private readonly SignStack _stack = new();
    private float _seconds;

    /// <summary>What an operation shows on top of the battlefield.</summary>
    public OperationMarks? Operation { get; set; }

    public int? SquadAt(Vector2 screen) => _stack.SquadAt(screen);

    public override void _Ready() => MouseFilter = MouseFilterEnum.Ignore;

    public override void _Process(double delta)
    {
        _seconds = (float)delta;
        QueueRedraw();
    }

    public override void _Draw()
    {
        Operation?.DrawOnBattlefield(this, camera);
        DrawMen();
        var signs = situation.Signs()
            .Select(sign => (Sign: sign, Head: sign.Place + Vector3.Up * 2.6f)).Where(item => !camera.IsBehind(item.Head))
            .Select(item => (item.Sign, camera.ToScreen(item.Head) + Vector2.Up * 14));
        _stack.Draw(this, signs, army.Selected, SquadHeight, isOnPaper: false, _seconds, hasAllNotes: IsNear());
    }

    /// <summary>From high above there is no room to write what every squad is doing. The list on the left tells it too.</summary>
    private bool IsNear() => GetViewport().GetCamera3D() is { } eye && camera.GroundAt(GetViewportRect().Size / 2) is { } ground
        && eye.GlobalPosition.DistanceTo(ground) < NotesGone;

    /// <summary>Only for the selected squads, so that the picture stays calm.</summary>
    private void DrawMen()
    {
        if (GetViewport().GetCamera3D() is not { } eye) return;
        var types = session.Current.Squads.ToDictionary(squad => squad.Id, squad => squad.Type);
        var picture = GetViewportRect().Grow(100);
        foreach (var man in session.Current.Soldiers)
        {
            if (man.Wound >= Wound.Critical || !army.Selected.Contains(man.SquadId)) continue;
            var head = army.PlaceOf(man) + Vector3.Up * (man.Height + 0.25f);
            var alpha = Mathf.InverseLerp(ManGone, ManFades, eye.GlobalPosition.DistanceTo(head));
            if (alpha <= 0 || camera.IsBehind(head)) continue;
            var place = camera.ToScreen(head);
            if (!picture.HasPoint(place)) continue;
            // Someone in distress already has a mark there.
            var above = ManHeight * 0.6f + (SoldierView.AlertOf(man).Text.Length > 0 ? 26 : 4);
            TacticalSign.OfMan(man, types[man.SquadId]).Draw(this, place + Vector2.Up * above, ManHeight, Mathf.Min(1, alpha));
        }
    }
}
