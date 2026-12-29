namespace Bounding.Sim;

/// <summary>What decides an operation.</summary>
public enum VictoryGoal : byte
{
    /// <summary>Whoever holds the main base of the other side long enough wins.</summary>
    Base,

    /// <summary>As with the base, and whoever holds fewer sites for too long loses as well.</summary>
    BaseOrSupport,

    /// <summary>A base that has fallen only cuts its side off. The other one wins once hardly anybody of it can fight any more.</summary>
    LastMan,

    /// <summary>Nothing does, unless there is a time limit.</summary>
    Endless,
}

/// <summary>How an operation is won. The players choose it before the match.</summary>
/// <param name="BaseSeconds">For so long the enemy has to stand in a base with nobody left to defend it.</param>
/// <param name="SupportMinutes">For so long the support lasts a side that is far behind in sites. See <see cref="VictoryGoal.BaseOrSupport"/>.</param>
/// <param name="LimitMinutes">After this time whoever holds more sites wins, and while both hold as many it goes on. 0 for no limit.</param>
public sealed record VictoryRules(VictoryGoal Goal = VictoryGoal.Base, int BaseSeconds = 180, int SupportMinutes = 30, int LimitMinutes = 0)
{
    public const int LongestBaseSeconds = 3600;
    public const int MostMinutes = 255;

    /// <summary>The same rules with every number in the range that makes sense.</summary>
    public VictoryRules Fitted() => new(Enum.IsDefined(Goal) ? Goal : VictoryGoal.Base, Math.Clamp(BaseSeconds, 1, LongestBaseSeconds),
        Math.Clamp(SupportMinutes, 1, MostMinutes), Math.Clamp(LimitMinutes, 0, MostMinutes));
}
