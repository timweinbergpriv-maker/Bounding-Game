using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>The map of a mission as a drawing, with what the briefing adds by hand: names, the own men and the way of the enemy.</summary>
public partial class BriefingMap(GameMap map, IReadOnlyList<MapNote> notes) : Control
{
    private readonly Control _frame = new() { ClipContents = true, MouseFilter = MouseFilterEnum.Ignore };
    private readonly MapLand _land = new(map) { Ink = MenuStyle.Light };
    private readonly Control _notes = new() { MouseFilter = MouseFilterEnum.Ignore };

    private float PerMetre => _frame.Size.X / map.Width;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        AddChild(_frame);
        _frame.AddChild(_land);
        _frame.AddChild(_notes);
        _notes.Draw += DrawNotes;
        Resized += Place;
        Place();
    }

    private void Place()
    {
        var side = Mathf.Min(Size.X, Size.Y);
        if (side <= 0) return;
        _frame.Position = new Vector2(Size.X - side, 0);
        _frame.Size = _notes.Size = new Vector2(side, side);
        _land.Show(Transform2D.Identity.Scaled(Vector2.One * PerMetre));
        _notes.QueueRedraw();
    }

    private void DrawNotes()
    {
        _notes.DrawRect(new Rect2(Vector2.Zero, _notes.Size), new Color(MenuStyle.Light, 0.6f), filled: false, width: 2);
        foreach (var note in notes.Where(note => note.Way is not null)) DrawWay([.. note.Way!.Select(Screen)], ColorOf(note.Kind));
        foreach (var note in notes) DrawName(note);
    }

    private void DrawWay(Vector2[] way, Color color)
    {
        for (var i = 1; i < way.Length; i++) _notes.DrawDashedLine(way[i - 1], way[i], color, 3, 11, antialiased: true);
        var ahead = (way[^1] - way[^2]).Normalized();
        foreach (var turn in new[] { 2.6f, -2.6f }) _notes.DrawLine(way[^1], way[^1] + ahead.Rotated(turn) * 16, color, 3, true);
    }

    private void DrawName(MapNote note)
    {
        const int size = 18;
        var place = Screen(note.Place);
        var name = Words.Of(note.Name);
        var width = MenuStyle.Bold.GetStringSize(name, fontSize: size).X;
        // Beside the sign, on the side where there is room.
        var isLeft = place.X + width + 30 > _notes.Size.X;
        var corner = place + new Vector2(isLeft ? -width - 18 : 18, 6);
        _notes.DrawRect(new Rect2(corner + new Vector2(-6, -size), new Vector2(width + 12, size + 8)), new Color(MenuStyle.Night, 0.94f));
        _notes.DrawString(MenuStyle.Bold, corner, name, fontSize: size, modulate: ColorOf(note.Kind));
        _notes.DrawCircle(place, 8, MenuStyle.Night);
        if (note.Kind == MapNoteKind.Place) _notes.DrawArc(place, 6, 0, Mathf.Tau, 28, MenuStyle.Light, 2.5f, true);
        else _notes.DrawCircle(place, 6, ColorOf(note.Kind), antialiased: true);
    }

    private Vector2 Screen(System.Numerics.Vector2 place) => new Vector2(place.X, place.Y) * PerMetre;

    private static Color ColorOf(MapNoteKind kind) => kind == MapNoteKind.Enemy ? SideColors.Enemy : MenuStyle.Light;
}
