using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Godot;

namespace Bounding.Game;

/// <summary>Brings the language the player has chosen to everything that shows text.</summary>
public static class Language
{
    /// <summary>For tests: <c>--texts=file.json</c> shows the translations of a file, whatever the player has chosen.</summary>
    private const string FileArgument = "--texts=";

    private static readonly Translation Translator = new WordsTranslation();
    private static int _current = -1;

    /// <summary>Whether a file of texts is on trial. Then every text without a translation is printed.</summary>
    public static bool IsOnTrial => TrialFile is not null;

    private static string? TrialFile => OS.GetCmdlineUserArgs().FirstOrDefault(argument => argument.StartsWith(FileArgument, StringComparison.Ordinal))?[FileArgument.Length..];

    /// <summary>The choice of <see cref="GameSettings.Language"/> that fits the computer: German if it speaks German, otherwise English.</summary>
    public static int OfSystem => OS.GetLocaleLanguage() == "de" ? 0 : 1;

    /// <param name="choice">The choice of <see cref="GameSettings.Language"/>.</param>
    public static void Apply(Window window, int choice)
    {
        if (choice == _current) return;
        _current = choice;
        TranslationServer.RemoveTranslation(Translator);
        if (TrialFile is { } file)
        {
            Words.Unknown = text =>
            {
                // What is already translated comes by once more on its way through the label.
                if (!text.Contains('[') && !text.Contains(']') && Regex.IsMatch(text, @"\p{L}{2,}")) GD.Print($"[text] {text.ReplaceLineEndings(" / ")}");
            };
            Words.Use(Words.Read(File.ReadAllText(file)), CultureInfo.GetCultureInfo("en-GB"));
        }
        else if (choice == 0) Words.UseGerman();
        else Words.Use(Words.Read(ReadResource("text.en.json")), CultureInfo.GetCultureInfo("en-GB"));

        // Without a translation at hand the engine leaves every text as it is.
        Translator.Locale = Words.IsGerman ? "de" : "en";
        if (!Words.IsGerman) TranslationServer.AddTranslation(Translator);
        TranslationServer.SetLocale(Translator.Locale);
        // The engine tells nobody when it has been in that language already, and what is drawn by hand hears of nothing.
        window.PropagateNotification((int)Node.NotificationTranslationChanged);
        window.PropagateCall(CanvasItem.MethodName.QueueRedraw);
    }

    private static string ReadResource(string name)
    {
        using var stream = typeof(Language).Assembly.GetManifestResourceStream(name) ?? throw new FileNotFoundException(name);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
