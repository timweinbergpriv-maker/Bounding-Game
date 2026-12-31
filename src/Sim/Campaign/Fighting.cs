using System.Numerics;

namespace Bounding.Sim;

/// <summary>What the missions of the campaign have in common when a place is fought for.</summary>
internal static class Fighting
{
    private const float ShellScatter = 10;
    private const float LengthOfTrench = 80;

    /// <summary>The player's men who can still fight.</summary>
    public static int FitMen(Stage stage) => stage.Squads.Sum(squad => squad.Fit.Count());

    /// <summary>How many of these stand around a place and have not lost their nerve.</summary>
    public static int MenAt(IEnumerable<Squad> squads, Vector2 place, float radius) =>
        squads.SelectMany(squad => squad.Fit).Count(man => man.Condition.Spirit != Spirit.Broken && Vector2.Distance(man.Position, place) < radius);

    /// <summary>
    /// One bomb of the enemy's mortars. They know the ground from the map and aim at whoever is there, and without anybody
    /// at the ground itself, along a line from north to south.
    /// </summary>
    /// <param name="isTarget">Where men are aimed at.</param>
    /// <param name="byMap">Whether this one goes at the ground in any case.</param>
    public static void Mortars(Stage stage, int second, Func<Vector2, bool> isTarget, Vector2 ground, bool byMap)
    {
        var random = new RandomStream((uint)(second * 31 + stage.Squads.Sum(squad => squad.Id)), 1 - stage.Player);
        var men = stage.Squads.SelectMany(squad => squad.Fit).Where(man => isTarget(man.Position)).ToList();
        var target = men.Count > 0 && !byMap ? men[(int)(random.Next() * men.Count)].Position : ground + new Vector2(0, (random.Next() - 0.5f) * LengthOfTrench);
        stage.Shell(1 - stage.Player, target + Formations.Direction(random.Next() * MathF.Tau) * ShellScatter * MathF.Sqrt(random.Next()));
    }
}
