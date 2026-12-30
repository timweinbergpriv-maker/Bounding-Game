using System;
using System.Collections.Generic;
using Godot;

namespace Bounding.Game;

/// <summary>
/// For whatever shows many things one after the other, in every picture: an error with one of them is noted here, and the
/// others are shown all the same. An error that ends a whole <c>_Process</c> would freeze everybody.
/// </summary>
public static class Faults
{
    private const int MostKinds = 100;

    private static readonly HashSet<string> Known = [];

    /// <summary>Puts it into the log, where a report finds it, but only once: the same error often comes again in every picture.</summary>
    public static void Note(Exception problem)
    {
        if (Known.Count < MostKinds && Known.Add($"{problem.GetType()} {problem.StackTrace}")) GD.PushError(problem.ToString());
    }
}
