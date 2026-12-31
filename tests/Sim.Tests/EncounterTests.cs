namespace Bounding.Sim.Tests;

/// <summary>The hint at a lesson when a kind of troops turns up for the first time.</summary>
public class EncounterTests
{
    [Fact]
    public void Every_kind_of_troops_but_riflemen_has_a_lesson()
    {
        foreach (var type in Enum.GetValues<SquadType>())
            Assert.Equal(type == SquadType.Rifle, Encounters.LessonFor(type) is null);
    }

    [Fact]
    public void The_lesson_shows_the_troops_it_is_named_for()
    {
        foreach (var type in Enum.GetValues<SquadType>())
        {
            if (Encounters.LessonFor(type) is not { } lesson) continue;
            // The infantry fighting vehicle is led like the two others, which the lesson on armour has.
            // The one against drones is only told about, beside the jammer.
            var shown = type switch { SquadType.FightingVehicle => SquadType.Carrier, SquadType.AntiAir => SquadType.Jammer, _ => type };
            Assert.True(ScenarioRun.Start(lesson, 1).Script!.Stage.Squads.Any(squad => squad.Type == shown), $"{lesson.Title} zeigt nichts zu {type}");
        }
    }

    [Fact]
    public void Own_squads_count_and_of_the_enemy_only_what_can_be_told_from_afar()
    {
        var squads = new SquadState[]
        {
            new(0, 0, SquadType.Mortar, default, default, null, null),
            new(1, 1, SquadType.Marksman, default, default, null, null),
        };
        var now = new Snapshot(0, [], squads, [], [], [], [], [], [])
        {
            Vehicles =
            [
                new VehicleState(0, 2, 1, VehicleType.Tank, default, 0, 0, 0, 0, false),
                new VehicleState(1, 3, 1, VehicleType.Carrier, default, 0, 0, 0, 0, IsWreck: true),
            ],
            Air = AirState.Empty with { Drones = [new DroneState(0, 1, default, default, default, 0, 1)] },
        };

        Assert.Equal([new(SquadType.Tank, true), new(SquadType.Drone, true), new(SquadType.Mortar, false)], Encounters.In(now, 0));
        Assert.Equal([new(SquadType.Marksman, false)], Encounters.In(now with { Vehicles = [], Air = AirState.Empty }, 1));
    }
}
