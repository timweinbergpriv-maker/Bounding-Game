using System.Numerics;
using Bounding.Sim;
using Bounding.Tests.Lab;

namespace Bounding.Tests;

/// <summary>What darkness, rain, fog and snow do to seeing and hearing.</summary>
public class ConditionTests
{
    private static readonly Conditions Night = new(Daylight.Night);

    /// <summary>How fast a man at the origin notices one who walks towards him from that far away. 0 if he cannot see him.</summary>
    private static float Notice(Conditions conditions, float distance, SquadType watchers = SquadType.Rifle, bool hasFired = false, float? flareAt = null)
    {
        var simulation = new Simulation(new GameMap(320, 40) { Conditions = conditions }, 1);
        var watcher = simulation.AddSquad(0, watchers, new(20, 20), 0).Leader!;
        var enemy = simulation.AddSquad(1, SquadType.Rifle, new(20 + distance, 20), MathF.PI).Leader!;
        simulation.World.Tick = 1000;
        if (flareAt is { } place)
        {
            simulation.World.Flares.Add(new(20 + place, 20));
            simulation.World.Tick += 10 * Simulation.TicksPerSecond;
        }
        if (hasFired) enemy.LastShotTick = 999;
        return simulation.World.Perception.NoticeRate(watcher, enemy, Vector2.Distance(watcher.Position, enemy.Position));
    }

    [Fact]
    public void Darkness_and_everything_in_the_air_shorten_the_view()
    {
        Conditions[] fromBestToWorst = [default, new(Weather: Weather.Rain), new(Weather: Weather.Snow), new(Weather: Weather.Fog), new(Daylight.Night, Weather.Fog)];
        var rates = fromBestToWorst.Select(conditions => Notice(conditions, 45)).ToList();
        Assert.Equal(rates.OrderDescending(), rates);
        Assert.Equal(rates.Count, rates.Distinct().Count());
        Assert.True(Notice(new(Daylight.Dusk), 45) < rates[0]);
    }

    [Fact]
    public void At_night_a_man_disappears_in_the_dark_but_his_muzzle_flash_does_not()
    {
        Assert.True(Notice(default, 150) > 0);
        Assert.Equal(0, Notice(Night, 150));
        Assert.Equal(Notice(default, 150, hasFired: true), Notice(Night, 150, hasFired: true));
    }

    [Fact]
    public void A_flare_shows_who_stands_below_it_and_not_who_looks_from_below_it()
    {
        Assert.InRange(Notice(Night, 150, flareAt: 150), 0.0001f, Notice(default, 150));
        Assert.Equal(0, Notice(Night, 150, flareAt: 0));
        Assert.Equal(0, Notice(new(Daylight.Night, Weather.Fog), 150, flareAt: 150));
    }

    [Fact]
    public void Snow_slows_a_man_down_but_not_on_a_road()
    {
        var snow = Balance.Default.Movement.SnowSpeed;
        Assert.Equal(1, Walked(Terrain.Road, true) / Walked(Terrain.Road, false), 0.02f);
        Assert.Equal(snow, Walked(Terrain.Grass, true) / Walked(Terrain.Grass, false), 0.05f);

        // How far the leader of a squad gets in 20 seconds on his way across the map.
        static float Walked(Terrain ground, bool isSnowy)
        {
            var map = new GameMap(200, 60) { Conditions = new(Weather: isSnowy ? Weather.Snow : Weather.Clear) };
            map.Fill(0, 0, 200, 60, ground);
            var simulation = new Simulation(map, 1);
            var squad = simulation.AddSquad(0, SquadType.Rifle, new(20, 30), 0);
            simulation.Submit(0, new MoveCommand([squad.Id], new Order(new(180, 30))));
            for (var i = 0; i < 5 * Simulation.TicksPerSecond; i++) simulation.Step();
            var start = squad.Centre;
            for (var i = 0; i < 20 * Simulation.TicksPerSecond; i++) simulation.Step();
            return Vector2.Distance(start, squad.Centre);
        }
    }

    /// <summary>All weathers a match goes through on a map in which nobody moves, with the tick each was first there.</summary>
    private static List<(WeatherState State, int Tick)> Course(Scenery scenery, uint seed, float minutes, bool isChanging = true)
    {
        var simulation = new Simulation(new GameMap(60, 60) { Scenery = scenery, Conditions = new(IsChanging: isChanging) }, seed);
        List<(WeatherState, int)> seen = [(simulation.Map.Weather, 0)];
        for (var i = 0; i < minutes * 60 * Simulation.TicksPerSecond; i++)
        {
            simulation.Step();
            if (simulation.Map.Weather != seen[^1].Item1) seen.Add((simulation.Map.Weather, simulation.Tick));
        }
        return seen;
    }

