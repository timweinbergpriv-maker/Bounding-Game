using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>The signs above the squads on the battlefield and, from nearby, those above single men.</summary>
public partial class SignLayer(IGameSession session, ArmyView army, Situation situation, CameraRig camera) : Control
{
    /// <summary>The height of a squad's sign from close by and from high above, and the metres at which it has them.</summary>
    private const float LargeSign = 22;
    private const float SmallSign = 11;
    private const float LargeUpTo = 25;
    private const float SmallFrom = 220;

    /// <summary>The sign of a man in heights of a squad's sign.</summary>
    private const float ManShare = 0.75f;

    /// <summary>Metres from the camera at which the signs of single men fade out.</summary>
    private const float ManFades = 55;
    private const float ManGone = 75;

    /// <summary>Metres from the camera to the ground beyond which only selected squads tell what they do. There is no room for more, and the list on the left tells it too.</summary>
    private const float NotesGone = 60;

    private readonly SignStack _stack = new();
    private SignPictures _men = null!;
    private SignPictures _squads = null!;
    private float _seconds;

    /// <summary>What an operation shows on top of the battlefield.</summary>
    public OperationMarks? Operation { get; set; }

    /// <summary>The height of a squad's sign at so many metres from the camera. Everything written on the battlefield follows it.</summary>
    private static float SignHeight(float distance) => Mathf.Lerp(LargeSign, SmallSign,
        Mathf.Clamp(Mathf.Log(distance / LargeUpTo) / Mathf.Log(SmallFrom / LargeUpTo), 0, 1));

    /// <summary>One from close by, less from farther away.</summary>
    public static float Share(float distance) => SignHeight(distance) / LargeSign;

    /// <summary>As in <see cref="SignStack.Overlay"/>.</summary>
    public Func<IReadOnlyList<Rect2>> Overlay { set => _stack.Overlay = value; }

    public int? SquadAt(Vector2 screen) => _stack.SquadAt(screen);

    public Vector3? EnemyAt(Vector2 screen) => _stack.EnemyAt(screen);

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        // The signs of the squads lie on top of those of the men.
        _men = Pictures();
        _squads = Pictures();

        SignPictures Pictures()
        {
            var holder = new Node2D();
            AddChild(holder);
            return new SignPictures(holder);
        }
    }

    public override void _Process(double delta)
    {
        _seconds = (float)delta;
        QueueRedraw();
    }

    public override void _Draw()
    {
        Operation?.DrawOnBattlefield(this, camera, _stack.Areas);
        var height = SignHeight(camera.Distance);
        _men.Begin();
        DrawMen(height * ManShare);
        _men.End();
        _squads.Begin();
        var signs = situation.Signs()
            .Select(sign => (Sign: sign, Head: sign.Place + Vector3.Up * 2.6f)).Where(item => !camera.IsBehind(item.Head))
            .Select(item => (item.Sign, camera.ToScreen(item.Head) + Vector2.Up * height / 2));
        _stack.Draw(this, signs, army.Selected, height, isOnPaper: false, _seconds, hasAllNotes: camera.Distance < NotesGone, _squads);
        _squads.End();
    }

    /// <summary>Only for the selected squads, so that the picture stays calm.</summary>
    private void DrawMen(float height)
    {
        if (GetViewport().GetCamera3D() is not { } eye) return;
        var types = session.Current.Squads.ToDictionary(squad => squad.Id, squad => squad.Type);
        var picture = GetViewportRect().Grow(100);
        foreach (var man in session.Current.Soldiers)
        {
            if (!man.IsFit || !army.Selected.Contains(man.SquadId)) continue;
            var head = army.PlaceOf(man) + Vector3.Up * (man.Height + 0.25f);
            var alpha = Mathf.InverseLerp(ManGone, ManFades, eye.GlobalPosition.DistanceTo(head));
            if (alpha <= 0 || camera.IsBehind(head)) continue;
            var place = camera.ToScreen(head);
            if (!picture.HasPoint(place)) continue;
            // Someone in distress already has a mark there.
            var above = height * 0.6f + (SoldierView.AlertOf(man).Text.Length > 0 ? 26 : 4);
            _men.Show(new SignLook(TacticalSign.OfMan(man, types[man.SquadId]), height, Mathf.Min(1, alpha), null), place + Vector2.Up * above);
        }
    }
}
