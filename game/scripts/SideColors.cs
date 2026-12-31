using Godot;

namespace Bounding.Game;

/// <summary>
/// The colours in which this player sees the two sides. Everything that tells friend from foe by its colour takes it from here
/// and asks again for every picture, because the choice can change during a match. Warnings are <see cref="MenuStyle.Alarm"/> and
/// <see cref="MenuStyle.AlarmInk"/> instead. The other players do not learn of the choice.
/// </summary>
public static class SideColors
{
    public static SideTone OwnTone => SidePalette.Own[GameSettings.OwnColor.Choice];
    public static SideTone EnemyTone => SidePalette.Enemy[GameSettings.EnemyColor.Choice];

    public static Color Own => OwnTone.Light;
    public static Color OwnInk => OwnTone.Ink;
    public static Color Enemy => EnemyTone.Light;
    public static Color EnemyInk => EnemyTone.Ink;
    public static Color EnemyCloth => EnemyTone.Cloth;
}
