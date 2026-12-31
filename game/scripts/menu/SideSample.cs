using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Shows beside the setting how the signs look in the chosen colours: over the battlefield and on the paper of the map.</summary>
public partial class SideSample : Control
{
    private const float SignHeight = 26;
    private const float FieldHeight = 74;

    private static readonly TacticalSign[] Signs =
    [
        TacticalSign.OfSquad(SquadType.Rifle),
        TacticalSign.OfSquad(SquadType.Rifle) with { IsLed = false },
        new(false, SignFrame.Unit, SignContent.Infantry),
        new(false, SignFrame.Suspected, SignContent.None),
    ];

    public SideSample()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        CustomMinimumSize = new Vector2(0, FieldHeight);
    }

    public override void _Draw()
    {
        var half = Mathf.Min(Size.X, 560) / 2;
        // Grass as it looks from the usual height.
        DrawRect(new Rect2(0, 0, half, FieldHeight), new Color("4d5339"));
        DrawRect(new Rect2(half, 0, half, FieldHeight), MenuStyle.Paper);
        for (var i = 0; i < Signs.Length * 2; i++)
            Signs[i % Signs.Length].Draw(this, new Vector2(half / Signs.Length * (i + 0.5f), FieldHeight / 2 + 3), SignHeight);
    }
}
