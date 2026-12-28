using Bounding.Sim;

namespace Bounding.Game;

/// <summary>Puts the condition of a man into words.</summary>
public static class ManText
{
    public static string Describe(in SoldierState man)
    {
        var name = man.Gear switch
        {
            GearType.Launcher => "Panzerabwehrschütze",
            GearType.Cannon => "Panzerkommandant",
            GearType.Mortar => "Mörserschütze",
            _ => man.Weapon switch { WeaponType.MachineGun => "MG-Schütze", WeaponType.Marksman => "Scharfschütze", _ => "Schütze" },
        };
        if (man.Wound == Wound.Dead) return $"{name}. Gefallen.";
        if (man.Details is not { } details) return $"{name}. {(man.Wound == Wound.Critical ? "Bewusstlos." : "")}".TrimEnd();
        if (man.Wound == Wound.Critical) return $"{name}. Bewusstlos" + (details.IsBleeding ? " und blutet." : ". Die Blutung ist gestillt, behandeln kann man ihn nur im Sanitätszelt.");
        var spirit = (details.Spirit, details.Pressure) switch
        {
            (Spirit.Broken, _) => "In Panik",
            (_, Pressure.Paralysed) => "Starr vor Angst",
            (_, Pressure.Pinned) => "Liegt unter Feuer fest",
            (Spirit.Wavering, _) => "Verunsichert",
            (_, Pressure.Pressed) => "Unter Druck",
            _ => "Ruhig",
        };
        var wound = man.Wound switch
        {
            Wound.Severe => ", schwer verwundet" + (details.IsBleeding ? " und blutet" : ", braucht einen Sanitäter"),
            Wound.Light => ", leicht verwundet" + (details.IsTended ? " und verbunden" : ""),
            _ => "",
        };
        var doing = details.Doing is null ? "" : $"{details.Doing}. ";
        var gear = man.Gear switch
        {
            GearType.Launcher => Left(details.GearLeft, "Rakete", "Raketen"),
            GearType.Cannon => Left(details.GearLeft, "Panzergranate", "Panzergranaten"),
            GearType.Mortar => Left(details.GearLeft, "Mörsergranate", "Mörsergranaten"),
            _ => "",
        };
        return $"{name}. {doing}{spirit}{wound}. {details.Rounds} Schuss geladen, {details.SpareMagazines} {(details.SpareMagazines == 1 ? "Ersatzmagazin" : "Ersatzmagazine")}{gear}.";
    }

    private static string Left(int count, string one, string many) => count switch
    {
        0 => $", keine {many} mehr",
        1 => $", 1 {one}",
        _ => $", {count} {many}",
    };

    /// <summary>How much a man needs attention, to pick whom to show first.</summary>
    public static int Urgency(in SoldierState man) => man switch
    {
        { Wound: Wound.Dead } => -1,
        { Wound: Wound.Critical } => 0,
        { Wound: Wound.Severe } => 4,
        { Details.Spirit: Spirit.Broken } => 3,
        { Details.Pressure: >= Pressure.Pinned } => 2,
        _ => 1,
    };
}