    [Theory]
    [InlineData(Scenery.Temperate, new[] { Weather.Clear, Weather.Rain, Weather.Fog })]
    [InlineData(Scenery.Winter, new[] { Weather.Clear, Weather.Snow, Weather.Fog })]
    [InlineData(Scenery.Desert, new[] { Weather.Clear, Weather.Sandstorm })]
    public void The_weather_changes_as_it_can_there_and_the_same_way_every_time(Scenery scenery, Weather[] possible)
    {
        var course = Course(scenery, 7, 60);
        Assert.Equal(course, Course(scenery, 7, 60));
        Assert.NotEqual(course, Course(scenery, 8, 60));
        Assert.Equal(possible.Order(), Enumerable.Range(1, 6).SelectMany(seed => Course(scenery, (uint)seed, 60)).Select(seen => seen.State.Now).Distinct().Order());
        Assert.All(course, seen => Assert.True(seen.State.IsKnown));
    }

    [Fact]
    public void Weather_is_seen_to_come_and_turns_slowly()
    {
        var rules = Balance.Default.Conditions.Course;
        var course = Course(Scenery.Desert, 3, 30);
        var forecast = course[1];
        Assert.Equal(new WeatherState(Weather.Clear, Weather.Sandstorm), forecast.State);
        var turns = course.First(seen => seen.State.Share > 0);
        Assert.InRange((turns.Tick - forecast.Tick) * Simulation.TickSeconds, rules.ForecastSeconds - 1, rules.ForecastSeconds + 3);
        var arrives = course.First(seen => seen.State.Now == Weather.Sandstorm);
        Assert.InRange((arrives.Tick - turns.Tick) * Simulation.TickSeconds, rules.TurnSeconds - 3, rules.TurnSeconds + 1);
        var sights = course.TakeWhile(seen => seen.Tick <= arrives.Tick).Select(seen => new GameMap(10, 10) { Weather = seen.State }.Sight).ToList();
        Assert.Equal(sights.OrderDescending(), sights);
        Assert.Equal(Balance.Default.Conditions.Weather[Weather.Sandstorm].Sight!.Value, sights[^1], 0.1f);
    }

    [Fact]
    public void Without_being_asked_to_the_weather_stays() => Assert.Single(Course(Scenery.Temperate, 1, 30, isChanging: false));

    [Fact]
    public void Who_was_in_sight_is_lost_when_the_storm_comes()
    {
        var simulation = new Simulation(new GameMap(320, 40), 1);
        var watcher = simulation.AddSquad(0, SquadType.Rifle, new(20, 20), 0).Leader!;
        var enemy = simulation.AddSquad(1, SquadType.Rifle, new(170, 20), MathF.PI).Leader!;
        float Rate() => simulation.World.Perception.NoticeRate(watcher, enemy, Vector2.Distance(watcher.Position, enemy.Position));
        Assert.True(Rate() > 0);
        simulation.Map.Weather = new(Weather.Sandstorm);
        simulation.World.FeelWeather();
        Assert.Equal(0, Rate());
    }

    [Fact]
    public void A_match_saved_while_the_weather_turns_goes_on_the_same_way()
    {
        var simulation = new Simulation(new GameMap(60, 60) { Conditions = new(IsChanging: true) }, 5);
        while (simulation.Map.Weather.Share < 0.4f) simulation.Step();
        var file = new MemoryStream();
        new LocalSession(simulation, 0).Save(file, "Wetter", DateTime.UnixEpoch);
        file.Position = 0;
        var loaded = LocalSession.Load(file).Session.Simulation;
        for (var i = 0; i < 20 * 60 * Simulation.TicksPerSecond; i++)
        {
            simulation.Step();
            loaded.Step();
            Assert.Equal(simulation.Map.Weather, loaded.Map.Weather);
        }
        Assert.Equal(simulation.World.Hearing, loaded.World.Hearing);
    }

    [Fact]
    public void Fog_swallows_even_a_muzzle_flash() => Assert.Equal(0, Notice(new(Weather: Weather.Fog), 150, hasFired: true));

