namespace Bounding.Sim;

public enum WeaponType : byte
{
    Rifle,
    MachineGun,

    /// <summary>With a scope, for single aimed shots at long range.</summary>
    Marksman,
}

public sealed class Weapon(WeaponType type)
{
    public WeaponType Type { get; } = type;
    public WeaponValues Values => Balance.Default.Weapons[Type];
    public int Rounds { get; private set; } = Balance.Default.Weapons[type].Magazine;
    public int SpareMagazines { get; internal set; } = Balance.Default.Weapons[type].SpareMagazines;

    internal void Spend() => Rounds--;

    internal void Reload()
    {
        if (SpareMagazines == 0) return;
        SpareMagazines--;
        Rounds = Values.Magazine;
    }
}
