namespace Bounding.Sim.Tests;

/// <summary>
/// Godot gives every script and shader a small file with its id. If one is missing in the repository, Godot makes a new one
/// on every computer that opens the project, and each of them then shows changes that nobody meant to make.
/// </summary>
public sealed class ProjectFileTests
{
    private static readonly string[] Kinds = [".cs", ".gd", ".gdshader", ".gdshaderinc"];
    private static readonly string Game = FindGame();

    [Fact]
    public void Every_script_and_shader_of_the_game_comes_with_its_id_file()
    {
        var missing = Files().Where(file => Kinds.Contains(Path.GetExtension(file)) && !File.Exists(file + ".uid")).Select(Name).ToList();

        Assert.True(missing.Count == 0, "Without their .uid file (open the project in Godot once and commit the files it makes): " + string.Join(", ", missing));
    }

    [Fact]
    public void No_id_file_is_left_behind_by_a_file_that_moved_or_went()
    {
        var left = Files().Where(file => file.EndsWith(".uid") && !File.Exists(file[..^".uid".Length])).Select(Name).ToList();

        Assert.True(left.Count == 0, "Left without their file, to be deleted: " + string.Join(", ", left));
    }

    /// <summary>What belongs to the project, without what Godot and the compiler build beside it.</summary>
    private static IEnumerable<string> Files()
    {
        var folders = new Stack<string>([Game]);
        while (folders.Count > 0)
        {
            var folder = folders.Pop();
            foreach (var file in Directory.EnumerateFiles(folder)) yield return file;
            foreach (var inner in Directory.EnumerateDirectories(folder))
                if (Path.GetFileName(inner) is not (".godot" or "bin" or "obj")) folders.Push(inner);
        }
    }

    private static string Name(string file) => Path.GetRelativePath(Path.GetDirectoryName(Game)!, file).Replace('\\', '/');

    private static string FindGame()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "game", "project.godot"))) folder = folder.Parent!;
        return Path.Combine(folder.FullName, "game");
    }
}