    [Theory]
    [InlineData(SquadType.Marksman)]
    [InlineData(SquadType.Tank)]
    public void A_thermal_sight_sees_through_the_night_but_not_through_fog(SquadType watchers)
    {
        Assert.True(Notice(Night, 150, watchers) > 0);
        Assert.Equal(0, Notice(new(Weather: Weather.Fog), 150, watchers));
    }

    [Fact]
    public void Rain_drowns_the_steps_that_carry_far_at_night()
    {
        Assert.Equal((0, 0), (Heard(default, 40), Heard(new(Weather: Weather.Rain), 20)));
        Assert.True(Heard(default, 20) > 0);
        Assert.True(Heard(Night, 40) > 0);

        // Men who run past behind the back of a squad that looks the other way.
        static int Heard(Conditions conditions, float distance)
        {
            var simulation = new Simulation(new GameMap(120, 60) { Conditions = conditions }, 1);
            var listeners = simulation.AddSquad(0, SquadType.Rifle, new(80, 30), 0);
            var runner = simulation.AddSquad(1, SquadType.Rifle, new(5, 5), 0).Leader!;
            foreach (var man in listeners.Members) man.Facing = 0;
            runner.Position = new Vector2(listeners.Members.Min(man => man.Position.X) - distance, 30);
            runner.Activity = Activity.Running;
            for (var i = 0; i < 5; i++)
            {
                simulation.World.Tick++;
                simulation.World.Perception.Update();
            }
            return listeners.Members.Count(man => man.Knowledge.About(runner.Id) is not null);
        }
    }

    [Fact]
    public void The_sight_given_to_the_player_is_that_of_the_weaker_link()
    {
        Assert.Equal(float.PositiveInfinity, default(Conditions).ManSight(float.PositiveInfinity));
        Assert.Equal(100, Night.ManSight(float.PositiveInfinity), 0.01f);
        Assert.InRange(new Conditions(Daylight.Night, Weather.Fog).ManSight(120), 50, 60);
    }

    [Fact]
    public void A_saved_match_keeps_its_night_and_its_weather()
    {
        var map = VillageMatch.CreateMap();
        map.Conditions = new(Daylight.Night, Weather.Snow);
        var simulation = new Simulation(map, 1);
        Armies.Deploy(simulation);
        using var file = new MemoryStream();
        new LocalSession(simulation, 0).Save(file, "Nacht", DateTime.Now);
        file.Position = 0;
        var loaded = LocalSession.Load(file).Session;
        Assert.Equal(map.Conditions, loaded.Map.Conditions);
        Assert.Equal(map.Sight, loaded.Map.Sight);
    }

    /// <summary>BOUNDING_LAB=1 dotnet test tests/Sim.Tests -c Release --filter Measure_conditions --logger "console;verbosity=detailed"</summary>
    [Fact]
    public void Measure_conditions()
    {
        if (Environment.GetEnvironmentVariable("BOUNDING_LAB") is null) return;
        const int Matches = 4;
        Conditions[] all = [default, new(Daylight.Dusk), Night, new(Weather: Weather.Rain), new(Weather: Weather.Fog), new(Weather: Weather.Snow), new(Daylight.Night, Weather.Rain), new(Daylight.Night, Weather.Fog)];
        var lines = new string[all.Length];
        Parallel.For(0, all.Length, i =>
        {
            float first = 0, losses = 0, shots = 0, reach = 0;
            for (var seed = 1u; seed <= Matches; seed++)
            {
                var map = MapGenerator.Create(Scenarios.Town(seed));
                map.Conditions = all[i];
                var simulation = Scenarios.Match(map, seed, 420);
                var began = 0f;
                simulation.Play(_ =>
                {
                    foreach (var shot in simulation.Simulation.World.Events.OfType<ShotEvent>())
                    {
                        if (began == 0) began = simulation.Simulation.Tick * Simulation.TickSeconds;
                        shots++;
                        reach += Vector3.Distance(shot.From, shot.To);
                    }
                });
                first += began;
                losses += simulation.Simulation.World.Soldiers.Count(man => !man.Condition.IsConscious);
            }
            lines[i] = $"{all[i].Daylight,-6}{all[i].Weather,-6} erster Schuss {first / Matches,5:0} s, Ausfälle {losses / Matches,5:0.0}, Schüsse {shots / Matches,6:0}, Schussweite {reach / shots,4:0} m";
        });
        foreach (var line in lines) Console.WriteLine(line);
    }
}
