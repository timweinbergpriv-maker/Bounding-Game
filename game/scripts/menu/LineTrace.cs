using System;
using System.Collections.Generic;
using Godot;

namespace Bounding.Game;

/// <summary>Joins loose pieces of lines to long, softly bent ones, so that no joint shows when they are drawn.</summary>
public static class LineTrace
{
    /// <summary>Ends closer than this belong together. The pieces are calculated, so they rarely meet exactly.</summary>
    private const float Grid = 1 / 256f;

    /// <param name="pieces">Two points for every piece.</param>
    public static List<Vector2[]> Join(List<Vector2> pieces)
    {
        var ends = new Dictionary<Vector2I, List<int>>();
        for (var i = 0; i < pieces.Count; i++)
        {
            var key = KeyOf(pieces[i]);
            if (!ends.TryGetValue(key, out var meeting)) ends[key] = meeting = [];
            meeting.Add(i);
        }

        var isUsed = new bool[pieces.Count / 2];
        var lines = new List<Vector2[]>();
        for (var i = 0; i < isUsed.Length; i++)
        {
            if (isUsed[i]) continue;
            isUsed[i] = true;
            var line = new List<Vector2> { pieces[2 * i + 1], pieces[2 * i] };
            Extend(line);
            line.Reverse();
            Extend(line);
            lines.Add(Soften(line));
        }
        return lines;

        void Extend(List<Vector2> line)
        {
            while (true)
            {
                var next = ends[KeyOf(line[^1])].Find(end => !isUsed[end / 2], -1);
                if (next < 0) return;
                isUsed[next / 2] = true;
                line.Add(pieces[next ^ 1]);
            }
        }
    }

    private static int Find(this List<int> list, Predicate<int> match, int otherwise)
    {
        var index = list.FindIndex(match);
        return index < 0 ? otherwise : list[index];
    }

    private static Vector2I KeyOf(Vector2 point) => new(Mathf.RoundToInt(point.X / Grid), Mathf.RoundToInt(point.Y / Grid));

    /// <summary>Cuts every corner once.</summary>
    private static Vector2[] Soften(List<Vector2> line)
    {
        if (line.Count < 3) return [.. line];
        var isClosed = KeyOf(line[0]) == KeyOf(line[^1]);
        var soft = new List<Vector2>(2 * line.Count);
        if (!isClosed) soft.Add(line[0]);
        for (var i = 0; i < line.Count - 1; i++)
        {
            soft.Add(line[i].Lerp(line[i + 1], 0.25f));
            soft.Add(line[i].Lerp(line[i + 1], 0.75f));
        }
        soft.Add(isClosed ? soft[0] : line[^1]);
        return [.. soft];
    }
}
