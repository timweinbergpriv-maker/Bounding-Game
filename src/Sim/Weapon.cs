namespace Bounding.Sim;

public enum WeaponType : byte
{
    Rifle,
    MachineGun,
}

public sealed class Weapon(WeaponType type)
{
    public WeaponType Type { get; } = type;
    public WeaponValues Values { get; } = Balance.Default.Weapons[type];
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
