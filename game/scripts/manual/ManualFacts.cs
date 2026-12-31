using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;

namespace Bounding.Game;

/// <summary>One line of figures or terms: what it is about, and what is to say about it.</summary>
public sealed record ManualFact(string Label, string Value);

/// <summary>
/// The figures of the manual. They all come from balance.json, so that they are right after every change there.
/// </summary>
/// <remarks>Free of the engine, so that the tests can use it.</remarks>
public static class ManualFacts
{
    private static readonly Balance Rules = Balance.Default;

    /// <summary>A squad on foot.</summary>
    public static IEnumerable<ManualFact> Of(SquadType type)
    {
        var values = Rules.Squads[type];
        if (values.Vehicle is { } vehicle)
        {
            foreach (var fact in Of(vehicle, values)) yield return fact;
        }
        else
        {
            yield return new("Stärke", values.Fireteams > 1 ? Words.Of($"{values.Size} Soldaten in {values.Fireteams} Gruppen") : Words.Of($"{values.Size} Soldaten"));
            yield return new("Waffen", values.Weapon == WeaponType.Rifle ? "Gewehre" : Words.Of($"{values.Carriers} {NameOf(values.Weapon)}, sonst Gewehre"));
            if (values.Gear != GearType.None) yield return new("Schwere Waffe", Words.Of($"{NameOf(values.Gear)} mit {Rules.Gear[values.Gear].Supply} {AmmunitionOf(values.Gear)}"));
            if (type == SquadType.Drone) yield return new("Drohnen", Words.Of($"{Rules.Drones.Kinds[DroneKind.Scout].Stock} Aufklärungsdrohnen, {Rules.Drones.Kinds[DroneKind.Strike].Stock} Angriffsdrohnen"));
            if (type == SquadType.Jammer) yield return new("Störsender", Words.Of($"wirkt {Rules.Drones.JammerRadius:0} m weit"));
        }
        yield return new("Sicht bei Tag", values.Sight > 1
            ? Words.Of($"{Rules.Perception.Range:0} m, im Stillstand {Rules.Perception.Range * values.Sight:0} m") : Metres(Rules.Perception.Range));
        if (values.Vehicle is not null) yield return new("Wärmebildgerät", "Ja, sieht auch nachts weit");
        else if (values.Thermal) yield return new("Wärmebildgerät", "Ja, aber nur im Stillstand");

        if (!Rules.Operation.Squads.TryGetValue(type, out var recruit)) yield break;
        yield return new("Kosten", Supply(recruit.Cost));
        yield return new("Kommt aus", OperationText.NameOf(recruit.From));
        yield return new("Dauer", Seconds(recruit.Seconds));
        if (recruit.Replacement > 0) yield return new("Ersatz für einen Soldaten", Supply(recruit.Replacement));
    }

    private static IEnumerable<ManualFact> Of(VehicleType vehicle, SquadValues squad)
    {
        var values = Rules.Vehicles[vehicle];
        yield return new("Besatzung", Words.Of($"{squad.Size} Soldaten"));
        if (values.Seats > 0) yield return new("Platz für", Words.Of($"{values.Seats} Soldaten"));
        yield return new("Waffen", values.Cannon is not { } cannon ? NameOf(values.Weapon) : Words.Of($"{NameOf(cannon.Gear)} und {NameOf(values.Weapon)}"));
        if (values.AirDefence is { } guard)
        {
            yield return new("Radar", Words.Of($"findet Drohnen bis {guard.RadarRange:0} m"));
            yield return new("Gegen Drohnen", Words.Of($"schießt bis {guard.FireRange:0} m weit"));
        }
        yield return new("Geschwindigkeit", Words.Of($"{Kilometres(values.Speed)} km/h auf der Straße, {Kilometres(values.Speed * values.OffRoad)} km/h im Gelände"));
        yield return new("Zu hören", Words.Of($"bis {values.HeardFrom:0} m, im Stand halb so weit"));
        yield return new("Reparatur", Words.Of($"bis zu {values.RepairCost:0} Nachschub und {values.RepairSeconds:0} Sekunden"));
    }

