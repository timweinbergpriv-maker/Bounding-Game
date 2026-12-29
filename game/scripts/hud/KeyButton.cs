using System;
using System.Linq;
using Godot;

namespace Bounding.Game;

/// <summary>
/// A button of plain text over the battlefield with its key beside it, always the present one. It
/// can have several texts, of which <paramref name="shown"/> gives the index; its width fits them all.
/// </summary>
public partial class KeyButton(Shortcut shortcut, string[] texts, Func<int>? shown = null) : Button
{
    private const int KeySize = 14;
    private const float KeyGap = 8;

    private bool _isMarked;

    public int TextSize { get; init; } = 16;

    /// <summary>Free height above and below the text.</summary>
    public int Air { get; init; } = 6;

    /// <summary>Underlined, like what is chosen in the menus: for a button that stands for something going on.</summary>
    public bool IsMarked
    {
        get => _isMarked;
        set
        {
            if (_isMarked == value) return;
            _isMarked = value;
            QueueRedraw();
        }
    }

    public override void _Ready()
    {
        FocusMode = FocusModeEnum.None;
        MenuStyle.MakePlain(this, TextSize, MenuStyle.Light, MenuStyle.FaintLight, marginBelow: Air, marginAbove: Air);
        // The key follows right behind the text, whichever text it is.
        Alignment = HorizontalAlignment.Right;
        AddThemeConstantOverride("outline_size", 5);
        AddThemeColorOverride("font_outline_color", new Color(MenuStyle.Night, 0.45f));
        this.Explain(shortcut);
        GameSettings.Changed += Fit;
        Fit();
    }

    public override void _ExitTree() => GameSettings.Changed -= Fit;

    public override void _Process(double delta)
    {
        var text = texts[shown?.Invoke() ?? 0];
        if (Text != text) Text = text;
    }

    public override void _Draw()
    {
        var place = new Vector2(Size.X - KeyWidth(), Size.Y / 2 + 0.3f * TextSize);
        if (_isMarked) DrawLine(new Vector2(0, Size.Y - 4), new Vector2(place.X - (KeyText.Length > 0 ? KeyGap : 0), Size.Y - 4), MenuStyle.Light, 2);
        DrawStringOutline(MenuStyle.Regular, place, KeyText, fontSize: KeySize, size: 5, modulate: new Color(MenuStyle.Night, 0.45f));
        DrawString(MenuStyle.Regular, place, KeyText, fontSize: KeySize, modulate: MenuStyle.FaintLight);
    }

    private string KeyText => shortcut.Key == Key.None ? "" : Words.Of(shortcut.KeyName);

    private float KeyWidth() => MenuStyle.Regular.GetStringSize(KeyText, fontSize: KeySize).X;

    private void Fit()
    {
        var beside = KeyText.Length > 0 ? KeyGap + KeyWidth() : 0;
        foreach (var state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
            GetThemeStylebox(state).ContentMarginRight = beside;
        var widest = texts.Max(text => MenuStyle.Regular.GetStringSize(Words.Of(text), fontSize: TextSize).X);
        CustomMinimumSize = new Vector2(Mathf.Ceil(widest + beside), TextSize + 6 + 2 * Air);
        QueueRedraw();
    }
}
