using System.Text.Json;

namespace Bounding.Sim;

/// <summary>
/// How far the player has come: the platoon as it stood before every mission he has reached. So he can
/// go back to an earlier one, and it is the same as it was then.
/// </summary>
public sealed record Campaign(IReadOnlyList<Platoon> Stations)
{
    /// <summary>In the order in which they are played.</summary>
    public static IReadOnlyList<Scenario> Missions { get; } = [OberlauveMission.Create(), KaltenriedMission.Create(), BrueckmuehlMission.Create(), HoeheMission.Create(), JuliMission.Create(), SeptemberMission.Create(), AussenpostenMission.Create(), LauveuferMission.Create(), ZwoelfUhrMission.Create()];

    public static Campaign Begin() => new(new List<Platoon> { Platoon.Create() });

    /// <summary>The mission to play next. After the last one it is <see cref="Missions"/>.Count.</summary>
    public int Next => Stations.Count - 1;

    public static int IndexOf(Scenario mission)
    {
        for (var i = 0; i < Missions.Count; i++)
            if (Missions[i].Id == mission.Id) return i;
        throw new ArgumentException($"{mission.Id} is no mission of the campaign.");
    }

    /// <summary>
    /// Goes on after a mission with the platoon that came out of it. Whoever has played an earlier one again
    /// goes on from there, because everything after it has turned out differently.
    /// </summary>
    public Campaign After(int mission, Platoon before, Platoon after)
    {
        var stations = Stations.Take(mission).ToList();
        // A saved match can be further on than the campaign, if that has been begun anew since.
        while (stations.Count < mission) stations.Add(before);
        return new Campaign([.. stations, before, after]);
    }

    public string ToJson() => JsonSerializer.Serialize(this);

    /// <summary>Null when the text is no campaign.</summary>
    public static Campaign? FromJson(string json)
    {
        try
        {
            var campaign = JsonSerializer.Deserialize<Campaign>(json);
            return campaign is { Stations.Count: > 0 } && campaign.Stations.All(IsWhole) ? campaign : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool IsWhole(Platoon platoon) =>
        platoon is { Squads.Count: > 0, Supplies: not null } && platoon.Squads.All(squad => squad is { Members: not null });
}
