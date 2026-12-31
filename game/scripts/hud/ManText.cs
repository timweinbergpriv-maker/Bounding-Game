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
            GearType.Cannon or GearType.Autocannon or GearType.AirGun => "Panzerkommandant",
            GearType.Mortar => "Mörserschütze",
            _ => man.Weapon switch { WeaponType.MachineGun => "MG-Schütze", WeaponType.Marksman => "Scharfschütze", _ => "Schütze" },
        };
        if (man.Wound == Wound.Dead) return Words.Of($"{name}. Gefallen.");
        if (man.Gesture == Gesture.GivenUp)
            return man.Wound == Wound.Severe ? Words.Of($"{name}. Hat sich ergeben, liegt schwer verwundet und kann nicht gehen.")
                : Words.Of($"{name}. Hat sich ergeben und geht in Gefangenschaft.");
        if (man.Details is not { } details) return man.Wound == Wound.Critical ? Words.Of($"{name}. Bewusstlos.") : Words.Of($"{name}.");
        if (man.Wound == Wound.Critical) return details.IsBleeding ? Words.Of($"{name}. Bewusstlos und blutet.")
            : Words.Of($"{name}. Bewusstlos. Die Blutung ist gestillt, behandeln kann man ihn nur im Sanitätszelt.");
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
            Wound.Severe => details.IsBleeding ? ", schwer verwundet und blutet" : ", schwer verwundet, braucht einen Sanitäter",
            Wound.Light => details.IsTended ? ", leicht verwundet und verbunden" : ", leicht verwundet",
            _ => "",
        };
        var doing = details.Doing is null ? "" : Words.Of($"{details.Doing}. ");
        name = details.Experience switch
        {
            Experience.New => Words.Of($"{name}, neu"),
            Experience.Settled => Words.Of($"{name}, eingelebt"),
            Experience.Seasoned => Words.Of($"{name}, erfahren"),
            _ => Words.Of($"{name}, sehr erfahren"),
        };
        var gear = man.Gear switch
        {
            GearType.Launcher => Left(details.GearLeft, "Rakete", "Raketen"),
            GearType.Cannon => Left(details.GearLeft, "Panzergranate", "Panzergranaten"),
            GearType.Autocannon or GearType.AirGun => Left(details.GearLeft, "Sprenggranate", "Sprenggranaten"),
            GearType.Mortar => Left(details.GearLeft, "Mörsergranate", "Mörsergranaten"),
            _ => "",
        };
        return Words.Of($"{name}. {doing}{spirit}{wound}. {details.Rounds} Schuss geladen, {details.SpareMagazines} {(details.SpareMagazines == 1 ? "Ersatzmagazin" : "Ersatzmagazine")}{gear}.");
    }

    /// <summary>The word for a step of experience, as it stands behind a name.</summary>
    public static string ExperienceName(Experience experience) => experience switch
    {
        Experience.New => Words.Of("neu"),
        Experience.Settled => Words.Of("eingelebt"),
        Experience.Seasoned => Words.Of("erfahren"),
        _ => Words.Of("sehr erfahren"),
    };

    private static string Left(int count, string one, string many) => count switch
    {
        0 => Words.Of($", keine {many} mehr"),
        1 => Words.Of($", 1 {one}"),
        _ => Words.Of($", {count} {many}"),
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
