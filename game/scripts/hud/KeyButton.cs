using System;
using System.Linq;
using Godot;

namespace Bounding.Game;

/// <summary>
/// A button of the battle display with its key in a small frame at the right end, always the present one. It
/// can have several texts, of which <paramref name="shown"/> gives the index; its width fits them all.
/// </summary>
public partial class KeyButton(Shortcut shortcut, string[] texts, Func<int>? shown = null) : Button
{
    private const float Across = 9;
    private const float KeyGap = 8;

    private bool _isMarked;

    public int TextSize { get; init; } = 13;

    /// <summary>Free height above and below the text.</summary>
    public int Air { get; init; } = 6;

    /// <summary>With a ground of its own and a frame, for a button that does not lie side by side with others.</summary>
    public bool IsFramed { get; init; }

    /// <summary>For buttons side by side that share the width of a plate: text and key stand together in the middle.</summary>
    public bool IsCentred { get; init; }

    /// <summary>In the colour of what is chosen: for a button that stands for something going on.</summary>
    public bool IsMarked
    {
        get => _isMarked;
        set
        {
            if (_isMarked == value) return;
            _isMarked = value;
            Fit();
        }
    }

    private int KeySize => TextSize - 1;

    public override void _Ready()
    {
        FocusMode = FocusModeEnum.None;
        Alignment = IsCentred ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        if (TooltipText.Length == 0) this.Explain(shortcut);
        GameSettings.Changed += Fit;
        Fit();
    }

    /// <summary>Says what a click does.</summary>
    public KeyButton Pressing(Action press)
    {
        Pressed += press;
        return this;
    }

    public override void _ExitTree() => GameSettings.Changed -= Fit;

    public override void _Process(double delta)
    {
        var text = texts[shown?.Invoke() ?? 0];
        if (Text != text) Text = text;
    }

    public override void _Draw()
    {
        if (KeyText.Length == 0) return;
        var color = _isMarked ? MenuStyle.OnAmber : MenuStyle.FaintLight;
        var width = KeyWidth();
        var right = !IsCentred ? Size.X - Across
            : (Size.X + (_isMarked ? MenuStyle.Bold : MenuStyle.Regular).GetStringSize(Words.Of(Text), fontSize: TextSize).X + KeyGap + width) / 2;
        var frame = new Rect2(right - width, (Size.Y - KeySize - 6) / 2, width, KeySize + 6);
        DrawRect(frame, new Color(color, 0.6f), false, 1);
        DrawString(MenuStyle.Regular, new Vector2(frame.Position.X, Size.Y / 2 + 0.36f * KeySize), KeyText, HorizontalAlignment.Center, width, KeySize, color);
    }

    private string KeyText => shortcut.Key == Key.None ? "" : Words.Of(shortcut.KeyName);

    private float KeyWidth() => Mathf.Max(KeySize + 6, Mathf.Ceil(MenuStyle.Regular.GetStringSize(KeyText, fontSize: KeySize).X) + 8);

    private void Fit()
    {
        if (!IsInsideTree()) return;
        MenuStyle.Dress(this, TextSize, IsFramed ? ButtonLook.Plate : ButtonLook.Bare, _isMarked, Across, Air);
        var beside = KeyText.Length > 0 ? KeyGap + KeyWidth() : 0;
        foreach (var state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
            GetThemeStylebox(state).ContentMarginRight = Across + beside;
        var widest = texts.Max(text => MenuStyle.Bold.GetStringSize(Words.Of(text), fontSize: TextSize).X);
        CustomMinimumSize = new Vector2(Mathf.Ceil(widest + beside + 2 * Across), TextSize + 6 + 2 * Air);
        QueueRedraw();
    }
}
