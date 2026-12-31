using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Bounding.Game;

/// <summary>
/// Draws the signs of squads and enemies on the screen, each at its place. Where own signs would
/// cover each other, one moves aside. Enemies who would cover each other share one sign.
/// </summary>
public sealed class SignStack
{
    private const float Gap = 3;

    /// <summary>Letters grow with the sign, but stay readable.</summary>
    private const float SmallestNote = 11;
    private const float LargestNote = 14;

    /// <summary>However small a sign is, the mouse finds it within so many pixels.</summary>
    private const float ClickSize = 26;

    /// <summary>In heights of a sign.</summary>
    private const float LineFrom = 1.6f;

    /// <summary>Where a squad's sign wants to be and where it is just now, seen from its usual place.</summary>
    private readonly Dictionary<int, (Vector2 Wanted, Vector2 Now)> _shifts = [];
    private readonly List<(int SquadId, Rect2 Area)> _own = [];
    private readonly List<(Vector3 Place, Rect2 Area)> _enemies = [];
    private readonly List<Rect2> _taken = [];

    private static readonly Dictionary<float, Vector2[]> Shifts = [];

    /// <summary>Where the overlay lies on the screen. Signs keep out of it.</summary>
    public Func<IReadOnlyList<Rect2>> Overlay { get; set; } = () => [];

    /// <summary>What the signs covered when they were last drawn, with the names beside them.</summary>
    public IReadOnlyList<Rect2> Areas => _taken;

    /// <summary>The own squad whose sign is at that place on the screen.</summary>
    public int? SquadAt(Vector2 screen)
    {
        // The room to click is larger than the signs and may overlap, then the nearer one counts.
        var hit = _own.Where(own => own.Area.HasPoint(screen)).OrderBy(own => own.Area.GetCenter().DistanceSquaredTo(screen)).ToList();
        return hit.Count > 0 ? hit[0].SquadId : null;
    }

    /// <summary>Where the enemies are whose sign is at that place on the screen.</summary>
    public Vector3? EnemyAt(Vector2 screen) => _enemies.Where(enemy => enemy.Area.HasPoint(screen))
        .OrderBy(enemy => enemy.Area.GetCenter().DistanceSquaredTo(screen)).Select(enemy => (Vector3?)enemy.Place).FirstOrDefault();

    /// <summary>On paper a sign lies on its place, on the battlefield it stands above it. With pictures the signs are not drawn anew each time.</summary>
    public void Draw(CanvasItem canvas, IEnumerable<(PlacedSign Sign, Vector2 Foot)> signs, IReadOnlyCollection<int> selected, float height,
        bool isOnPaper, float seconds, bool hasAllNotes = true, SignPictures? pictures = null)
    {
        var noteSize = Mathf.RoundToInt(Mathf.Clamp(height * 0.7f, SmallestNote, LargestNote));
        _own.Clear();
        _enemies.Clear();
        _taken.Clear();
        var overlay = Overlay();
        _taken.AddRange(overlay);
        // Places beside the camera lie so far outside that they could not even be drawn.
        var picture = canvas.GetViewportRect().Grow(100);
        var enemies = new List<Rect2>();
        // Own signs come first and keep their place. Of enemies, those in view count more.
        foreach (var (placed, foot) in signs.Where(item => picture.HasPoint(item.Foot)).OrderByDescending(item => item.Sign.Sign.IsOwn).ThenBy(item => item.Sign.SquadId ?? 0).ThenBy(item => item.Sign.Uncertainty))
        {
            var bounds = placed.Sign.Bounds(height);
            var isSelected = placed.SquadId is { } id && selected.Contains(id);
            // Only of a selected squad all of it is told. With many of them side by side the few words have to do.
            var note = !hasAllNotes && !isSelected && !placed.IsNoteWanted ? "" : isSelected ? placed.Note : placed.ShortNote;
            var usual = isOnPaper ? foot : foot + Vector2.Up * bounds.End.Y;
            // The name and the words below it shall stay readable too, so nobody else gets that place.
            var room = Room(note);
            if (note.Length > 0 && overlay.Any(part => part.Intersects(new Rect2(usual + room.Position, room.Size))))
            {
                note = "";
                room = Room(note);
            }
            var area = new Rect2(usual + room.Position, room.Size);
            var known = placed.SquadId is { } squad && _shifts.TryGetValue(squad, out var last) ? last : ((Vector2 Wanted, Vector2 Now)?)null;
            var free = placed.Sign.IsOwn ? FreePlace(area, bounds.Size.Y, _taken, known?.Wanted) : null;
            // In a crowd the names matter more than what each of them is doing. The list on the left tells that too.
            if (placed.Sign.IsOwn && free is null && note.Length > 0 && !isSelected)
            {
                note = "";
                room = Room(note);
                area = new Rect2(usual + room.Position, room.Size);
            }
            if (!placed.Sign.IsOwn)
            {
                if (enemies.Exists(other => other.Intersects(area))) continue;
                enemies.Add(area);
            }
            var wanted = free ?? FreePlace(area, bounds.Size.Y, _taken, known?.Wanted) ?? Vector2.Zero;
            var covered = area with { Position = area.Position + wanted };
            // Far behind the overlay there is no free place near enough. What is under it nobody sees anyway.
            if (overlay.Any(part => part.Intersects(covered)) || (wanted != Vector2.Zero && !canvas.GetViewportRect().HasPoint(covered.GetCenter()))) continue;
            _taken.Add(covered);

            var shift = known is { } before ? before.Now.Lerp(wanted, 1 - Mathf.Exp(-10 * seconds)) : wanted;
            if (placed.SquadId is { } moving) _shifts[moving] = (wanted, shift);
            var middle = usual + shift;
            var line = new Color(isOnPaper ? MenuStyle.Ink : MenuStyle.Light, 0.8f);
            // Beside its place a sign speaks for itself; only from farther away a line leads there.
            if (shift.Length() > height * LineFrom)
            {
                canvas.DrawLine(foot, middle, line, 1.2f, true);
                canvas.DrawCircle(foot, 1.8f, line, true, -1, true);
            }
            var clicked = new Rect2(middle + bounds.Position, bounds.Size).Grow(Mathf.Max(3, (ClickSize - height) / 2));
            if (placed.Sign.IsOwn) _own.Add((placed.SquadId!.Value, clicked));
            else _enemies.Add((placed.Place, clicked));
            var (halo, noteAt) = (isSelected ? isOnPaper ? MenuStyle.Ink : MenuStyle.Light : (Color?)null, new Vector2(bounds.End.X + 6, -height / 2));
            if (pictures is not null) pictures.Show(new SignLook(placed.Sign, height, 1, halo, placed.Name, note, placed.IsTrouble, noteSize, noteAt), middle);
            else
            {
                placed.Sign.Draw(canvas, middle, height, 1, halo);
                DrawNote(canvas, placed.Name, note, placed.IsTrouble, middle + noteAt, noteSize, isOnPaper);
            }

            Rect2 Room(string note)
            {
                if (placed.Name.Length == 0) return bounds;
                var lines = note.Length == 0 ? [placed.Name] : note.Split('\n').Append(placed.Name).ToArray();
                var width = lines.Max(line => MenuStyle.Bold.GetStringSize(Words.Of(line), fontSize: noteSize).X);
                return bounds.Merge(new Rect2(bounds.End.X + 5, -height / 2 - noteSize * 0.22f, width + 10, lines.Length * (noteSize + 2) + noteSize * 0.25f));
            }
        }
    }

