namespace Bounding.Sim;

/// <summary>A map that has been laid out by hand.</summary>
/// <param name="Code">What a match passes on instead of the map. It must never change its meaning: a map that is laid out anew gets another code.</param>
/// <param name="Description">What makes it different, in a sentence or two for the player.</param>
public sealed record FixedMap(string Code, string Name, string Description, Func<GameMap> Create);

/// <summary>All maps made by hand, in the order in which the menu lists them.</summary>
public static class MapCatalog
{
    public static IReadOnlyList<FixedMap> All { get; } =
    [
        new("village-2", "Dorf am Kreuz", "Ein kleines Dorf an einer Kreuzung, 200 Meter breit. Die Stützpunkte liegen in Schussweite, es geht sofort los.", VillageMatch.CreateMap),
        new("river-town-2", "Lauvebrück", "Eine Stadt zu beiden Seiten des Flusses und eine Insel mittendrin, 600 Meter breit. Wer die Brücken hält, hält die Stadt.", RiverTownMap.Create),
        new("ridge-2", "Klosterberg", "Ein kahler Höhenzug mit einem Kloster darauf, 800 Meter breit. Oben sieht man weit, über zwei Pässe führen Straßen hinüber.", RidgeMap.Create),
        new("forest-2", "Finstergrund", "Dichter Wald mit einem Sägewerk in der Mitte, 400 Meter breit. Man sieht kaum weiter als bis zur nächsten Lichtung.", ForestMap.Create),
        new("old-town-1", "Altenwall", "Eine deutsche Altstadt hinter den Resten ihrer Stadtmauer, 600 Meter breit. Enge Gassen, Häuser Wand an Wand und ein Marktplatz zwischen Kirche und Rathaus. Draußen liegen Vorstadt, Gutshof und Fabrik.", OldTownMap.Create),
        new("winter-1", "Kaltenkar", "Ein verschneites Hochtal zwischen zwei Bergen, 600 Meter breit. In der Mitte liegt ein zugefrorener See mit einer Kapelle auf der Insel: Das Eis trägt, aber es bietet keine Deckung.", WinterValleyMap.Create),
        new("desert-1", "Ain Sahra", "Eine Oasenstadt aus Lehm zwischen Dünen und Tafelbergen, 800 Meter breit. Man sieht weit. Gedeckt kommt nur heran, wer durch die trockenen Flussbetten geht.", DesertMap.Create),
    ];

    public static FixedMap? Find(string code) => All.FirstOrDefault(map => map.Code == code);
}
