using System;
using Godot;

namespace Bounding.Game;

/// <summary>One line of a main menu: a plate with a word in capitals and, if there is one, a short note beside or below it.</summary>
public partial class MenuEntry : Button
{
    private const int NoteSize = 15;
    private const float Side = 20;
    private const int QuestionSize = 15;

    private readonly bool _isMain;
    private readonly string _note;
    private readonly int _size;

    /// <param name="isMain">The large one, which stands out from the others. Its note stands below the word.</param>
    public MenuEntry(string text, Action? pressed, string note = "", bool isMain = false, float height = 0)
    {
        (_isMain, _note, _size) = (isMain, note, isMain ? note.Length > 0 ? 34 : 25 : 18);
        Text = text;
        MenuStyle.Dress(this, _size, isMain ? ButtonLook.Main : ButtonLook.Plate, across: Side, down: 0);
        // The word is drawn by hand, in capitals of the language that is set.
        foreach (var state in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color", "font_focus_color", "font_disabled_color" })
            AddThemeColorOverride(state, Colors.Transparent);
        ClipText = true;
        CustomMinimumSize = new Vector2(0, height > 0 ? height : isMain ? note.Length > 0 ? 104 : 62 : 50);
        if (pressed is null)
        {
            Disabled = true;
            FocusMode = FocusModeEnum.None;
            MouseDefaultCursorShape = CursorShape.Arrow;
            return;
        }
        Pressed += pressed;
        MouseEntered += () => GrabFocus();
    }

    public bool IsMain => _isMain;

    /// <summary>As wide as its words need.</summary>
    public MenuEntry Fitted(float least = 0)
    {
        CustomMinimumSize = new Vector2(Mathf.Max(least, WidthOf(Capitals) + 2 * Side + 8), CustomMinimumSize.Y);
        return this;
    }

    /// <summary>A note that changes, such as when the match was saved last.</summary>
    public string? State { get; set; }

    private string Capitals => Words.Of(Text).ToUpper();

    private float WidthOf(string text) => MenuStyle.Caps.GetStringSize(text, fontSize: _size).X;

    public override void _Draw()
    {
        var (color, faint) = _isMain ? (MenuStyle.OnAmber, new Color(MenuStyle.OnAmber, 0.85f)) : (MenuStyle.Light, MenuStyle.FaintLight);
        if (Disabled) (color, faint) = (new Color(color, 0.45f), new Color(faint, 0.45f));
        var (room, middle, text) = (Size.X - 2 * Side, Size.Y / 2, Capitals);
        if (WidthOf(text) > room)
        {
            // A question that takes the place of the word is longer than that.
            var lines = MenuStyle.Bold.GetMultilineStringSize(Words.Of(Text), HorizontalAlignment.Left, room, QuestionSize);
            DrawMultilineString(MenuStyle.Bold, new Vector2(Side, middle - lines.Y / 2 + MenuStyle.Bold.GetAscent(QuestionSize)), Words.Of(Text), HorizontalAlignment.Left, room, QuestionSize, modulate: color);
            return;
        }
        var note = Words.Of(State ?? _note);
        var isBelow = _isMain && note.Length > 0;
        var line = middle + _size * 0.35f - (isBelow ? 13 : 0);
        var isAlone = Alignment == HorizontalAlignment.Center && note.Length == 0;
        DrawString(MenuStyle.Caps, new Vector2(isAlone ? (Size.X - WidthOf(text)) / 2 : Side, line), text, fontSize: _size, modulate: color);
        if (note.Length == 0) return;
        if (isBelow) DrawString(MenuStyle.Bold, new Vector2(Side, line + 28), note, HorizontalAlignment.Left, room, NoteSize + 2, faint);
        else DrawString(MenuStyle.Regular, new Vector2(Side + WidthOf(text) + 16, middle + NoteSize * 0.35f), note, HorizontalAlignment.Right, room - WidthOf(text) - 16, NoteSize, faint);
    }
}
