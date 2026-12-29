using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;

namespace Bounding.Game;

/// <summary>Squads that fight beside the player in a mission without being led by him.</summary>
public static class Allies
{
    /// <summary>Null for every squad the player leads.</summary>
    public static string? NameOf(IGameSession session, int squad) => (session as LocalSession)?.Script?.Allies.GetValueOrDefault(squad);

    /// <summary>The men the player leads himself.</summary>
    public static List<SoldierState> OwnMen(IGameSession session) =>
        [.. session.Current.Soldiers.Where(man => man.Player == session.Player && NameOf(session, man.SquadId) is null)];

    /// <summary>The names of all squads on the side of the player.</summary>
    public static IReadOnlyDictionary<int, string> AllNames(IGameSession session) =>
        CallSigns.Of(session.Current, session.Player).ToDictionary(name => name.Key, name => NameOf(session, name.Key) ?? name.Value);
}
