using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Godot;

namespace Bounding.Game;

/// <summary>
/// Remembers the errors since the start and notices when the game did not end properly the last time. All of
/// it stays on this computer: only a report that the player asks for contains it.
/// </summary>
public sealed partial class RunLog : Node
{
    private const int MostErrors = 30;
    private const string CrashFile = "user://logs/crash.txt";

    private static readonly List<(DateTime First, string Text, int Times)> Known = [];
    private static bool _isRunning;
    private static string _marker = "";
    private static Listener? _listener;

    /// <summary>True if the game ended last time without anybody closing it.</summary>
    public static bool WasCutOff { get; private set; }

    /// <summary>How often the code of the game has failed since the start. The engine also reports harmless things as errors.</summary>
    public static int Failures { get; private set; }

    public static IReadOnlyList<(DateTime First, string Text, int Times)> Errors
    {
        get
        {
            lock (Known) return [.. Known];
        }
    }

    /// <summary>What an error that ended the game had to say, if there was one.</summary>
    public static string LastWords
    {
        get
        {
            try
            {
                var path = ProjectSettings.GlobalizePath(CrashFile);
                return File.Exists(path) ? File.ReadAllText(path) : "";
            }
            catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
            {
                return "";
            }
        }
    }

    /// <summary>To be called by the first scene, whichever it is. Further calls do nothing.</summary>
    public static void Start(SceneTree tree)
    {
        if (_isRunning) return;
        _isRunning = true;
        OS.AddLogger(_listener = new Listener());
        AppDomain.CurrentDomain.UnhandledException += (_, happened) => NoteCrash(happened.ExceptionObject);
        // Whoever works on the game stops it from the editor all the time.
        if (OS.HasFeature("editor") && !OS.GetCmdlineUserArgs().Contains("--watch-ending")) return;
        Watch();
        tree.Root.CallDeferred(Node.MethodName.AddChild, new RunLog { Name = "RunLog" });
    }

    /// <summary>Forgets the last ending, once the player has made a report about it.</summary>
    public static void Settle()
    {
        WasCutOff = false;
        TryDelete(ProjectSettings.GlobalizePath(CrashFile));
    }

    /// <summary>The tree takes its nodes out when the game is closed, but not when it breaks off.</summary>
    public override void _ExitTree() => TryDelete(_marker);

    private static void Watch()
    {
        var folder = ProjectSettings.GlobalizePath("user://running");
        try
        {
            Directory.CreateDirectory(folder);
            foreach (var left in Directory.GetFiles(folder))
            {
                // Two games at once are fine, for example to play against oneself.
                if (int.TryParse(Path.GetFileName(left), out var number) && IsAlive(number)) continue;
                WasCutOff = true;
                File.Delete(left);
            }
            _marker = Path.Combine(folder, System.Environment.ProcessId.ToString());
            File.WriteAllText(_marker, "");
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"Programmende wird nicht überwacht: {problem.Message}");
        }
    }

    private static bool IsAlive(int number)
    {
        try
        {
            using var other = Process.GetProcessById(number);
            using var self = Process.GetCurrentProcess();
            // Numbers are given out again, also to other programs.
            return number != self.Id && other.ProcessName == self.ProcessName;
        }
        catch (Exception problem) when (problem is ArgumentException or InvalidOperationException)
        {
            return false;
        }
    }

    private static void NoteCrash(object problem)
    {
        try
        {
            File.WriteAllText(ProjectSettings.GlobalizePath(CrashFile), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}\n{problem}\n");
        }
        catch (Exception other) when (other is IOException or UnauthorizedAccessException)
        {
            // There is nobody left to tell.
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (path.Length > 0) File.Delete(path);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"{Path.GetFileName(path)} lässt sich nicht löschen: {problem.Message}");
        }
    }

    private static void Note(string text)
    {
        lock (Known)
        {
            if (text.Contains("Exception", StringComparison.Ordinal)) Failures++;
            // An error in every picture is still one error.
            var index = Known.FindIndex(error => error.Text == text);
            if (index >= 0) Known[index] = Known[index] with { Times = Known[index].Times + 1 };
            else if (Known.Count < MostErrors) Known.Add((DateTime.Now, text, 1));
        }
    }

    /// <summary>Hears every error of the engine and of the game, on whatever thread it happens.</summary>
    private sealed partial class Listener : Logger
    {
        public override void _LogError(string function, string file, int line, string code, string rationale, bool editorNotify, int errorType, Godot.Collections.Array<ScriptBacktrace> scriptBacktraces)
        {
            if (errorType == (int)ErrorType.Warning) return;
            var traces = string.Join('\n', scriptBacktraces.Where(trace => !trace.IsEmpty()).Select(trace => trace.Format()));
            Note($"{(rationale.Length > 0 ? rationale : code)}\n  {function} ({file}:{line})\n{traces}".TrimEnd());
        }
    }
}
