using System;

namespace Bounding.Game;

/// <summary>
/// Shares the left edge of the picture between the list of squads at the top and the radio at the bottom, so that they
/// never lie on each other, however many squads there are, however much is said and however small the window is.
/// </summary>
public static class LeftEdge
{
    /// <summary>What the list keeps before the radio may show more than its latest messages.</summary>
    public const float LeastList = 110;

    /// <summary>The empty space between the two.</summary>
    public const float Gap = 8;

    /// <summary>How high the messages may get altogether.</summary>
    /// <param name="edge">From the top of the first squad down to the small map, without the heading of the radio.</param>
    /// <param name="list">What the list would need to show every squad.</param>
    public static float ForMessages(float edge, float list) => Math.Max(0, edge - Gap - Math.Min(list, LeastList));

    /// <summary>How high the list may get. It scrolls when it needs more.</summary>
    /// <param name="top">Where its first squad stands.</param>
    /// <param name="radio">Where the radio begins.</param>
    public static float ForList(float top, float radio) => Math.Max(0, radio - Gap - top);

    /// <summary>How many of the latest messages fit. The latest one always shows.</summary>
    /// <param name="heights">Of all messages, the latest last.</param>
    public static int Fitting(ReadOnlySpan<float> heights, float room)
    {
        var fitting = 0;
        for (var used = 0f; fitting < heights.Length; fitting++)
        {
            used += heights[^(fitting + 1)];
            if (fitting > 0 && used > room) break;
        }
        return fitting;
    }
}
