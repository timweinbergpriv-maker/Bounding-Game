using Bounding.Sim;

namespace Bounding.Game;

/// <summary>Puts the condition of a man into words.</summary>
public static class ManText
{
    public static string Describe(in SoldierState man)
    {
        var name = man.Weapon == WeaponType.MachineGun ? "MG-Schütze" : "Schütze";
        if (man.Wound == Wound.Dead) return $"{name}. Gefallen.";
        if (man.Wound == Wound.Critical || man.Details is not { } details) return $"{name}. Bewusstlos.";
        var spirit = (details.Spirit, details.Pressure) switch
        {
            (Spirit.Broken, _) => "Gebrochen",
            (_, Pressure.Paralysed) => "Gelähmt",
            (_, Pressure.Pinned) => "Niedergehalten",
            (Spirit.Wavering, _) => "Wankt",
            (_, Pressure.Pressed) => "Unter Druck",
            _ => "Ruhig",
        };
        var wound = man.Wound switch
        {
            Wound.Severe => ", schwer verwundet" + (details.IsBleeding ? " und blutet" : ""),
            Wound.Light => ", leicht verwundet",
            _ => "",
        };
        var doing = details.Doing is null ? "" : $"{details.Doing}. ";
        return $"{name}. {doing}{spirit}{wound}. {details.Rounds} Schuss, {details.SpareMagazines} Magazine.";
    }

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