    /// <summary>How much of a vehicle each weapon takes away with an average hit, from the front, the side and the rear.</summary>
    public static IEnumerable<ManualFact> ArmourOf(VehicleType vehicle) => Rules.Vehicles[vehicle].Hits
        .Select(hit => new ManualFact(NameOf(hit.Key), hit.Value.Front == hit.Value.Side && hit.Value.Side == hit.Value.Rear
            ? Words.Of($"{Percent(hit.Value.Front)} %")
            : Words.Of($"vorn {Percent(hit.Value.Front)} %, Seite {Percent(hit.Value.Side)} %, hinten {Percent(hit.Value.Rear)} %")));

    public static IEnumerable<ManualFact> Of(WeaponType type)
    {
        var values = Rules.Weapons[type];
        yield return new("Schussweite", Metres(values.Range));
        yield return new("Magazin", Words.Of($"{values.Magazine} Schuss, dazu {values.SpareMagazines} Ersatzmagazine"));
        yield return new("Feuer", values.RoundsPerBurst > 1
            ? Words.Of($"{values.RoundsPerBurst} Schuss je Feuerstoß, alle {values.SecondsBetweenBursts:0.#} Sekunden einer") : Words.Of($"ein Schuss alle {values.SecondsBetweenBursts:0.#} Sekunden"));
        yield return new("Nachladen", Seconds(values.ReloadSeconds));
        // Dispersion is in thousandths of the distance.
        yield return new("Streuung", Words.Of($"etwa {values.Dispersion * 10:0} cm auf 100 m, im Liegen und in Ruhe"));
    }

    public static IEnumerable<ManualFact> Of(GearType type)
    {
        var (gear, cannon) = (Rules.Gear[type], CannonValues.Of(type));
        var (shortest, range, clearance) = type switch
        {
            GearType.Launcher => (Rules.Launcher.ShortestRange, Rules.Launcher.Range, Rules.Launcher.OwnMenClearance),
            GearType.Mortar => (Rules.Mortar.ShortestRange, Rules.Mortar.Range, Rules.Mortar.OwnMenClearance),
            _ when cannon is not null => (cannon.ShortestRange, cannon.Range, cannon.OwnMenClearance),
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
        };
        yield return new("Schussweite", Words.Of($"{shortest:0} bis {range:0} m"));
        yield return new("Vorrat", Words.Of($"{gear.Supply} {AmmunitionOf(type)}"));
        if (type == GearType.Mortar)
        {
            yield return new("Aufbauen", Seconds(Rules.Mortar.SetUpSeconds));
            yield return new("Flugzeit", Words.Of($"{Rules.Mortar.FlightSeconds:0} bis {Rules.Mortar.FlightSeconds + Rules.Mortar.LongerSeconds:0} Sekunden"));
            yield return new("Auf Befehl", Words.Of($"{Rules.Mortar.BombsOrdered} Granaten"));
        }
        else if (cannon is { IsAutomatic: true }) yield return new("Feuer", Words.Of($"{cannon.Burst} Schuss je Feuerstoß, dazwischen {cannon.ReloadSeconds:0.#} Sekunden Pause"));
        else yield return new("Nachladen", Seconds(cannon?.ReloadSeconds ?? Rules.Launcher.ReloadSeconds));
        if (cannon is not null) yield return new("Auf Befehl", Words.Of($"{cannon.ShellsOrdered} Granaten"));
        yield return new("Abstand zu eigenen Leuten", Words.Of($"mindestens {clearance:0} m vom Ziel"));
        yield return new("Auffüllen", Words.Of($"{gear.Cost:0.#} Nachschub je Schuss"));
    }

