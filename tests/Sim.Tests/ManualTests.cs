using Bounding.Game;

namespace Bounding.Sim.Tests;

/// <summary>The manual names every kind of thing and takes its figures from balance.json.</summary>
public class ManualTests
{
    [Fact]
    public void Everything_has_figures_and_a_name()
    {
        foreach (var type in Enum.GetValues<SquadType>())
        {
            Check(type, OperationText.NameOf(type), ManualFacts.Of(type));
            Assert.NotEqual("", OperationText.HelpOf(type));
            Assert.NotEqual(type.ToString(), OperationText.NameOf(type));
        }
        foreach (var type in Enum.GetValues<WeaponType>()) Check(type, ManualFacts.NameOf(type), ManualFacts.Of(type));
        foreach (var type in Enum.GetValues<GearType>().Where(type => type != GearType.None)) Check(type, ManualFacts.NameOf(type), ManualFacts.Of(type));
        foreach (var kind in Enum.GetValues<DroneKind>()) Check(kind, ManualFacts.NameOf(kind), ManualFacts.Of(kind));
        foreach (var kind in Enum.GetValues<FireKind>()) Check(kind, OperationText.NameOf(kind), ManualFacts.Of(kind));
        foreach (var kind in Enum.GetValues<StructureKind>()) Check(kind, OperationText.NameOf(kind), ManualFacts.Of(kind));
        foreach (var kind in Enum.GetValues<WorkKind>()) Check(kind, kind.ToString(), ManualFacts.Of(kind));
        foreach (var vehicle in Enum.GetValues<VehicleType>()) Check(vehicle, vehicle.ToString(), ManualFacts.ArmourOf(vehicle));
        foreach (var explosive in Enum.GetValues<Explosive>()) Assert.NotEqual("", ManualFacts.NameOf(explosive));
        Check("general", "general", [.. ManualFacts.OfHandGrenade(), .. ManualFacts.OfSmokeGrenade(), .. ManualFacts.OfConditions(), .. ManualFacts.OfForces(), .. ManualFacts.OfRefills(), .. ManualFacts.OfSites(), .. ManualFacts.OfSupply()]);

        static void Check(object topic, string name, IEnumerable<ManualFact> facts)
        {
            var lines = facts.ToList();
            Assert.False(string.IsNullOrWhiteSpace(name));
            Assert.True(lines.Count > 0, $"Keine Angaben zu {topic}");
            Assert.All(lines, line => Assert.False(string.IsNullOrWhiteSpace(line.Label) || string.IsNullOrWhiteSpace(line.Value), $"Leere Angabe zu {topic}: {line}"));
        }
    }

    [Fact]
    public void Figures_are_those_of_the_rules()
    {
        var rules = Balance.Default;

        Assert.Contains(ManualFacts.Of(SquadType.Tank), fact => fact.Label == "Kosten" && fact.Value == $"{rules.Operation.Squads[SquadType.Tank].Cost} Nachschub");
        Assert.Contains(ManualFacts.Of(WeaponType.Rifle), fact => fact.Label == "Schussweite" && fact.Value == $"{rules.Weapons[WeaponType.Rifle].Range} m");
        var wire = rules.Works.Engineering[WorkKind.Wire];
        Assert.Contains(ManualFacts.Of(WorkKind.Wire), fact => fact.Label == "Kosten" && fact.Value == $"{ManualFacts.PiecesOf(wire) * wire.Cost} Nachschub für {wire.Line} m");
    }
}
