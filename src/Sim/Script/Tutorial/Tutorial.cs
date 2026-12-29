using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// The tutorial of the main menu: short lessons, each a match of its own, so that the player can
/// start with any of them. A new part of the game gets a lesson of its own: a file in this folder and a
/// line in <see cref="Details"/>.
/// </summary>
public static class Tutorial
{
    // The names of the squads are their call signs, which the overlay gives out in the order of deployment.
    internal const string Alfa = "Alfa";
    internal const string Bravo = "Bravo";
    internal const string Charlie = "Charlie";
    internal const string Delta = "Delta";
    internal const string Echo = "Echo";

    internal const int Player = 0;
    internal const int Enemy = 1;
    internal const float East = 0;
    internal const float West = MathF.PI;

    /// <summary>The way in for somebody new: soon a fight of his own, then what an operation adds to it.</summary>
    public static IReadOnlyList<Scenario> Path { get; } = [FirstSteps.Create(), PracticeBattle.Create(), OperationLesson.Create()];

    /// <summary>Everything in full, to look at when it is needed. In the order in which the menu shows them.</summary>
    public static IReadOnlyList<Scenario> Details { get; } =
    [
        CameraLesson.Create(),
        MovementLesson.Create(),
        OrderCardLesson.Create(),
        PlanningLesson.Create(),
        ContactLesson.Create(),
        WoundedLesson.Create(),
        MissionLesson.Create(),
        PositionsLesson.Create(),
        HeavyLesson.Create(),
        ArmourLesson.Create(),
        ObstaclesLesson.Create(),
        DroneLesson.Create(),
        NightLesson.Create(),
    ];

    public static IReadOnlyList<Scenario> Lessons { get; } = [.. Path, .. Details];

    /// <summary>What to suggest after a lesson. Nothing at the end of the way in, where the first real operation follows, and after the last of the others.</summary>
    public static Scenario? After(Scenario lesson) =>
        (Path.Contains(lesson) ? Path : Details).SkipWhile(other => other != lesson).Skip(1).FirstOrDefault();

    internal static Scenario Lesson(string id, string title, string summary, string whenWon, Action<Stage> deploy, params Step[] steps) =>
        new($"tutorial_{id}", title, summary, PracticeGround.Create, deploy, steps) { WhenWon = whenWon };

    /// <summary>Two rifle squads and a machine gun beside each other at the start.</summary>
    internal static void DeployThree(Stage stage)
    {
        stage.Add(Alfa, Player, SquadType.Rifle, PracticeGround.Start + new Vector2(0, -26), East);
        stage.Add(Bravo, Player, SquadType.Rifle, PracticeGround.Start, East);
        stage.Add(Charlie, Player, SquadType.MachineGun, PracticeGround.Start + new Vector2(0, 20), East);
    }

    /// <summary>Puts an enemy squad in a place where it stays.</summary>
    internal static void AddDefender(Stage stage, string name, SquadType type, Vector2 place, float facing = West)
    {
        stage.Add(name, Enemy, type, place, facing);
        stage.Order(name, new Order(place, facing, Formation.Line, Freedom: Freedom.Tight));
    }
}
