using System.Collections.Generic;
using Godot;

namespace Bounding.Game;

/// <summary>
/// Signs that are drawn once and after that only moved, because drawing dozens of them anew for every picture takes long. Ask for them in the
/// same order each time, between <see cref="Begin"/> and <see cref="End"/>. They lie on top of what their owner draws himself.
/// </summary>
public sealed class SignPictures(CanvasItem owner)
{
    private readonly List<SignPicture> _pictures = [];
    private int _used;

    public void Begin() => _used = 0;

    public void Show(in SignLook look, Vector2 place)
    {
        if (_used == _pictures.Count)
        {
            var added = new SignPicture();
            _pictures.Add(added);
            owner.AddChild(added);
        }
        _pictures[_used++].Show(look, place);
    }

    public void End()
    {
        for (var i = _used; i < _pictures.Count; i++) _pictures[i].Hide();
    }
}

/// <summary>All that decides how a sign looks, apart from its place. The note begins at that place seen from the middle of the sign.</summary>
public readonly record struct SignLook(TacticalSign Sign, float Height, float Alpha, Color? Halo, string Name = "", string Note = "", bool IsTrouble = false, int NoteSize = 0, Vector2 NoteAt = default);

/// <summary>One sign with what is written beside it.</summary>
public partial class SignPicture : Node2D
{
    private readonly NotePicture _note = new();
    private SignLook? _look;
    private (Color, Color) _colours;

    public override void _Ready() => AddChild(_note);

    public void Show(in SignLook look, Vector2 place)
    {
        Position = place;
        // Letters are only sharp on whole pixels.
        _note.Position = (place + look.NoteAt).Round() - place;
        if (!Visible) Show();
        var colours = (SideColors.Own, SideColors.Enemy);
        if (_look == look && _colours == colours) return;
        _colours = colours;
        var isSameNote = _look is { } last && (last.Name, last.Note, last.IsTrouble, last.NoteSize) == (look.Name, look.Note, look.IsTrouble, look.NoteSize);
        _look = look;
        QueueRedraw();
        if (isSameNote) return;
        _note.Look = look;
        _note.QueueRedraw();
    }

    public override void _Draw()
    {
        if (_look is { } look) look.Sign.Draw(this, Vector2.Zero, look.Height, look.Alpha, look.Halo);
    }

    private sealed partial class NotePicture : Node2D
    {
        public SignLook Look { get; set; }

        public override void _Notification(int what)
        {
            if (what == NotificationTranslationChanged) QueueRedraw();
        }

        public override void _Draw()
        {
            if (Look.Name is { Length: > 0 }) SignStack.DrawNote(this, Look.Name, Look.Note, Look.IsTrouble, Vector2.Zero, Look.NoteSize, isOnPaper: false);
        }
    }
}
