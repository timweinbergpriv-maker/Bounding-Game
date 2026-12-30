using System;
using System.Collections.Generic;
using System.Linq;

namespace Bounding.Game;

/// <summary>How much a message on the radio matters to the player.</summary>
public enum RadioWeight
{
    /// <summary>Nobody misses it when there is more important traffic.</summary>
    Routine,
    Normal,

    /// <summary>Losses, tanks, drones and wounded men: what the player may have to act on.</summary>
    Grave,

    /// <summary>A place is lost or cut off. It comes from the staff, not from a squad, and stands out.</summary>
    Urgent,

    /// <summary>What the people of a mission say. It always comes.</summary>
    Story,
}

/// <summary>Sorts what the squads report by how much it matters. Free of the engine, so that the tests can use it.</summary>
public static class RadioWeights
{
    private static readonly HashSet<string> Routine =
    [
        "Verstanden", "Rücken vor", "Halten Stellung", "Stellung erreicht", "Kein Feind in Sicht", "Verlegen Feuer",
        // Why somebody does not help matters to him who asked, not to him who commands.
        "Negativ", "Liegen selbst fest", "Haben Feuerverbot", "Greifen selbst an", "Geben schon Feuerschutz", "Eigener Auftrag geht vor",
        "Versorgen noch Verwundete", "Bringen schon Munition", "Sind schon als Verstärkung unterwegs", "Kein Schussfeld", "Kein Rauch mehr",
        "Erbitten Verstärkung", "Erbitten Feuerschutz", "Erbitten Rauch", "Erbitten Munition",
        "Rauch nicht möglich, zu weit", "Sind an Bord", "Sitzen auf", "Sitzen ab",
    ];

    /// <summary>Calls that another squad answers.</summary>
    private static readonly HashSet<string> Calls = ["Erbitten Verstärkung", "Erbitten Feuerschutz", "Erbitten Rauch", "Erbitten Munition"];

    private static readonly HashSet<string> Grave =
    [
        "Ein Mann verwundet", "Mehrere Verwundete", "Ein Mann gefallen", "Truppführer ausgefallen, übernehme", "Trupp aufgerieben",
        "Feindlicher Panzer", "Drohne über uns", "Angriffsdrohne im Anflug!", "Sind auf Minen gestoßen", "Das Haus hält nicht mehr lange",
        "Erbitten Sanitäter", "Munition knapp", "Brauchen neue Stellung",
    ];

    /// <summary>All sentences that are sorted here, for the test that they are still said.</summary>
    public static IEnumerable<string> Known => Routine.Concat(Grave);

    /// <summary>A message counts as much as the weightiest of its sentences.</summary>
    public static RadioWeight Of(string message) => Sentences(message).Select(OfSentence).DefaultIfEmpty(RadioWeight.Normal).Max();

    /// <summary>What squads settle among themselves is quiet, whatever it says.</summary>
    public static RadioWeight Of(string message, bool isToSquad) => isToSquad ? RadioWeight.Routine : Of(message);

    /// <summary>A squad that says no to another tells the player nothing he could use. It is only heard.</summary>
    public static bool IsWorthReading(string message, bool isToSquad) => !isToSquad || !message.StartsWith("Negativ.", StringComparison.Ordinal);

    /// <summary>
    /// What of a message is to be read. That a squad lies pinned down matters; that it asks the others for help with it they
    /// settle among themselves. Said alone the call stays.
    /// </summary>
    public static string ToRead(string message)
    {
        var sentences = Sentences(message);
        var rest = sentences.Where(sentence => !Calls.Contains(sentence)).ToArray();
        return rest.Length == 0 || rest.Length == sentences.Length ? message : string.Join(" ", rest.Select(sentence => sentence + "."));
    }

    public static RadioWeight OfSentence(string sentence) =>
        Grave.Contains(sentence) ? RadioWeight.Grave : Routine.Contains(sentence) ? RadioWeight.Routine : RadioWeight.Normal;

    private static string[] Sentences(string message) => message.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
