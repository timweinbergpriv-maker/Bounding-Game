namespace Bounding.Sim;

public enum ActionStatus : byte
{
    Running,
    Done,
    Failed,
}

/// <summary>
/// One thing a soldier does, from start to end. It steers the body of its soldier only
/// through <see cref="Soldier.WantedVelocity"/>, stance and facing.
/// </summary>
public abstract class SoldierAction(string reason)
{
    /// <summary>Why the soldier does this, in words the player may read.</summary>
    public string Reason { get; } = reason;

    internal abstract void Start(Soldier soldier);
    internal abstract ActionStatus Step(Soldier soldier);

    /// <summary>Called when another action takes over before this one has ended.</summary>
    internal virtual void Cancel(Soldier soldier) => soldier.WantedVelocity = default;
}
