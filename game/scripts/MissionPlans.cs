using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

/// <summary>A mission as the views draw it: one that runs, or one that waits for the match to go on.</summary>
/// <param name="Facing">Where the front of a line looks. Unknown for a line that has only been planned.</param>
/// <param name="IsWaiting">True while the simulation has not taken it up yet, as during a pause.</param>
public sealed record MissionSketch(int Key, MissionKind Kind, SimVector[] Points, float Radius, float? Facing, string Status, int Squads, bool IsWaiting)
{
    /// <summary>The place to grab the mission by: the middle of a line, or the centre of an area or an objective.</summary>
    public SimVector Handle
    {
        get
        {
            if (Kind != MissionKind.HoldLine || Points.Length < 2) return Points[0];
            var half = Length / 2;
            for (var i = 1; i < Points.Length; i++)
            {
                var stretch = SimVector.Distance(Points[i - 1], Points[i]);
                if (half <= stretch) return SimVector.Lerp(Points[i - 1], Points[i], half / MathF.Max(stretch, 0.001f));
                half -= stretch;
            }
            return Points[^1];
        }
    }

    public float Length
    {
        get
        {
            var length = 0f;
            for (var i = 1; i < Points.Length; i++) length += SimVector.Distance(Points[i - 1], Points[i]);
            return length;
        }
    }

    public string Name => MissionPlans.NameOf(Kind);

    /// <summary>One line for the player: how many squads are on it and how it is going.</summary>
    public string Summary => Squads switch
    {
        0 => Status,
        1 => Words.Of($"1 Trupp · {Status}"),
        _ => Words.Of($"{Squads} Trupps · {Status}"),
    };
}

/// <summary>
/// The missions of the player: those of the simulation together with what he has ordered since
/// and what still waits, so that a mission set up during a pause shows at once.
/// </summary>
public sealed class MissionPlans(IGameSession session)
{
    private const string Planned = "Geplant, beginnt sobald es weitergeht";

    public static string NameOf(MissionKind kind) => kind switch
    {
        MissionKind.HoldLine => "Linie halten",
        MissionKind.SecureArea => "Bereich sichern",
        _ => "Ziel angreifen",
    };

    /// <summary>The radius the simulation will give a mission that is sent with this one.</summary>
    public static float RadiusOf(MissionKind kind, float radius) => kind switch
    {
        MissionKind.Attack => Math.Clamp(radius <= 0 ? 12 : radius, 6, 40),
        MissionKind.SecureArea => Math.Clamp(radius <= 0 ? 25 : radius, 10, 80),
        _ => 0,
    };

    public List<MissionSketch> Current()
    {
        var missions = session.Current.Missions
            .Select(mission => new MissionSketch(mission.Id, mission.Kind, mission.Points, mission.Radius, mission.Facing,
                mission.Status ?? "", mission.Tasks.Length, false)).ToList();
        foreach (var command in session.Waiting)
        {
            switch (command)
            {
                case SetMissionCommand set when set.Points.Length > 0:
                    var before = missions.Find(mission => mission.Key == set.Key);
                    missions.RemoveAll(mission => mission.Key == set.Key);
                    missions.Add(new MissionSketch(set.Key, set.Kind, set.Points, RadiusOf(set.Kind, set.Radius),
                        set.Facing ?? (before?.Kind == set.Kind ? before.Facing : null), Planned, (before?.Squads ?? 0) + set.SquadIds.Length, true));
                    break;
                case JoinMissionCommand join:
                    var index = missions.FindIndex(mission => mission.Key == join.Key);
                    if (index >= 0) missions[index] = missions[index] with { Squads = missions[index].Squads + join.SquadIds.Length };
                    break;
                case RemoveMissionCommand remove:
                    missions.RemoveAll(mission => mission.Key == remove.Key);
                    break;
            }
        }
        missions.Sort((a, b) => a.Key.CompareTo(b.Key));
        return missions;
    }

    /// <summary>A number for a new mission that no other one has.</summary>
    public int FreeKey()
    {
        var taken = Current().Select(mission => mission.Key).ToHashSet();
        // A mission that was removed a moment ago may still be on its way: its number is not reused at once.
        foreach (var command in session.Waiting.OfType<RemoveMissionCommand>()) taken.Add(command.Key);
        var key = 1;
        while (taken.Contains(key)) key++;
        return key;
    }
}
