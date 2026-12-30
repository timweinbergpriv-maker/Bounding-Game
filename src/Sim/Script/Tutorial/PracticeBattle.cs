using System.Numerics;
using static Bounding.Sim.Tutorial;

namespace Bounding.Sim;

/// <summary>Everything together: five squads take the farm, and nobody says how.</summary>
internal static class PracticeBattle
{
    private const string Riflemen = "Schützen am Hof";
    private const string Gun = "MG am Hof";
    private const int AcceptedLosses = 6;

    public static Scenario Create() => Lesson("battle", "Übungsgefecht",
        "Den Bauernhof einnehmen, mit allem, was du gelernt hast.",
        "Der Hof ist genommen, die Grundlagen sitzen. Größere Karten findest du im Hauptmenü unter „Neues Spiel“.",
        stage =>
        {
            DeployThree(stage);
            stage.Add(Delta, Player, SquadType.Rifle, PracticeGround.Start + new Vector2(0, 40), East);
            stage.Add(Echo, Player, SquadType.Medic, PracticeGround.Start + new Vector2(-10, 8), East);
            AddDefender(stage, Riflemen, SquadType.Rifle, PracticeGround.FarmWall + new Vector2(1, 0));
            AddDefender(stage, Gun, SquadType.MachineGun, PracticeGround.Farm + new Vector2(-9, 21));
        },

        new Step("briefing", "Jetzt zählt es. Auf dem Hof sitzen ein Schützentrupp und ein Maschinengewehr. Du hast drei Schützentrupps, ein MG und Sanitäter. "
            + "Der Wald im Norden und die Hecke im Süden geben dir Sichtschutz. Halt das Gefecht mit {key:pause} an, wenn du planen willst. Solange du das hier liest, steht alles still.")
        {
            HoldsMatch = true,
            Marks = _ => [new Mark(PracticeGround.Farm, 8, "Bauernhof"), new Mark(PracticeGround.Wood, 5, "Waldrand"), new Mark(PracticeGround.Hedge, 5, "Hecke")],
        },

        new Step("battle", "Nimm den Bauernhof ein. Wie, entscheidest du.",
            new Goal("Alle Gegner am Hof ausschalten", stage => stage.IsOut(stage.Enemies)),
            new Goal("Einen Trupp auf den Hof bringen", stage => stage.Squads.Any(squad => squad.Fit.Any(man => Vector2.Distance(man.Position, PracticeGround.Farm) < 14))),
            new Goal($"Höchstens {AcceptedLosses} Mann verlieren", stage => stage.IsOut(stage.Enemies) && Losses(stage) <= AcceptedLosses)
            {
                IsOptional = true,
                IsFailed = stage => Losses(stage) > AcceptedLosses,
            })
        {
            Marks = _ => [new Mark(PracticeGround.Farm, 8, "Bauernhof")],
            Hint = "Ein Weg, der fast immer klappt: Charlie hält von der Hecke aus nieder, ein Trupp geht durch den Wald und stürmt den Hof von der Seite.",
            HintAfter = 90,
        });

    private static int Losses(Stage stage) => stage.Squads.Sum(squad => squad.Members.Count(man => !man.Condition.IsConscious));
}
