using System;
using System.Globalization;
using System.IO;
using System.Linq;
using Godot;

namespace Bounding.Game;

/// <summary>Brings the language the player has chosen to everything that shows text.</summary>
public static class Language
{
    /// <summary>For tests: <c>--texts=file.json</c> shows the translations of a file, whatever the player has chosen.</summary>
    private const string FileArgument = "--texts=";

    private static readonly Translation Translator = new WordsTranslation();
    private static int _current = -1;

    /// <param name="choice">The choice of <see cref="GameSettings.Language"/>.</param>
    public static void Apply(Window window, int choice)
    {
        if (choice == _current) return;
        _current = choice;
        TranslationServer.RemoveTranslation(Translator);
        var file = OS.GetCmdlineUserArgs().FirstOrDefault(argument => argument.StartsWith(FileArgument, StringComparison.Ordinal));
        if (file is not null) Words.Use(Words.Read(File.ReadAllText(file[FileArgument.Length..])), CultureInfo.GetCultureInfo("en-GB"));
        else if (choice == 0) Words.UseGerman();
        else Words.Use(Words.Read(ReadResource("text.en.json")), CultureInfo.GetCultureInfo("en-GB"));

        // Without a translation at hand the engine leaves every text as it is.
        Translator.Locale = Words.IsGerman ? "de" : "en";
        if (!Words.IsGerman) TranslationServer.AddTranslation(Translator);
        TranslationServer.SetLocale(Translator.Locale);
        // Labels and buttons hear of it by themselves, what is drawn by hand does not.
        window.PropagateCall(CanvasItem.MethodName.QueueRedraw);
    }

    private static string ReadResource(string name)
    {
        using var stream = typeof(Language).Assembly.GetManifestResourceStream(name) ?? throw new FileNotFoundException(name);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