    public static IEnumerable<ManualFact> OfHandGrenade() =>
    [
        new("Wurfweite", Metres(Rules.Grenades.ThrowRange)),
        new("Durch ein oberes Fenster", Words.Of($"bis {Rules.Grenades.WindowRange:0} m, {Rules.Grenades.WindowChanceNear * 100:0} bis {Rules.Grenades.WindowChanceFar * 100:0} von 100 gehen hinein")),
        new("Vorrat", Words.Of($"{Rules.Grenades.PerMan} je Soldat")),
        new("Zünder", Seconds(Rules.Grenades.FuseSeconds)),
        new("Gefährlich", Words.Of($"bis {Rules.Grenades.Radius:0} m, am meisten auf den ersten {Rules.Grenades.HalfRadius:0} m")),
    ];

    public static IEnumerable<ManualFact> OfSmokeGrenade() =>
    [
        new("Wurfweite", Metres(Rules.Smoke.ThrowRange)),
        new("Vorrat", Words.Of($"{Rules.Smoke.GrenadesPerMan} je Soldat")),
        new("Wolke", Words.Of($"etwa {Rules.Smoke.Radius * 2:0} m breit")),
        new("Hält an", Seconds(Rules.Smoke.Seconds)),
    ];

    public static IEnumerable<ManualFact> Of(DroneKind kind)
    {
        var values = Rules.Drones.Kinds[kind];
        yield return new("Reichweite", Metres(values.Range));
        yield return new("Flugzeit", Seconds(values.FlightSeconds));
        yield return new("Geschwindigkeit", Words.Of($"{Kilometres(values.Speed)} km/h"));
        if (kind == DroneKind.Scout) yield return new("Sieht", Words.Of($"{Rules.Drones.ViewRadius:0} m im Umkreis"));
        yield return new("Zu hören", Words.Of($"bis {values.HeardFrom:0} m"));
        yield return new("Vorrat", Words.Of($"{values.Stock} je Trupp"));
        yield return new("Auffüllen", Words.Of($"{values.Cost:0.#} Nachschub je Drohne"));
    }

    public static IEnumerable<ManualFact> Of(FireKind kind)
    {
        var rules = Rules.Artillery;
        yield return new("Kosten", Supply(rules.Calls[kind].Cost));
        yield return new("Granaten", Words.Of($"{rules.Calls[kind].Shells}"));
        yield return new(kind == FireKind.Flare ? "Erstes Licht" : "Erster Einschlag", Words.Of($"nach etwa {rules.PrepareSeconds + rules.FlightSeconds:0} Sekunden"));
        yield return new("Bereit", Words.Of($"{rules.FirstReadySeconds:0} Sekunden nach Beginn, danach {rules.Calls[kind].ReadySeconds ?? rules.ReadySeconds:0} Sekunden nach jedem Einsatz"));
        if (kind == FireKind.Explosive) yield return new("Abstand zu eigenen Leuten", Words.Of($"mindestens {rules.OwnMenClearance:0} m vom Ziel"));
        if (kind != FireKind.Flare) yield break;
        yield return new("Brenndauer", Seconds(rules.Flare.Seconds));
        yield return new("Erhellt", Words.Of($"etwa {rules.Flare.Radius * 2:0} m im Durchmesser"));
    }

    public static IEnumerable<ManualFact> Of(StructureKind kind)
    {
        var values = Rules.Operation.Structures[kind];
        if (kind == StructureKind.Base) yield return new("Kosten", "Steht von Anfang an");
        else
        {
            yield return new("Kosten", Supply(values.Cost));
            yield return new("Bauzeit", Words.Of($"{values.Seconds:0} Sekunden mit {Rules.Operation.FullCrew} Pionieren"));
        }
        var squads = Rules.Operation.Squads.Where(squad => squad.Value.From == kind).Select(squad => Words.Of(OperationText.NameOf(squad.Key))).ToList();
        if (squads.Count > 0) yield return new("Trupps", string.Join(", ", squads));
        if (kind == StructureKind.AidStation)
        {
            yield return new("Betten", Words.Of($"{Rules.Medical.Beds}"));
            yield return new("Tragen", Words.Of($"{Rules.Medical.StretchersPerStation}"));
            yield return new("Behandlung", Words.Of($"{Rules.Medical.TreatSeconds[Wound.Light]:0} bis {Rules.Medical.TreatSeconds[Wound.Critical]:0} Sekunden, je nach Wunde"));
        }
        if (kind != StructureKind.Outpost) yield break;
        var outpost = Rules.Operation.Outpost;
        yield return new("Vorrat", Words.Of($"bis zu {outpost.Stock:0} Nachschub"));
        yield return new("Versorgt", Words.Of($"{outpost.Range:0} m im Umkreis"));
        yield return new("Platz", Words.Of($"höchstens {outpost.RoadRange:0} m neben einer Straße, mindestens {outpost.Spacing:0} m vom Stützpunkt und vom nächsten Vorposten"));
        yield return new("Höchstens", Words.Of($"{outpost.Most} Vorposten"));
    }

