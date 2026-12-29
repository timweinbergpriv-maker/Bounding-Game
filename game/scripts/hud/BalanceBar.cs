using Godot;

namespace Bounding.Game;

/// <summary>How much of something a side has: a thin bar that shrinks towards the clock.</summary>
public partial class BalanceBar(bool isOwn) : Control
{
    private float _share;

    public float Share
    {
        set
        {
            if (Mathf.IsEqualApprox(_share, value)) return;
            _share = Mathf.Clamp(value, 0, 1);
            QueueRedraw();
        }
    }

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(120, 6);
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(1, 1, 1, 0.16f));
        var width = Size.X * _share;
        DrawRect(new Rect2(isOwn ? Size.X - width : 0, 0, width, Size.Y), isOwn ? TacticalSign.Own : TacticalSign.Enemy);
    }
}
