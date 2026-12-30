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