    public static IEnumerable<ManualFact> Of(WorkKind kind)
    {
        var rules = Rules.Works;
        if (!rules.Engineering.TryGetValue(kind, out var values))
        {
            var seconds = kind switch { WorkKind.Trench => rules.TrenchSeconds, WorkKind.Sandbags => rules.SandbagSeconds, _ => rules.FoxholeSeconds };
            yield return new("Wer", "Alle Trupps zu Fuß");
            yield return Longest();
            yield return new("Arbeit je Meter", Words.Of($"{seconds:0} Sekunden für einen Soldaten, {seconds / rules.EngineerSpeed:0} für einen Pionier"));
            yield break;
        }
        var pieces = PiecesOf(values);
        yield return new("Wer", "Nur Pioniere");
        if (kind != WorkKind.GunNest) yield return Longest();
        yield return new("Kosten", pieces > 1 ? Words.Of($"{pieces * values.Cost:0} Nachschub für {values.Line:0} m") : Supply(values.Cost));
        yield return new("Arbeit", Words.Of($"{values.Seconds / rules.EngineerSpeed:0} Sekunden je Stück für einen Pionier, {pieces} Stück"));
        yield return new("Wegräumen", Words.Of($"{values.ClearSeconds / rules.EngineerSpeed:0} Sekunden je Stück für einen Pionier"));
    }

    private static ManualFact Longest() => new("Länge", Words.Of($"Frei wählbar, höchstens {Rules.Works.LongestLine:0} m auf einmal"));

    /// <summary>How many pieces come of it when it is ordered at a point.</summary>
    public static int PiecesOf(EngineeringValues values) => (int)MathF.Round(values.Line / values.Spacing) + 1;

    public static IEnumerable<ManualFact> OfSites()
    {
        foreach (var (kind, inflow) in Rules.Operation.SiteInflow)
            yield return new(OperationText.NameOf(kind), PerMinute(inflow));
        yield return new("Einnehmen", Words.Of($"{Rules.Operation.CaptureSeconds:0} Sekunden mit {Rules.Operation.FullCaptureCrew} Soldaten, mit weniger dauert es länger"));
    }

    /// <summary>How large the armies become with each choice of the menu.</summary>
    public static IEnumerable<ManualFact> OfForces() => Rules.Operation.Forces.Select(force => new ManualFact(
        force.Key switch { ForceSize.Small => "Klein", ForceSize.Medium => "Mittel", _ => "Groß" },
        Words.Of($"{force.Value.StartMen} Soldaten, für jeden verbundenen Ort {force.Value.MenPerSite} mehr")));

    public static IEnumerable<ManualFact> OfSupply() =>
    [
        new("Vom Kartenrand", PerMinute(Rules.Operation.BaseInflow)),
        new("Lastwagen", Words.Of($"alle {Rules.Operation.TruckSeconds:0} Sekunden einer, ab {Rules.Operation.TruckSites + 1} Orten seltener und voller")),
    ];

