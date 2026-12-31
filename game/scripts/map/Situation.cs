using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>A sign with its place in the world. Own squads have their name on the radio beside it. Uncertainty is how far around enemies who are only suspected may be. The short note is for squads that are not selected. A wanted note is written at any scale.</summary>
public readonly record struct PlacedSign(int? SquadId, TacticalSign Sign, Vector3 Place, float Uncertainty = 0, string Name = "", string Note = "", string ShortNote = "", bool IsTrouble = false, bool IsNoteWanted = false);

/// <summary>What a commander would draw on his map: one sign for every own squad and for every group of enemies. It knows no more than the snapshot.</summary>
public sealed class Situation(IGameSession session, ArmyView army)
{
    private readonly EnemyGroups _enemies = new(session);

    private List<PlacedSign> _signs = [];
    private ulong _picture = ulong.MaxValue;

    /// <summary>The same list for everyone who asks while one picture is made.</summary>
    public IReadOnlyList<PlacedSign> Signs()
    {
        if (_picture == Engine.GetProcessFrames()) return _signs;
        _picture = Engine.GetProcessFrames();
        return _signs = WorkOut();
    }

    private List<PlacedSign> WorkOut()
    {
        var signs = new List<PlacedSign>(_signs.Count);
        foreach (var group in _enemies.Current)
            signs.Add(new PlacedSign(null, TacticalSign.OfEnemies(group), session.Map.ToWorld(group.Place), group.IsSeen ? 0 : Mathf.Max(1, group.Reach)));

        // The sign of the vehicle stands for those inside as well.
        var inside = session.Current.Soldiers.Where(army.IsPassenger).Select(man => man.SquadId).ToHashSet();
        var names = Allies.AllNames(session);
        var fit = session.Current.Soldiers.Where(man => man.Player == session.Player && man.IsFit).GroupBy(man => man.SquadId).ToDictionary(men => men.Key, men => men.Count());
        foreach (var squad in session.Current.Squads)
        {
            if (!fit.TryGetValue(squad.Id, out var men) || inside.Contains(squad.Id)) continue;
            var strength = (float)men / Balance.Default.Squads[squad.Type].Size;
            var drill = TacticsView.DrillName(squad.Drill);
            signs.Add(new PlacedSign(squad.Id, TacticalSign.OfSquad(squad.Type, strength < 1 ? strength : null) with { IsLed = army.Leads(squad.Id) }, session.Map.ToWorld(army.PlaceOf(squad.Id)),
                Name: names[squad.Id], Note: string.Join("\n", new[] { squad.Trouble, drill }.OfType<string>()),
                ShortNote: squad.Trouble is { } trouble ? ShortReasons.Of(trouble) : drill ?? "", IsTrouble: squad.Trouble is not null));
        }
        return signs;
    }
}
