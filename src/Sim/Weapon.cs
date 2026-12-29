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

    /// <summary>
    /// Rounds in magazines that were changed before they were empty. They go back into the pouch, not into the grass.
    /// In a quiet moment they are put together to full magazines, and once those have run out he loads what is left here.
    /// </summary>
    [field: IfMissing(0)]
    public int Loose { get; internal set; }

    /// <summary>All he has, in the weapon and in his pouches.</summary>
    public int Total => Rounds + SpareMagazines * Values.Magazine + Loose;

    /// <summary>How much of a full load is left, from 0 to 1 and more if a comrade has given him some.</summary>
    public float Share => Total / (float)((1 + Values.SpareMagazines) * Values.Magazine);

    /// <summary>What would be in the weapon after reloading. Full magazines come first.</summary>
    public int NextMagazine => SpareMagazines > 0 ? Values.Magazine : Math.Min(Loose, Values.Magazine);

    /// <summary>Enough loose rounds for another full magazine.</summary>
    internal bool CanFillMagazine => Loose >= Values.Magazine;

    internal void Spend() => Rounds--;

    internal void Reload()
    {
        var next = NextMagazine;
        if (next <= Rounds) return;
        if (SpareMagazines > 0) SpareMagazines--;
        else Loose -= next;
        Loose += Rounds;
        Rounds = next;
    }

    /// <summary>Gets a full magazine. Loose rounds beyond a full load stay behind.</summary>
    internal void Receive()
    {
        SpareMagazines++;
        Loose = Math.Clamp(Values.SpareMagazines * Values.Magazine - SpareMagazines * Values.Magazine + Values.Magazine - Rounds, 0, Loose);
    }

    /// <summary>Puts loose rounds together to a full magazine.</summary>
    internal void FillMagazine()
    {
        if (!CanFillMagazine) return;
        Loose -= Values.Magazine;
        SpareMagazines++;
    }
}
