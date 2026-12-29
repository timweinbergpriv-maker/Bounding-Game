using System.Linq;
using Godot;

namespace Bounding.Game;

/// <summary>
/// The name of the game. Its dashes are the shadows of the men who march in a staggered column in the last picture of the
/// film: they stay when the picture gets dark, one with every step, and move below the name. Then all goes to the place
/// where the title screen has it.
/// </summary>
public partial class IntroTitle(IntroFilm film) : Control
{
    private const int Dashes = 8;
    private const float FirstDash = 0.25f;
    private const float BetweenDashes = 0.17f;
    private const float DashSeconds = 0.3f;
    private const float Gather = 1.85f;
    private const float NameSeconds = 0.12f;
    private const float Stays = 2.2f;
    private const float Glide = 0.9f;

    /// <summary>The title screen writes it this large at this place in a window 900 high.</summary>
    private const int MenuSize = 158;
    private static readonly Vector2 MenuPlace = new(60, 122);
    private const float CentreScale = 1.7f;

    private const float CapHeight = 0.7f, DashGap = 0.13f, DashDrop = 0.064f, DashThickness = 0.024f;
    private const float ShadowThickness = 9;
    private const int DrawnSize = 270;
    private const float NameAt = IntroFilm.NameAt - IntroFilm.TitleAt;
    private const float GlideAt = NameAt + Stays;
    private static string Title => Words.Of("BOUNDING");

    private static readonly Color Ink = MenuStyle.Light;

    private float _time;

    /// <summary>How dark it is around the dashes, from 0 to 1.</summary>
    public float Darkness => Mathf.SmoothStep(0.05f, 1.75f, _time);

    public bool IsOver => _time > GlideAt + Glide + 0.15f;

    public override void _Ready() => MouseFilter = MouseFilterEnum.Ignore;

    public override void _Process(double delta)
    {
        _time += (float)delta;
        QueueRedraw();
    }

    public override void _Draw()
    {
        var width = MenuStyle.Display.GetStringSize(Title, HorizontalAlignment.Left, -1, DrawnSize).X;
        var way = Mathf.SmoothStep(0, 1, Mathf.Clamp((_time - GlideAt) / Glide, 0, 1));
        // A very slow approach keeps the picture alive while it stands.
        var centred = Mathf.Min(MenuSize * CentreScale / DrawnSize, Size.X * 0.8f / width) * (1 + 0.012f * Mathf.Clamp(_time - NameAt, 0, Stays));
        var height = DrawnSize * (CapHeight + DashGap + DashDrop + DashThickness);
        var scale = Mathf.Lerp(centred, MenuSize / (float)DrawnSize, way);
        var corner = ((Size - new Vector2(width, height) * centred) / 2).Lerp(MenuPlace, way);

        var gathered = Mathf.SmoothStep(0, 1, Mathf.Clamp((_time - Gather) / (NameAt - Gather), 0, 1));
        var shadows = gathered < 1 ? film.Shadows().ToArray() : null;
        var step = width / Dashes;
        for (var i = 0; i < Dashes; i++)
        {
            var strength = Mathf.Clamp((_time - FirstDash - i * BetweenDashes) / DashSeconds, 0, 1);
            if (strength <= 0) break;
            var place = corner + new Vector2(i * step, DrawnSize * (CapHeight + DashGap + (i % 2 == 0 ? 0 : DashDrop))) * scale;
            var size = new Vector2(step - Mathf.Max(2, step * 0.06f), DrawnSize * DashThickness) * scale;
            if (shadows is not null)
            {
                var (from, to) = shadows[i];
                // It grows from the feet of the man back along his shadow.
                from = to.Lerp(from, 1 - (1 - strength) * (1 - strength));
                place = new Vector2(from.X, from.Y - ShadowThickness / 2).Lerp(place, gathered);
                size = new Vector2(to.X - from.X, ShadowThickness).Lerp(size, gathered);
            }
            DrawRect(new Rect2(place, size), new Color(Ink, strength));
        }

        if (_time < NameAt) return;
        DrawSetTransform(corner, 0, Vector2.One * scale);
        DrawString(MenuStyle.Display, new Vector2(0, DrawnSize * CapHeight), Title, HorizontalAlignment.Left, -1, DrawnSize, new Color(Ink, Mathf.Clamp((_time - NameAt) / NameSeconds, 0, 1)));
    }
}
