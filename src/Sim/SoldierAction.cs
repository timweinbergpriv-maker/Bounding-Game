using System.Numerics;

namespace Bounding.Sim;

public enum ActionKind : byte
{
    HugGround,
    TakeCover,
    SelfAid,
    FallBack,
    AimedFire,
    SuppressiveFire,
    Reload,
    FollowOrder,
    Rescue,
    ThrowSmoke,
    TakeWeapon,
    Rest,
    Guard,
    ThrowGrenade,
    Dodge,
    Dig,
    FlyDrone,
    ShootDrone,
    EvadeDrone,
    LaunchRocket,
    CarryStretcher,
    FireMission,
    FetchAmmunition,
}

/// <summary>
/// What anyone who sees a man can tell he is doing with his hands, friend or enemy. It names no
/// intention: whether he falls back, keeps watch or rests is not seen by looking at him.
/// </summary>
public enum Gesture : byte
{
    None,
    Reloading,
    ThrowingGrenade,
    ThrowingSmoke,
    Digging,
    /// <summary>Kneels over a wounded man and looks after him.</summary>
    Treating,
    /// <summary>Pulls a wounded man along.</summary>
    Dragging,
    /// <summary>Dresses his own wound.</summary>
    Bandaging,
    /// <summary>Takes up a weapon that lies on the ground.</summary>
    PickingUp,
    /// <summary>Has a launcher on his shoulder.</summary>
    Launching,
    /// <summary>Kneels at a mortar and drops bombs into the tube.</summary>
    ServingMortar,
    /// <summary>Gets his breath back, the weapon down.</summary>
    Resting,
    /// <summary>Steers a drone, his eyes on the controller in his hands.</summary>
    Flying,
    /// <summary>Has given himself up: his hands are up and empty.</summary>
    GivenUp,
    /// <summary>Has just been given ammunition and puts it away.</summary>
    Refilling,
}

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
public abstract class SoldierAction(ActionKind kind, string reason)
{
    public ActionKind Kind { get; } = kind;

    /// <summary>Why the soldier does this, in words the player may read.</summary>
    public virtual string Reason { get; } = reason;

    /// <summary>What an onlooker sees of it right now.</summary>
    public virtual Gesture Gesture => Gesture.None;

    /// <summary>False while something else may only take over in an emergency.</summary>
    internal virtual bool IsInterruptible => true;

    internal virtual void Start(Soldier soldier)
    {
    }

    internal abstract ActionStatus Step(Soldier soldier);

    /// <summary>Cleans up, whether the action is finished or something else takes over.</summary>
    internal virtual void End(Soldier soldier) => soldier.WantedVelocity = Vector2.Zero;
}

/// <summary>Lies flat and does nothing until the fire lets up.</summary>
internal sealed class HugGroundAction() : SoldierAction(ActionKind.HugGround, "Kommt nicht mehr hoch")
{
    internal override ActionStatus Step(Soldier soldier)
    {
        soldier.Stance = Stance.Prone;
        return soldier.Condition.Pressure == Pressure.Paralysed ? ActionStatus.Running : ActionStatus.Done;
    }
}

/// <summary>Keeps something up for a while in a low stance, then takes effect.</summary>
internal abstract class TimedAction(ActionKind kind, string reason, float seconds, Stance stance) : SoldierAction(kind, reason)
{
    private int _ticksLeft = World.Ticks(seconds);

    internal override bool IsInterruptible => false;

    internal override void Start(Soldier soldier)
    {
        if (soldier.Stance != Stance.Prone) soldier.Stance = stance;
    }

    internal override ActionStatus Step(Soldier soldier)
    {
        if (--_ticksLeft > 0) return ActionStatus.Running;
        Finish(soldier);
        return ActionStatus.Done;
    }

    protected abstract void Finish(Soldier soldier);
}

internal sealed class SelfAidAction(bool isLight)
    : TimedAction(ActionKind.SelfAid, "Verbindet sich selbst",
        isLight ? Balance.Default.Wounds.LightAidSeconds : Balance.Default.Wounds.SelfAidSeconds, isLight ? Stance.Kneeling : Stance.Prone)
{
    public override Gesture Gesture => Gesture.Bandaging;

    protected override void Finish(Soldier soldier) => soldier.Condition.Bandage();
}

internal sealed class ReloadAction(float seconds) : TimedAction(ActionKind.Reload, "Lädt nach", seconds, Stance.Kneeling)
{
    public override Gesture Gesture => Gesture.Reloading;

    protected override void Finish(Soldier soldier) => soldier.Weapon.Reload();
}

/// <summary>Watches: the most dangerous known contact, or else his sector of the squad's all-round security.</summary>
internal sealed class GuardAction(World world, ActionKind kind, string reason) : SoldierAction(kind, reason)
{
    private const float ViewDistance = 60;
    private const float SecondsUntilKneeling = 3;
    private const float SteadyGaze = 2;
    private const float SteadyAngle = 0.4f;

