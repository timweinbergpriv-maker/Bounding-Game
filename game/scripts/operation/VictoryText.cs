using Bounding.Sim;

namespace Bounding.Game;

/// <summary>Says in a sentence how an operation is won.</summary>
public static class VictoryText
{
    /// <summary>Short, for the line below the clock.</summary>
    public static string Goal(VictoryRules rules) => rules.Goal switch
    {
        VictoryGoal.BaseOrSupport => Words.Of($"Halte den Hauptstützpunkt des Gegners {Minutes(rules)} oder mehr Orte als er"),
        VictoryGoal.LastMan => "Nimm den Hauptstützpunkt ein und schalte alle Gegner aus",
        VictoryGoal.Endless => "Kein Siegziel, die Partie läuft weiter",
        _ => Words.Of($"Halte den Hauptstützpunkt des Gegners {Minutes(rules)}"),
    };

    /// <summary>In full, for the menu.</summary>
    public static string Explain(VictoryRules rules) => rules.Goal switch
    {
        VictoryGoal.BaseOrSupport => Words.Of($"Deine Soldaten müssen {Minutes(rules)} lang allein am Hauptstützpunkt des Gegners stehen. Du gewinnst auch, wenn sein Rückhalt auf null fällt. Rückhalt verliert, wer weniger Orte hält."),
        VictoryGoal.LastMan => "Nimm den Hauptstützpunkt des Gegners ein, dann bekommt er keinen Nachschub mehr. Schalte danach seine letzten Trupps aus.",
        VictoryGoal.Endless => "Hier gewinnt niemand. Die Partie läuft, bis du sie verlässt.",
        _ => Words.Of($"Deine Soldaten müssen {Minutes(rules)} lang allein am Hauptstützpunkt des Gegners stehen."),
    };

    private static string Minutes(VictoryRules rules) => rules.BaseSeconds < 90 ? Words.Of("1 Minute") : Words.Of($"{rules.BaseSeconds / 60:0} Minuten");
}