    /// <summary>The smallest shift at which the sign covers no other, or null when there is none near enough. The last one stays as long as it is about as good, so that signs do not jump.</summary>
    private static Vector2? FreePlace(Rect2 area, float height, List<Rect2> taken, Vector2? last)
    {
        var best = Vector2.Inf;
        foreach (var shift in ShiftsFor(height))
        {
            if (!IsFree(shift)) continue;
            best = shift;
            break;
        }
        if (last is { } before && before.Length() < best.Length() + height && before != Vector2.Zero && best != Vector2.Zero && IsFree(before)) return before;
        return best.IsFinite() ? best : null;

        bool IsFree(Vector2 shift)
        {
            var moved = new Rect2(area.Position + shift, area.Size).Grow(Gap / 2);
            return !taken.Exists(other => other.Intersects(moved));
        }
    }

    /// <summary>All shifts to try for signs of that height, the smallest first.</summary>
    private static Vector2[] ShiftsFor(float height)
    {
        if (Shifts.TryGetValue(height, out var known)) return known;
        // The height changes with the camera, and only a few are in use at a time.
        if (Shifts.Count >= 8) Shifts.Clear();
        const int reach = 5;
        var step = new Vector2(height, height / 2) + Vector2.One * Gap;
        var all = from y in Enumerable.Range(-reach, 2 * reach + 1) from x in Enumerable.Range(-reach, 2 * reach + 1) select step * new Vector2(x, y);
        return Shifts[height] = [.. all.OrderBy(shift => shift.LengthSquared())];
    }

    /// <summary>The name and, below, trouble and what the squad is doing. Over the ground a dark plate lies under it.</summary>
    internal static void DrawNote(CanvasItem canvas, string name, string note, bool isTrouble, Vector2 corner, int size, bool isOnPaper)
    {
        List<(string Text, bool IsAlarm)> lines = [];
        if (name.Length > 0) lines.Add((Words.Of(name), false));
        if (note.Length > 0) lines.AddRange(note.Split('\n').Select((line, index) => (Words.Of(line), index == 0 && isTrouble)));
        if (lines.Count == 0) return;
        var place = corner + new Vector2(0, size * 0.8f);
        if (!isOnPaper)
        {
            var width = lines.Max(line => MenuStyle.Bold.GetStringSize(line.Text, fontSize: size).X);
            canvas.DrawRect(new Rect2(corner + new Vector2(-1, -size * 0.22f), width + 10, lines.Count * (size + 2) + size * 0.25f), new Color(MenuStyle.Night, 0.72f));
            place.X += 4;
        }
        foreach (var (text, isAlarm) in lines)
        {
            var color = isOnPaper ? isAlarm ? MenuStyle.AlarmInk : MenuStyle.Ink : isAlarm ? MenuStyle.Alarm : MenuStyle.Light;
            if (isOnPaper) canvas.DrawStringOutline(MenuStyle.Bold, place, text, fontSize: size, size: 5, modulate: new Color(MenuStyle.Paper, 0.85f));
            canvas.DrawString(MenuStyle.Bold, place, text, fontSize: size, modulate: color);
            place += Vector2.Down * (size + 2);
        }
    }
}
