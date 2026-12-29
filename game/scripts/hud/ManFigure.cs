using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>One man of the selected squad as a small figure in his present posture. The bar is his stamina.</summary>
public partial class ManFigure : Control
{
    private readonly record struct Pose(Vector2 Head, Vector2[][] Body, Vector2[] Gun);

    private static readonly Pose Standing = new(new(24, 7), [[new(24, 15), new(24, 27), new(19, 41)], [new(24, 27), new(29, 41)]], [new(18, 19), new(38, 19)]);
    private static readonly Pose Kneeling = new(new(22, 11), [[new(22, 19), new(22, 30), new(33, 31), new(33, 41)], [new(22, 30), new(17, 41), new(10, 41)]], [new(18, 23), new(40, 23)]);
    private static readonly Pose Prone = new(new(32, 29), [[new(27, 34), new(7, 37)]], [new(30, 37), new(45, 37)]);
    private static readonly Pose Running = new(new(28, 7), [[new(26, 15), new(22, 27), new(30, 33), new(28, 41)], [new(22, 27), new(15, 34), new(7, 33)]], [new(22, 20), new(38, 23)]);
    private static readonly Pose Down = new(new(10, 27), [[new(15, 33), new(27, 37), new(33, 29), new(40, 38)]], []);

    private SoldierState _man;
    private bool _chosen;

    public ManFigure()
    {
        CustomMinimumSize = new Vector2(41, 48);
        this.Explain("So steht, kniet oder liegt der Soldat gerade. Der Balken zeigt seine Ausdauer. Rot heißt: verwundet, in Panik oder unter Feuer festgelegt. Sein Zustand steht darunter.");
    }

    public void Show(in SoldierState man, bool chosen)
    {
        (_man, _chosen) = (man, chosen);
        QueueRedraw();
    }

    public override void _Draw()
    {
        var color = _man switch
        {
            { Wound: Wound.Dead } => new Color(MenuStyle.Light, 0.35f),
            { Gesture: Gesture.GivenUp } => new Color(MenuStyle.Light, 0.35f),
            { Wound: >= Wound.Severe } or { Details: { Spirit: Spirit.Broken } or { Pressure: >= Pressure.Pinned } } => MenuStyle.Alarm,
            _ => MenuStyle.Light,
        };
        var pose = _man switch
        {
            { Wound: >= Wound.Critical } => Down,
            { Stance: Stance.Prone } => Prone,
            { Activity: Activity.Running or Activity.Climbing } => Running,
            { Stance: Stance.Kneeling } => Kneeling,
            _ => Standing,
        };
        DrawSetTransform(new Vector2(0, 1), 0, new Vector2(0.86f, 0.86f));
        DrawCircle(pose.Head, 4, color, true, -1, true);
        foreach (var limb in pose.Body) DrawPolyline(limb, color, 4.2f, true);
        if (pose.Gun.Length > 0) DrawPolyline(pose.Gun, color, 2.3f, true);
        DrawSetTransform(Vector2.Zero);

        var stamina = _man.Details is { } details && _man.IsFit ? details.Stamina / 100 : 0;
        DrawRect(new Rect2(3, 42, 35, 3), new Color(MenuStyle.Light, 0.25f));
        DrawRect(new Rect2(3, 42, 35 * Mathf.Clamp(stamina, 0, 1), 3), color == MenuStyle.Light ? TacticalSign.Own : color);
        // The one that the line below is about.
        if (_chosen) DrawRect(new Rect2(0, 0, Size.X, Size.Y), new Color(1, 1, 1, 0.1f));
    }
}
