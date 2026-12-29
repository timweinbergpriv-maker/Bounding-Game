using System.Text.RegularExpressions;
using System.Xml.Linq;
using Bounding.Game;

namespace Bounding.Sim.Tests;

/// <summary>Whatever others have made is named in the game under "Lizenzen".</summary>
public sealed partial class LicenceTests
{
    private static readonly string Root = FindRoot();
    private static readonly IReadOnlyList<Recording> Recordings = Recording.Read(Read("game/audio/QUELLEN.md"));

    [Fact]
    public void Every_recording_in_the_sounds_is_listed()
    {
        var used = UsedRecording().Matches(Read("tools/audio/build_sounds.py")).Select(match => "freesound.org/s/" + int.Parse(match.Value)).ToHashSet();

        Assert.NotEmpty(used);
        Assert.Empty(used.Except(Recordings.Select(recording => recording.Source)));
    }

    [Fact]
    public void Every_recording_names_its_author_and_its_source()
    {
        Assert.All(Recordings, recording =>
        {
            Assert.NotEmpty(recording.Author);
            Assert.Matches(@"^(freesound\.org/s/\d+|opengameart\.org/content/\S+)$", recording.Source);
        });
        Assert.Contains(new Recording("Park Ambiences", "thimras", "opengameart.org/content/park-ambiences"), Recordings);
        Assert.Contains(Recordings, recording => recording is { Title: "bullet ricochet", Author: "aust_paul", Source: "freesound.org/s/30932" });
    }

    [Fact]
    public void Every_library_in_the_game_comes_with_its_licence()
    {
        var screen = Read("game/scripts/menu/LicenceScreen.cs");
        var libraries = new[] { "game/Bounding.csproj", "src/Net/Net.csproj", "src/Sim/Sim.csproj" }
            .SelectMany(project => XDocument.Parse(Read(project)).Descendants("PackageReference")).Select(package => package.Attribute("Include")!.Value).ToList();

        Assert.NotEmpty(libraries);
        Assert.All(libraries, library =>
        {
            Assert.True(File.Exists(Path.Combine(Root, "game", "licenses", library + ".txt")), $"Es fehlt game/licenses/{library}.txt mit dem Text der Lizenz.");
            Assert.True(screen.Contains($"\"{library}\""), $"{library} fehlt in LicenceScreen.ShowLibraries.");
        });
    }

    private static string Read(string file) => File.ReadAllText(Path.Combine(Root, file));

    private static string FindRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "game", "project.godot"))) folder = folder.Parent!;
        return folder.FullName;
    }

    /// <summary>The numbers at freesound.org are the only quoted ones this long.</summary>
    [GeneratedRegex("(?<=[\"/])\\d{5,6}(?=[\".])")]
    private static partial Regex UsedRecording();
}
