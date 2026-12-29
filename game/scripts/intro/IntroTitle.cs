using Godot;

namespace Bounding.Game;

/// <summary>
/// The name of the game in the dark. Its dashes move up as the men have just done: one row, then the other, always by
/// turns. Then it goes to the place where the title screen has it.
/// </summary>
public partial class IntroTitle : Control
{
    private const int Dashes = 8;
    private const float FirstDash = 0.5f;
    private const float BetweenDashes = 0.13f;
    private const float DashSlide = 0.16f;
    private const float Stays = 1.5f;
    private const float Glide = 0.9f;

    /// <summary>The title screen writes it this large at this place in a window 900 high.</summary>
    private const int MenuSize = 158;
    private static readonly Vector2 MenuPlace = new(60, 122);
    private const float CentreScale = 1.7f;

    private const float CapHeight = 0.7f, DashGap = 0.13f, DashDrop = 0.064f, DashThickness = 0.024f;
    private const int DrawnSize = 270;
    private static string Title => Words.Of("BOUNDING");

    private static readonly Color Ink = MenuStyle.Light;

    private readonly AudioStreamPlayer _boom = new() { Stream = Sounds.Cannon.Far.Stream, VolumeDb = 2, Bus = "Battle" };
    private readonly AudioStreamPlayer _beat = new() { Stream = Sounds.MachineGun.Far.Stream, VolumeDb = -5, Bus = "Battle", MaxPolyphony = Dashes };
    private float _time;
    private int _heard;

    public bool IsOver => _time > GlideAt + Glide + 0.15f;

    private static float GlideAt => FirstDash + Dashes * BetweenDashes + Stays;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        AddChild(_boom);
        AddChild(_beat);
        _boom.Play();
    }

    public override void _Process(double delta)
    {
        _time += (float)delta;
        if (_heard < Dashes && _time >= FirstDash + _heard * BetweenDashes)
        {
            _heard++;
            _beat.Play();
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        var width = MenuStyle.Display.GetStringSize(Title, HorizontalAlignment.Left, -1, DrawnSize).X;
        var way = Mathf.SmoothStep(0, 1, Mathf.Clamp((_time - GlideAt) / Glide, 0, 1));
        // A very slow approach keeps the picture alive while it stands.
        var centred = Mathf.Min(MenuSize * CentreScale / DrawnSize, Size.X * 0.8f / width) * (1 + 0.012f * Mathf.Min(_time, GlideAt));
        var height = DrawnSize * (CapHeight + DashGap + DashDrop + DashThickness);
        var middle = (Size - new Vector2(width, height) * centred) / 2;
        var scale = Mathf.Lerp(centred, MenuSize / (float)DrawnSize, way);
        DrawSetTransform(middle.Lerp(MenuPlace, way), 0, Vector2.One * scale);
        DrawString(MenuStyle.Display, new Vector2(0, DrawnSize * CapHeight), Title, HorizontalAlignment.Left, -1, DrawnSize, Ink);

        var step = width / Dashes;
        for (var i = 0; i < Dashes; i++)
        {
            var there = Mathf.Clamp((_time - FirstDash - i * BetweenDashes) / DashSlide, 0, 1);
            if (there <= 0) break;
            there = 1 - (1 - there) * (1 - there);
            var corner = new Vector2((i - (1 - there)) * step, DrawnSize * (CapHeight + DashGap + (i % 2 == 0 ? 0 : DashDrop)));
            DrawRect(new Rect2(corner, (step - Mathf.Max(2, step * 0.06f)) * there, DrawnSize * DashThickness), Ink);
        }
    }
}
