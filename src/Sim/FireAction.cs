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

    private int _nextBurst = -1;
    private int _roundsLeft;

    internal override bool IsInterruptible => _roundsLeft == 0;

    /// <summary>The enemy fired at, or -1 for a place.</summary>
    internal int TargetId => target.EnemyId;

    /// <summary>True when this action can be kept for the given target.</summary>
    internal bool Matches(Contact other, float height) => target.EnemyId == other.EnemyId && eyeHeight == height;

    internal override void Start(Soldier soldier)
    {
        var values = soldier.Weapon.Values;
        // Changing the target does not make anyone shoot faster.
        var pause = World.Ticks(values.SecondsBetweenBursts * (0.85f + 0.3f * soldier.Random.Next()));
        _nextBurst = Math.Max(world.Tick + World.Ticks(AimSeconds), soldier.LastShotTick + pause);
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
            // Calm, he stays up. Only behind something that hides him does he go down between
            // bursts as soon as fire comes back.
            || (soldier.Condition.Pressure == Pressure.Calm && !(soldier.Squad.IsUnderFire(DuckWhileSeconds)
                && world.Cover.Protection(world.Map.CellOf(soldier.Position), offset, Stance.Prone) >= 60));
        if (isUp) soldier.RaiseTo(eyeHeight);
        else soldier.LowerTo(eyeHeight);
        if (untilBurst > 0) return ActionStatus.Running;

        var turn = MathF.Abs(MathF.IEEERemainder(soldier.WantedFacing - soldier.Facing, MathF.Tau));
        if (turn > 0.15f) return ActionStatus.Running;
        if (_roundsLeft == 0)
        {
            if (!world.Combat.IsLineFree(soldier, contact.Position)) return ActionStatus.Failed;
            _roundsLeft = Math.Min(soldier.Weapon.Values.RoundsPerBurst, soldier.Weapon.Rounds);
        }
        else if (world.Tick - soldier.LastShotTick < World.Ticks(soldier.Weapon.Values.SecondsPerRound))
        {
            return ActionStatus.Running;
        }

        Shoot(soldier, contact);
        if (--_roundsLeft == 0)
            _nextBurst = world.Tick + World.Ticks(soldier.Weapon.Values.SecondsBetweenBursts * (0.85f + 0.3f * soldier.Random.Next()));
        return ActionStatus.Running;
    }

    private void Shoot(Soldier soldier, Contact contact)
    {
        var place = contact.Position;
        var height = contact.Height / 2;
        if (Kind == ActionKind.SuppressiveFire)
        {
            var spread = MathF.Min(contact.Uncertainty, WidestSpread);
            place += Formations.Direction(soldier.Random.Next() * MathF.Tau) * spread * soldier.Random.Next();
            height = 0.6f;
        }
        // Behind something, only the upper part of the enemy is worth aiming at.
        else if (Trace.Reach(world.Map, soldier.Eyes, OnGround(place, height), () => true) < 0.97f)
        {
            height = contact.Height - 0.12f;
        }
        world.Combat.Fire(soldier, OnGround(place, height), Kind == ActionKind.SuppressiveFire ? 1.3f : 1);
    }

    private Vector3 OnGround(Vector2 place, float height) => new(place.X, world.Map.HeightAt(place) + height, place.Y);
}
