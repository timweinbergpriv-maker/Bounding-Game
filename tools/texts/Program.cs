using System.Text.Encodings.Web;
using System.Text.Json;
using Bounding.Texts;

// Aus dem Hauptordner starten:
//   dotnet run --project tools/texts -- offen             welche Texte noch keine englische Fassung haben, als JSON zum Ausfüllen
//   dotnet run --project tools/texts -- veraltet          welche englischen Texte niemand mehr braucht
//   dotnet run --project tools/texts -- pruefsprache x.json   schreibt eine Sprache, in der jeder Text in Klammern steht. Mit
//                                                         dem Startparameter --texts=x.json fällt im Spiel auf, was fehlt.
var options = new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
var english = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText("game/text/en.json"))!;
var source = SourceTexts.Read(".");
var keys = source.Texts.Select(text => text.Key).Distinct().ToList();
switch (args.FirstOrDefault())
{
    case "offen":
        Console.WriteLine(JsonSerializer.Serialize(keys.Where(key => !english.ContainsKey(key)).ToDictionary(key => key, _ => ""), options));
        break;
    case "veraltet":
        foreach (var key in english.Keys.Except(keys)) Console.WriteLine(key);
        break;
    case "pruefsprache" when args.Length > 1:
        File.WriteAllText(args[1], JsonSerializer.Serialize(keys.ToDictionary(key => key, key => $"[{key}]"), options));
        break;
    case "stellen":
        foreach (var text in source.Texts) Console.WriteLine($"{text.File}:{text.Line}: {text.Key}");
        break;
    default:
        Console.WriteLine($"{keys.Count} Texte, davon {keys.Count(english.ContainsKey)} auf Englisch.");
        foreach (var group in source.Slips.GroupBy(slip => slip.File)) foreach (var slip in group) Console.WriteLine($"{slip.File}:{slip.Line}: „{slip.Text}“: {slip.Remedy}");
        break;
}