    public static IEnumerable<ManualFact> OfRefills()
    {
        var rules = Rules.Operation;
        yield return new("Magazin", Words.Of($"{rules.MagazineCost:0.#} Nachschub"));
        foreach (var gear in new[] { GearType.Launcher, GearType.Mortar, GearType.Cannon, GearType.Autocannon, GearType.AirGun })
            yield return new(NameOf(gear), Words.Of($"{Rules.Gear[gear].Cost:0.#} Nachschub je Schuss"));
        foreach (var (kind, drone) in Rules.Drones.Kinds) yield return new(NameOf(kind), Supply(drone.Cost));
        yield return new("Ersatz für einen Soldaten", Words.Of($"{rules.Squads[SquadType.Rifle].Replacement:0.#} Nachschub für einen Schützen, mehr für Trupps mit schweren Waffen"));
    }

    public static IEnumerable<ManualFact> OfConditions()
    {
        foreach (var (daylight, values) in Rules.Conditions.Daylight)
            if (values.Sight is { } sight) yield return new(daylight == Daylight.Night ? "Nacht" : "Dämmerung", Words.Of($"Sicht {sight:0} m, Geräusche tragen weiter"));
        foreach (var (weather, values) in Rules.Conditions.Weather)
        {
            if (values.Sight is not { } sight) continue;
            var name = weather switch { Weather.Rain => "Regen", Weather.Snow => "Schnee", Weather.Sandstorm => "Sandsturm", _ => "Nebel" };
            yield return new(name, values.Hearing < 1 ? Words.Of($"Sicht {sight:0} m, schluckt Geräusche") : Words.Of($"Sicht {sight:0} m"));
        }
        yield return new("Gehen im Schnee", Words.Of($"{(1 - Rules.Movement.SnowSpeed) * 100:0} % langsamer, außer auf Straßen und Eis"));
    }

    public static string NameOf(WeaponType type) => type switch
    {
        WeaponType.Rifle => "Gewehr",
        WeaponType.MachineGun => "Maschinengewehr",
        WeaponType.Marksman => "Scharfschützengewehr",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
    };

    public static string NameOf(GearType type) => type switch
    {
        GearType.Launcher => "Panzerfaust",
        GearType.Mortar => "Mörser",
        GearType.Cannon => "Kanone",
        GearType.Autocannon => "Maschinenkanone",
        GearType.AirGun => "Flugabwehrkanone",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
    };

    public static string NameOf(DroneKind kind) => kind switch
    {
        DroneKind.Scout => "Aufklärungsdrohne",
        DroneKind.Strike => "Angriffsdrohne",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    public static string NameOf(Explosive explosive) => explosive switch
    {
        Explosive.HandGrenade => "Handgranate",
        Explosive.Shell => "Artillerie",
        Explosive.DroneCharge => "Angriffsdrohne",
        Explosive.Rocket => "Panzerfaust",
        Explosive.MortarBomb => "Mörser",
        Explosive.TankShell => "Kanone",
        Explosive.AutocannonShell => "Maschinenkanone",
        Explosive.Mine => "Mine",
        Explosive.TankMine => "Panzermine",
        _ => throw new ArgumentOutOfRangeException(nameof(explosive), explosive, null),
    };

    private static string AmmunitionOf(GearType type) => type == GearType.Launcher ? "Raketen" : "Granaten";

    /// <summary>Larger armies are supplied with more.</summary>
    private static string PerMinute(float inflow)
    {
        float Of(ForceSize force) => inflow * Rules.Operation.Forces[force].Supply;
        return Words.Of($"{Of(ForceSize.Small):0}, {Of(ForceSize.Medium):0} oder {Of(ForceSize.Large):0} Nachschub je Minute, je nach Größe der Armeen");
    }

    private static string Metres(float metres) => Words.Of($"{metres:0} m");
    private static string Seconds(float seconds) => Words.Of($"{seconds:0.#} Sekunden");
    private static string Supply(float cost) => Words.Of($"{cost:0.#} Nachschub");
    private static int Kilometres(float metresPerSecond) => (int)MathF.Round(metresPerSecond * 3.6f);
    private static int Percent(float share) => (int)MathF.Round(MathF.Min(1, share) * 100);
}
