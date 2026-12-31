namespace Bounding.Sim;

public enum Pressure : byte
{
    Calm,
    Pressed,
    Pinned,
    Paralysed,
}

public enum Spirit : byte
{
    Steady,
    Wavering,
    Broken,
}

public enum Wound : byte
{
    None,

    /// <summary>He is slower and aims worse until he or a comrade has bandaged it.</summary>
    Light,

    /// <summary>He can neither walk nor stand up. A medic can treat him where he lies.</summary>
    Severe,

    /// <summary>Unconscious. A bandage keeps him alive, but only an aid station gets him back on his feet.</summary>
    Critical,
    Dead,
}

public enum BodyPart : byte
{
    Head,
    Torso,
    Limbs,
}

/// <summary>Suppression, morale, stamina and wounds of one soldier.</summary>
public sealed class Condition
{
    private static readonly SuppressionValues SuppressionRules = Balance.Default.Suppression;
    private static readonly MoraleValues MoraleRules = Balance.Default.Morale;
    private static readonly StaminaValues StaminaRules = Balance.Default.Stamina;
    private static readonly WoundValues WoundRules = Balance.Default.Wounds;

    private ExperienceValues _experience;
    private float _nerves;
    private float _courage;
    private float _moraleCap = MoraleRules.Start;
    private float _secondsSinceFire = 1000;
    private float _secondsSinceFlanked = 1000;
    private float _secondsPinned;
    private float _secondsToLive;

    internal Condition(RandomStream random, Experience experience = Experience.Settled)
    {
        _experience = Balance.Default.Experience[experience];
        _nerves = (0.85f + 0.3f * random.Next()) * _experience.Nerves;
        _courage = (0.85f + 0.3f * random.Next()) * _experience.Courage;
    }

    public float Suppression { get; private set; }
    public float Morale { get; private set; } = MoraleRules.Start;

    /// <summary>True when his morale is as good as it can still get after those the squad has lost.</summary>
    internal bool IsAsSteadyAsCanBe => Morale >= _moraleCap;
    public float Stamina { get; private set; } = 100;
    public Spirit Spirit { get; private set; }
    public Wound Wound { get; private set; }

    /// <summary>True while a wound kills him if nobody stops the bleeding.</summary>
    public bool IsBleeding { get; private set; }

    /// <summary>True once a light wound is bandaged, or a worse one was treated. It no longer hinders him.</summary>
    public bool IsTended { get; private set; }

    /// <summary>
    /// True as long as somebody can still do something for him: a light wound wants a bandage, a severe
    /// one a medic, and with a critical one he has to get to an aid station.
    /// </summary>
    public bool NeedsCare => IsAlive && Wound != Wound.None && !IsTended;

    public Pressure Pressure => Suppression switch
    {
        < 25 => Pressure.Calm,
        < 50 => Pressure.Pressed,
        < 75 => Pressure.Pinned,
        _ => Pressure.Paralysed,
    };

    /// <summary>True once he has been carried off the battlefield. From then on he takes no part in the match.</summary>
    public bool IsEvacuated { get; private set; }

    /// <summary>True once he has given himself up. He fights no more and nobody shoots at him.</summary>
    public bool IsCaptive { get; private set; }

    /// <summary>True for a man who takes part in the fight: not out of action, not carried off, not a prisoner.</summary>
    public bool IsConscious => Wound < Wound.Critical && !IsEvacuated && !IsCaptive;

    /// <summary>True for a man who holds the ground he stands on. A badly wounded one cannot go anywhere: alone he neither keeps a place, a road or a base from the enemy nor takes one.</summary>
    public bool HoldsGround => Wound < Wound.Severe && IsConscious;
    public bool IsAlive => Wound < Wound.Dead;
    /// <summary>
    /// True for a man out of breath. He stays so until he has got his wind back: otherwise he would
    /// run three steps and walk three for the rest of his way.
    /// </summary>
    public bool IsTired { get; private set; }
    public float SecondsSinceFire => _secondsSinceFire;

    internal float Dispersion =>
        SuppressionRules.Dispersion[Pressure]
        * _experience.Dispersion
        * (IsTired ? StaminaRules.TiredDispersion : 1)
        * (Wound == Wound.Light && !IsTended ? WoundRules.LightDispersion : Wound == Wound.Severe ? WoundRules.SevereDispersion : 1);

    /// <summary>A bullet or fragment came near. The amount already includes distance and cover.</summary>
    internal void Suppress(float amount, bool fromFlank)
    {
        Suppression = MathF.Min(100, Suppression + amount * _nerves);
        _secondsSinceFire = 0;
        if (!fromFlank || _secondsSinceFlanked < MoraleRules.FlankedSeconds) return;
        _secondsSinceFlanked = 0;
        ChangeMorale(MoraleRules.Flanked);
    }

