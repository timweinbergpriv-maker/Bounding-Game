using Bounding.Game;

namespace Bounding.Sim.Tests;

/// <summary>The list of squads and the radio share the left edge of the picture.</summary>
public class LeftEdgeTests
{
    private const float Line = 18;
    private const float Top = 41;
    private const float RadioHead = 34;

    /// <summary>1080 lines, 720 lines, and 720 lines with the largest writing, each with the small map open and shut.</summary>
    public static TheoryData<float, float> Pictures => new()
    {
        { 1080, 226 }, { 1080, 40 }, { 900, 226 }, { 720, 226 }, { 720, 40 }, { 576, 226 }, { 576, 40 },
    };

    [Theory]
    [MemberData(nameof(Pictures))]
    public void The_list_ends_above_the_radio_however_much_there_is(float height, float map)
    {
        var random = new Random(3);
        for (var squads = 1; squads <= 60; squads++)
        for (var messages = 0; messages <= 6; messages++)
        {
            var heights = Enumerable.Range(0, messages).Select(_ => Line * random.Next(1, 4)).ToArray();
            var bottom = height - 15 - map - 6;
            var room = LeftEdge.ForMessages(bottom - RadioHead - Top, squads * Line);
            var shown = LeftEdge.Fitting(heights, room);
            var radio = bottom - RadioHead - heights.TakeLast(shown).Sum();
            var list = Math.Min(squads * Line, LeftEdge.ForList(Top, radio));

            Assert.True(Top + list + LeftEdge.Gap <= radio, $"{squads} squads, {messages} messages: the list ends at {Top + list}, the radio begins at {radio}");
            Assert.True(list >= Math.Min(squads, 4) * Line, $"{squads} squads, {messages} messages: only {list} left for the list");
            Assert.True(messages == 0 || shown > 0);
        }
    }

    [Fact]
    public void In_a_large_window_nothing_is_left_out()
    {
        float[] heights = [36, 36, 18, 36, 18, 36];
        Assert.Equal(6, LeftEdge.Fitting(heights, LeftEdge.ForMessages(1080 - 15 - 226 - 6 - RadioHead - Top, 40 * Line)));
    }

    [Fact]
    public void The_oldest_messages_go_first()
        => Assert.Equal(2, LeftEdge.Fitting([18, 18, 36, 18], 60));
}
