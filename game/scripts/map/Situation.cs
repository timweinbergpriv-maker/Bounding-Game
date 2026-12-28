using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>A sign with its place in the world. Suspected enemies belong to no squad and are only known roughly.</summary>
public readonly record struct PlacedSign(int? SquadId, TacticalSign Sign, Vector3 Place, float Uncertainty = 0, string Note = "", bool IsTrouble = false);

/// <summary>What a commander would draw on his map: own squads, enemies in view and suspected ones. It knows no more than the snapshot.</summary>
public static class Situation
{
    public static List<PlacedSign> Of(IGameSession session, ArmyView army)
    {
        var signs = new List<PlacedSign>();
        foreach (var suspicion in session.Current.Suspicions)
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
                Note: string.Join("\n", new[] { squad.Trouble, drill }.OfType<string>()), IsTrouble: squad.Trouble is not null));
        }
        return signs;
    }
}