    internal void ChangeMorale(float amount)
    {
        Morale = Math.Clamp(Morale + (amount < 0 ? amount / _courage : amount * _courage), 0, _moraleCap);
        if (Morale < MoraleRules.Broken) Spirit = Spirit.Broken;
        else if (Morale < MoraleRules.Wavering && Spirit == Spirit.Steady) Spirit = Spirit.Wavering;
        // Better only with a margin, so that nobody flickers between two moods.
        else if (Morale >= MoraleRules.Wavering + MoraleRules.Hysteresis) Spirit = Spirit.Steady;
        else if (Morale >= MoraleRules.Broken + MoraleRules.Hysteresis && Spirit == Spirit.Broken) Spirit = Spirit.Wavering;
    }

    internal void LoseComrade()
    {
        _moraleCap = MathF.Max(MoraleRules.LowestCap, _moraleCap - MoraleRules.CapPerDead);
        ChangeMorale(MoraleRules.ComradeKilled);
    }

    internal Wound Hit(BodyPart part, RandomStream random)
    {
        var roll = random.Next();
        var wound = Wound.Dead;
        foreach (var (grade, chance) in WoundRules.Chances[part])
        {
            roll -= chance;
            if (roll >= 0) continue;
            wound = grade;
            break;
        }
        // A second hit never helps: it makes things worse by at least one grade.
        return Suffer((Wound)Math.Min((int)Wound.Dead, Math.Max((int)wound, Wound == Wound.None ? 0 : (int)Wound + 1)), random);
    }

    internal Wound Suffer(Wound wound, RandomStream random)
    {
        Wound = wound;
        IsTended = false;
        IsBleeding = Wound is Wound.Severe or Wound.Critical;
        if (IsBleeding)
        {
            var range = Wound == Wound.Severe ? WoundRules.SevereDeathSeconds : WoundRules.CriticalDeathSeconds;
            _secondsToLive = range[0] + (range[1] - range[0]) * random.Next();
        }
        return Wound;
    }

    /// <summary>What anyone can do for a comrade or himself: it saves his life, and is enough for a light wound.</summary>
    internal void Bandage()
    {
        IsBleeding = false;
        IsTended = Wound == Wound.Light;
    }

    internal void StopBleeding() => IsBleeding = false;

    /// <summary>Some quiet at an aid station does him good. He comes back as he set out, as far as his losses allow.</summary>
    internal void Rest() => ChangeMorale(MathF.Max(0, MoraleRules.Start - Morale) / _courage);

    /// <summary>What a medic does for a severe wound, and an aid station for any: he can fight again.</summary>
    internal void Treat()
    {
        if (!IsAlive || Wound == Wound.None) return;
        (Wound, IsBleeding, IsTended) = (Wound.Light, false, true);
    }

    internal void Evacuate() => IsEvacuated = true;

    internal void GiveUp() => IsCaptive = true;

    /// <summary>His own side has him back. The relief is enough to walk back on, no more.</summary>
    internal void Free()
    {
        IsCaptive = false;
        if (Spirit != Spirit.Broken) return;
        Morale = MathF.Max(Morale, MathF.Min(_moraleCap, MoraleRules.Broken + MoraleRules.Hysteresis));
        Spirit = Spirit.Wavering;
    }

    /// <summary>He has seen enough to count as more experienced. What makes him himself stays as it is.</summary>
    internal void Grow(Experience to)
    {
        var next = Balance.Default.Experience[to];
        _nerves *= next.Nerves / _experience.Nerves;
        _courage *= next.Courage / _experience.Courage;
        _experience = next;
    }

    /// <summary>Returns true in the moment in which he bleeds to death.</summary>
    internal bool Pass(float seconds, float speed, bool isCrawling, bool isAlone, bool squadFiresBack)
    {
        if (IsBleeding && (_secondsToLive -= seconds) <= 0)
        {
            Wound = Wound.Dead;
            IsBleeding = false;
            return true;
        }

        _secondsSinceFire += seconds;
        _secondsSinceFlanked += seconds;
        var decay = _secondsSinceFire > SuppressionRules.FastDecayAfterSeconds ? SuppressionRules.FastDecay : SuppressionRules.Decay;
        Suppression = MathF.Max(0, Suppression - decay * seconds);

        var effort = speed > 2.4f ? StaminaRules.Run : speed < 0.1f ? StaminaRules.Rest : isCrawling ? StaminaRules.Crawl : StaminaRules.Walk;
        Stamina = Math.Clamp(Stamina + effort * seconds, 0, 100);
        if (Stamina < StaminaRules.Tired) IsTired = true;
        else if (Stamina >= StaminaRules.Fresh) IsTired = false;

        _secondsPinned = Pressure >= Pressure.Pinned && !squadFiresBack ? _secondsPinned + seconds : 0;
        // Being alone wears a man down while the bullets fly. Once it is quiet he gathers himself
        // like anybody else: otherwise the last man of a squad would never get up again.
        if (isAlone && _secondsSinceFire <= MoraleRules.RecoveryAfterSeconds) ChangeMorale(MoraleRules.AlonePerSecond * seconds);
        if (_secondsPinned > MoraleRules.HelplessAfterSeconds) ChangeMorale(MoraleRules.HelplessPerSecond * seconds);
        if (_secondsSinceFire > MoraleRules.RecoveryAfterSeconds) ChangeMorale(MoraleRules.RecoveryPerSecond * seconds);
        return false;
    }
}
