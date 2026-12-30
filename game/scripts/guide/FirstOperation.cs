using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// The last station of the way in: a real operation, set up so that a beginner has a fair chance. What the
/// player has chosen for his own matches is neither used nor changed.
/// </summary>
public static class FirstOperation
{
    public const string Title = "Erste Operation";
    public const string Summary = "Deine erste richtige Partie: kleine Armeen, leichter Gegner.";

    public static void Start(SceneTree tree)
    {
        MatchLaunch.Next = MatchLaunch.Next with
        {
            Kind = MatchKind.Local, Map = MapSettings.Default.ToCode(), Conditions = default, Mode = GameMode.Operation,
            Level = BotLevel.Easy, Force = ForceSize.Small, Victory = null, EnemySupply = 100, Defence = null, IsTogether = false, IsPairs = false,
            Scenario = null, Platoon = null, Loaded = null, Sandbox = null,
        };
        tree.ChangeSceneToFile(Main.Scene);
    }
}
