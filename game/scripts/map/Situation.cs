using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

/// <summary>A sign with its place in the world. Own squads have their name on the radio beside it. Suspected enemies belong to no squad and are only known roughly. A wanted note is written at any scale.</summary>
public readonly record struct PlacedSign(int? SquadId, TacticalSign Sign, Vector3 Place, float Uncertainty = 0, string Name = "", string Note = "", bool IsTrouble = false, bool IsNoteWanted = false);

/// <summary>What a commander would draw on his map: own squads, enemies in view and suspected ones. It knows no more than the snapshot.</summary>
public static class Situation
{
    /// <summary>Suspected enemies this close to each other count as one group.</summary>
    private const float GroupMetres = 14;

    /// <summary>On a map suspected enemies near each other are joined into one sign, as seen enemies are by squad.</summary>
    public static List<PlacedSign> Of(IGameSession session, ArmyView army, bool joinsSuspicions = false)
    {
        var signs = new List<PlacedSign>();
        var names = CallSigns.Of(session.Current, session.Player);
        foreach (var suspicion in joinsSuspicions ? Joined(session.Current.Suspicions) : session.Current.Suspicions)
            signs.Add(new PlacedSign(null, TacticalSign.OfSuspicion(suspicion.Kind), session.Map.ToWorld(suspicion.Position), Mathf.Max(1, suspicion.Uncertainty)));

        var fit = session.Current.Soldiers.Where(man => man.Wound < Wound.Critical).ToLookup(man => man.SquadId);
        foreach (var squad in session.Current.Squads)
        {
            var men = fit[squad.Id].ToList();
            if (men.Count == 0) continue;
            var place = men.Aggregate(Vector3.Zero, (sum, man) => sum + army.PlaceOf(man)) / men.Count;
            if (squad.Player != session.Player)
            {
                // Of enemies only what can be seen of them: their weapons and the bag of a medic.
                var type = men.Any(man => man.Weapon == WeaponType.MachineGun) ? SquadType.MachineGun
                    : squad.Type == SquadType.Medic ? SquadType.Medic : SquadType.Rifle;
                signs.Add(new PlacedSign(squad.Id, TacticalSign.OfSquad(type, isOwn: false), place));
                continue;
            }
            var strength = (float)men.Count / Balance.Default.Squads[squad.Type].Size;
            var drill = TacticsView.DrillName(squad.Drill);
            signs.Add(new PlacedSign(squad.Id, TacticalSign.OfSquad(squad.Type, isOwn: true, strength < 1 ? strength : null), place,
                Name: names[squad.Id], Note: string.Join("\n", new[] { squad.Trouble, drill }.OfType<string>()), IsTrouble: squad.Trouble is not null));
        }
        return signs;
    }

    private static IEnumerable<Suspicion> Joined(IEnumerable<Suspicion> suspicions)
    {
        var left = suspicions.ToList();
        while (left.Count > 0)
        {
            var group = new List<Suspicion> { left[^1] };
            left.RemoveAt(left.Count - 1);
            for (var i = 0; i < group.Count; i++)
            {
                var near = left.Where(other => SimVector.Distance(other.Position, group[i].Position) < GroupMetres).ToList();
                group.AddRange(near);
                left.RemoveAll(near.Contains);
            }
            var middle = group.Aggregate(SimVector.Zero, (sum, one) => sum + one.Position) / group.Count;
            // The most dangerous kind gives the group its sign.
            yield return new Suspicion(group.Max(one => one.Kind), middle,
                group.Max(one => SimVector.Distance(one.Position, middle) + one.Uncertainty));
        }
    }
}
