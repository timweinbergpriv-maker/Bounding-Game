using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Net;
using Bounding.Sim;
using Godot;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

/// <summary>
/// Places that the players of one side point out to each other. Each lights up for a few seconds
/// where it is, in the terrain, on the map and on the small map, with the name of who showed it.
/// </summary>
public partial class TeamPointers(ITeamTalk talk, IGameSession session, BattleViews views) : CanvasLayer
{
    private const double SecondsShown = 8;
    private const double SecondsFading = 1.5;
    private const double SecondsPerRing = 1.3;
    private const float Core = 9;
    private const float RingSize = 38;
    private const float EdgeRoom = 46;
    private const int MostAtOnce = 8;

    private readonly List<Pointer> _pointers = [];
    private readonly Sheet _sheet = new() { MouseFilter = Control.MouseFilterEnum.Ignore };

    private sealed class Pointer(SimVector place, string name, Color colour)
    {
        public SimVector Place => place;
        public string Name => name;
        public Color Colour => colour;
        public double Age { get; set; }

        public float Strength => (float)Mathf.Clamp((SecondsShown - Age) / SecondsFading, 0, 1);

        /// <summary>How far the ring that runs outwards has come, from 0 to 1, again and again.</summary>
        public float Ring => (float)(Age % SecondsPerRing / SecondsPerRing);
    }

    /// <summary>Says something to the player that is no line of anyone, such as why the key did nothing.</summary>
    public Action<string>? Note { get; init; }

    public override void _Ready()
    {
        // Below the overlay with the squad list and the map.
        Layer = 0;
        AddChild(_sheet);
        _sheet.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _sheet.Paint = Paint;
        talk.Pointed += Show;
    }

    public override void _ExitTree() => talk.Pointed -= Show;

    public override void _Process(double delta)
    {
        if (_pointers.Count == 0) return;
        foreach (var pointer in _pointers) pointer.Age += delta;
        _pointers.RemoveAll(pointer => pointer.Age >= SecondsShown);
        _sheet.QueueRedraw();
    }

    public override void _UnhandledKeyInput(InputEvent input)
    {
        if (!Controls.PointOut.IsPressed(input)) return;
        GetViewport().SetInputAsHandled();
        var self = talk.Self;
        if (!talk.Members.Any(member => member.Side == self.Side && member.Seat != self.Seat))
            Note?.Invoke("Auf deiner Seite ist gerade niemand, dem du eine Stelle zeigen könntest.");
        else if (views.GroundAt(GetViewport().GetMousePosition()) is { } ground && session.Map.Contains(Mathf.FloorToInt(ground.X), Mathf.FloorToInt(ground.Z)))
            talk.Point(ground.ToSim());
    }

    /// <summary>Draws the places on a small map. <paramref name="place"/> turns a place of the match into one of that picture.</summary>
    public void DrawOn(CanvasItem canvas, Func<SimVector, Vector2> place)
    {
        foreach (var pointer in _pointers)
        {
            var at = place(pointer.Place);
            var colour = new Color(pointer.Colour, pointer.Strength);
            canvas.DrawCircle(at, 2.5f, colour);
            canvas.DrawArc(at, 3 + 9 * pointer.Ring, 0, Mathf.Tau, 20, new Color(colour, colour.A * (1 - pointer.Ring)), 1.5f, true);
        }
    }

    private void Show(Member from, SimVector place)
    {
        if (_pointers.Count == MostAtOnce) _pointers.RemoveAt(0);
        _pointers.Add(new Pointer(place, PlayerNames.Of(from, talk.Members), PlayerNames.ColourOf(from, talk.Self)));
    }

    private void Paint(CanvasItem canvas)
    {
        var screen = _sheet.GetViewportRect().Size;
        var inner = new Rect2(Vector2.One * EdgeRoom, screen - 2 * Vector2.One * EdgeRoom);
        foreach (var pointer in _pointers)
        {
            var world = session.Map.ToWorld(pointer.Place);
            var at = views.ToScreen(world);
            var colour = new Color(pointer.Colour, pointer.Strength);
            var dark = new Color(MenuStyle.Night, 0.7f * pointer.Strength);
            // What lies behind the camera shows up mirrored. Turned back, it points the right way.
            if (views.IsBehind(world)) at = screen / 2 - (at - screen / 2).Normalized() * screen.Length();
            if (inner.HasPoint(at))
            {
                canvas.DrawArc(at, Core, 0, Mathf.Tau, 28, dark, 6, true);
                canvas.DrawArc(at, Core, 0, Mathf.Tau, 28, colour, 3, true);
                canvas.DrawCircle(at, 2.5f, colour);
                // Two rings run outwards, one half a turn behind the other.
                foreach (var ring in new[] { pointer.Ring, (pointer.Ring + 0.5f) % 1 })
                    canvas.DrawArc(at, Core + RingSize * ring, 0, Mathf.Tau, 48, new Color(colour, colour.A * (1 - ring)), 2.5f, true);
                Write(canvas, at + new Vector2(0, Core + 24), pointer.Name, colour, dark);
                continue;
            }
            // Out of the picture: an arrow at the edge shows where to look.
            var way = (at - screen / 2).Normalized();
            var edge = new Vector2(Mathf.Clamp(at.X, inner.Position.X, inner.End.X), Mathf.Clamp(at.Y, inner.Position.Y, inner.End.Y));
            var across = way.Orthogonal();
            Vector2[] arrow = [edge + way * 14, edge - way * 6 + across * 9, edge - way * 6 - across * 9];
            canvas.DrawPolyline([.. arrow, arrow[0]], dark, 5, true);
            canvas.DrawColoredPolygon(arrow, colour);
            Write(canvas, edge - way * 26 + new Vector2(0, 5), pointer.Name, colour, dark);
        }
    }

    private static void Write(CanvasItem canvas, Vector2 middle, string text, Color colour, Color dark)
    {
        const int size = 14;
        text = Words.Of(text);
        var width = MenuStyle.Bold.GetStringSize(text, fontSize: size).X;
        var place = middle - new Vector2(width / 2, 0);
        canvas.DrawStringOutline(MenuStyle.Bold, place, text, fontSize: size, size: 5, modulate: dark);
        canvas.DrawString(MenuStyle.Bold, place, text, fontSize: size, modulate: colour);
    }

    private sealed partial class Sheet : Control
    {
        public Action<CanvasItem>? Paint { get; set; }

        public override void _Draw() => Paint?.Invoke(this);
    }
}