    private int _ticks;

    /// <summary>A man on watch shows nothing, a man who rests does.</summary>
    public override Gesture Gesture => Kind == ActionKind.Rest ? Gesture.Resting : Gesture.None;

    internal override ActionStatus Step(Soldier soldier)
    {
        if (soldier.Condition.Wound == Wound.Severe || soldier.Condition.Pressure >= Pressure.Pinned)
        {
            soldier.Stance = Stance.Prone;
            soldier.RaisedTo = null;
            // Right behind sandbags or a wall he squats against them: that is as safe, and he is up again at once.
            if (soldier.Condition.Wound != Wound.Severe && world.IsBreastwork(soldier.Position, Formations.Direction(soldier.Facing))) soldier.Crouch();
            return ActionStatus.Running;
        }

        // Every second is enough to look for the lowest stance that still sees something.
        if (_ticks++ % Simulation.TicksPerSecond != 0) return ActionStatus.Running;
        var contact = Watched(soldier);
        if (contact is not null) soldier.WantedFacing = Formations.Facing(contact.Position - soldier.Position);
        else if (_ticks < SecondsUntilKneeling * Simulation.TicksPerSecond) return ActionStatus.Running;
        // With nothing known of the enemy, a squad at a halt watches all round.
        else if (soldier.OrderedPlace is null && !soldier.Squad.IsInCombat) soldier.WantedFacing = WatchFacing(soldier);

        var isThreatened = contact is not null;
        soldier.Stance = isThreatened || soldier.Weapon.Type == WeaponType.MachineGun ? Stance.Prone : Stance.Kneeling;
        soldier.RaisedTo = null;
        var direction = Formations.Direction(soldier.WantedFacing);
        // Between walls nobody lies down to keep watch: squatting below the sill is as safe. The same
        // goes right behind sandbags or a low wall, where a man lying flat could not fire over them.
        if (world.Map.HouseAt(soldier.Position) is not null || (soldier.Stance == Stance.Prone && world.IsBreastwork(soldier.Position, direction))) soldier.Crouch();
        var away = contact is null ? ViewDistance : MathF.Min(ViewDistance, Vector2.Distance(contact.Position, soldier.Position));
        var spot = soldier.Position + direction * away;
        var target = new Vector3(spot.X, world.Map.HeightAt(spot) + (contact?.Lift ?? 0) + 1, spot.Y);
        // In a room under fire the men at the windows keep watch. The others stay below the sill
        // and come up to fire: whoever looks out from behind a window is hit through it.
        if (isThreatened && soldier.Lift == 0 && world.Map.IsIndoors((int)soldier.Position.X, (int)soldier.Position.Y)
            && soldier.Squad.IsUnderFire(StayDownSeconds)) return ActionStatus.Running;
        foreach (var height in Balance.Default.Postures.EyeHeights)
        {
            if (height < soldier.EyeHeight) continue;
            if (Trace.Visibility(world.Map, soldier.Above(height), target) < 0.3f) continue;
            soldier.RaiseTo(height);
            break;
        }
        return ActionStatus.Running;
    }

    private const float AcrossTheEdgeDegrees = 45;

    /// <summary>So long after the last shots at the squad a man in a room keeps his head below the sill.</summary>
    private const float StayDownSeconds = 10;

    /// <summary>
    /// Where he watches at a halt. Behind sandbags, a wall or the rim of a trench he looks over the
    /// edge and not along it or away from it: that is what the position is for.
    /// </summary>
    private float WatchFacing(Soldier soldier)
    {
        var facing = Security.FacingOf(soldier);
        var front = soldier.OrderedFacing;
        if (world.EdgeAt(soldier.Position, Formations.Direction(front)) is null || world.EdgeAt(soldier.Position, Formations.Direction(facing)) is not null) return facing;
        var most = float.DegreesToRadians(AcrossTheEdgeDegrees);
        var turn = MathF.IEEERemainder(facing - front, MathF.Tau);
        // The man who would watch the rear looks to the front like the others.
        return MathF.Abs(turn) > MathF.PI / 2 ? front : front + Math.Clamp(turn, -most, most);
    }

    /// <summary>
    /// The contact to keep an eye on. Whoever he looks at already counts double, so that his
    /// gaze does not jump between enemies who matter about the same.
    /// </summary>
    private static Contact? Watched(Soldier soldier)
    {
        Contact? best = null;
        var most = 0f;
        foreach (var contact in soldier.Knowledge.All)
        {
            var turn = MathF.IEEERemainder(Formations.Facing(contact.Position - soldier.Position) - soldier.WantedFacing, MathF.Tau);
            var urgency = Mind.Urgency(contact, soldier.Position) * (MathF.Abs(turn) <= SteadyAngle ? SteadyGaze : 1);
            if (best is not null && urgency <= most) continue;
            (best, most) = (contact, urgency);
        }
        return best;
    }
}
