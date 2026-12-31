using Bounding.Sim;

namespace Bounding.Net.Tests;

public class GeneratedMapTests
{
    [Fact]
    public void Host_and_guest_make_the_same_map_from_its_code()
    {
        using var table = new Table(map: "gen7-200-steep-0.3.0-1.1-6.medium-much-much-4294967295");
        var (host, client) = (table.Host, table.Join());
        table.Run(2);

        Assert.True(client.IsReady, $"{client.State}, {client.Problem}");
        Assert.Equal(host.Map.Buildings, client.Map.Buildings);
        Assert.Equal(host.Map.Bridges, client.Map.Bridges);
        Assert.Equal(host.Map.CapturePoints, client.Map.CapturePoints);
        for (var z = 0; z < host.Map.Depth; z++)
            for (var x = 0; x < host.Map.Width; x++) Assert.Equal(host.Map[x, z], client.Map[x, z]);
    }

    [Fact]
    public void The_guest_plays_at_the_same_time_of_day_and_in_the_same_weather()
    {
        var conditions = new Conditions(Daylight.Night, Weather.Snow, IsChanging: true);
        using var table = new Table(conditions: conditions);
        var client = table.Join();
        table.Run(2);

        Assert.True(client.IsReady, $"{client.State}, {client.Problem}");
        Assert.Equal(conditions, table.Host.Map.Conditions);
        Assert.Equal(conditions, client.Map.Conditions);
    }

    [Fact]
    public void The_guest_sees_the_weather_turn()
    {
        using var table = new Table();
        var client = table.Join();
        table.Run(1);
        Assert.Equal(new WeatherState(Weather.Clear), client.Map.Weather);
        table.Host.Map.Show(new WeatherState(Weather.Clear, Weather.Fog, 0.4f));
        table.Run(2);
        Assert.Equal(new WeatherState(Weather.Clear, Weather.Fog, 0.4f), client.Map.Weather);
        Assert.Equal(table.Host.Map.Sight, client.Map.Sight);
    }

    [Fact]
    public void An_unknown_map_is_refused() => Assert.False(MatchSetup.Knows("gen7-400-flat-castle-0.1-8.medium-much-much-1"));
}
