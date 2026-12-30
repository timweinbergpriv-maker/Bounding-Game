using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// Shoots at one contact: rises just far enough, fires and ducks again. Aimed at an enemy in
/// view, or spread over the place where one is suspected to keep him down.
/// </summary>
internal sealed class FireAction(World world, Contact target, float eyeHeight, ActionKind kind, string reason)
    : SoldierAction(kind, reason)
{
    private const float AimSeconds = 0.7f;
    private const float DuckSeconds = 0.4f;
    private const float WidestSpread = 3;
    private const float DuckWhileSeconds = 5;
    private const float LongestAimSeconds = 2.5f;

    private int _nextBurst = -1;
    private int _roundsLeft;
    private int _started;
    private bool _hasFired;

    internal override bool IsInterruptible => _roundsLeft == 0;

    /// <summary>The enemy fired at, or -1 for a place.</summary>
    internal int TargetId => target.EnemyId;

    /// <summary>True from turning towards the enemy until the first burst is out, for a few seconds at most.</summary>
    internal bool IsTakingAim => !_hasFired && target.EnemyId >= 0 && world.Tick - _started < World.Ticks(LongestAimSeconds);

    /// <summary>True when this action is aimed at the given contact.</summary>
    internal bool IsAt(Contact other) => target.EnemyId == other.EnemyId;

    /// <summary>The enemy has moved or ducked: from now on he fires from this eye height.</summary>
    internal void FireFrom(float height) => eyeHeight = height;

    internal override void Start(Soldier soldier)
    {
        // Changing the target does not make anyone shoot faster.
        _started = world.Tick;
        var isAtHand = IsAtHand(soldier, target);
        var aim = isAtHand ? Balance.Default.MovingFire.SnapSeconds : AimSeconds;
        _nextBurst = Math.Max(world.Tick + World.Ticks(aim), soldier.LastShotTick + Pause(soldier, isAtHand));
    }

    /// <summary>True for an enemy so close that there is no time to aim and none needed.</summary>
    internal static bool IsAtHand(Soldier soldier, Contact contact) =>
        contact.EnemyId >= 0 && Vector2.Distance(contact.Position, soldier.Position) <= Balance.Default.Decisions.CloseFightRange;

    /// <summary>Ticks between two bursts. At a few steps shot follows shot.</summary>
    internal static int Pause(Soldier soldier, bool isAtHand) =>
        World.Ticks(soldier.Weapon.Values.SecondsBetweenBursts * (0.85f + 0.3f * soldier.Random.Next())
            * (isAtHand ? Balance.Default.Decisions.CloseFightPause : 1));

    /// <summary>In a room on either storey, back from the window: below the sill nothing reaches him, so he goes down between bursts like a man at it.</summary>
    private bool IsInRoom(Soldier soldier)
    {
        int x = (int)soldier.Position.X, z = (int)soldier.Position.Y;
        if (soldier.Storey == 0) return soldier.Lift == 0 && world.Map.IsIndoors(x, z);
        return soldier.Climbed is null && world.Map.HouseAt(x, z)?.UpstairsAt(x, z) == Terrain.Floor;
    }

    internal override ActionStatus Step(Soldier soldier)
    {
        // A place without an enemy number was named by the player and needs no knowledge.
        var contact = target.EnemyId < 0 ? target : soldier.Knowledge.About(target.EnemyId);
        if (contact is null || soldier.Weapon.Rounds == 0) return ActionStatus.Done;
        if (Kind == ActionKind.AimedFire && !contact.IsVisible) return ActionStatus.Done;

        var offset = contact.Position - soldier.Position;
        soldier.WantedFacing = Formations.Facing(offset);
        var untilBurst = _nextBurst - world.Tick;
        var isUp = untilBurst <= World.Ticks(AimSeconds) || world.Tick - soldier.LastShotTick < World.Ticks(DuckSeconds)
            // Calm, he stays up. Only in a prepared position does he go down between bursts as
            // soon as fire comes back.
            || (soldier.Condition.Pressure == Pressure.Calm && !(soldier.Squad.IsUnderFire(DuckWhileSeconds)
                && (IsInRoom(soldier) || (world.IsPosition(soldier.Position, offset)
                    && world.Cover.Protection(world.Map.CellOf(soldier.Position), offset, Stance.Prone) >= 60))));
        if (isUp) soldier.RaiseTo(eyeHeight);
        else soldier.LowerTo(eyeHeight, world.Map.HouseAt(soldier.Position) is not null || world.IsBreastwork(soldier.Position, offset));
        if (untilBurst > 0) return ActionStatus.Running;

        var turn = MathF.Abs(MathF.IEEERemainder(soldier.WantedFacing - soldier.Facing, MathF.Tau));
        if (turn > 0.15f) return ActionStatus.Running;
        if (_roundsLeft == 0)
        {
            if (!world.Combat.IsLineFree(soldier, contact.Position, contact.Lift)) return ActionStatus.Failed;
            _roundsLeft = Math.Min(soldier.Weapon.Values.RoundsPerBurst, soldier.Weapon.Rounds);
        }
        else if (world.Tick - soldier.LastShotTick < World.Ticks(soldier.Weapon.Values.SecondsPerRound))
        {
            return ActionStatus.Running;
        }

        Shoot(soldier, contact);
        if (--_roundsLeft == 0) _nextBurst = world.Tick + Pause(soldier, IsAtHand(soldier, contact));
        return ActionStatus.Running;
    }

    /// <summary>Where to aim at an enemy in view: his middle, or what shows of him above cover.</summary>
    internal static Vector3 AimPoint(World world, Soldier soldier, Contact contact)
    {
        var middle = OnGround(world, contact.Position, contact.Lift + contact.Height / 2);
        return Trace.Reach(world.Map, soldier.Eyes, middle, () => true) < 0.97f
            ? OnGround(world, contact.Position, contact.Lift + contact.Height - 0.12f)
            : middle;
    }

    private static Vector3 OnGround(World world, Vector2 place, float height) =>
        new(place.X, world.Map.HeightAt(place) + height, place.Y);

    private void Shoot(Soldier soldier, Contact contact)
    {
        _hasFired = true;
        if (Kind != ActionKind.SuppressiveFire)
        {
            world.Combat.Fire(soldier, AimPoint(world, soldier, contact), 1);
            return;
        }
        var spread = MathF.Min(contact.Uncertainty, WidestSpread);
        var place = contact.Position + Formations.Direction(soldier.Random.Next() * MathF.Tau) * spread * soldier.Random.Next();
        world.Combat.Fire(soldier, OnGround(world, place, contact.Lift + 0.6f), 1.3f);
    }
}
