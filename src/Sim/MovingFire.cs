using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// Lets a man fight on his way instead of only where he arrives. From a walk he stops for a
/// moment, aims and shoots. From a run he does so less often, and not at all within a bound to
/// the next cover. An enemy who is close gets quick shots without stopping.
/// </summary>
internal sealed class MovingFire(World world)
{
    private const float WidestTurn = 0.15f;

    private static readonly MovingFireValues Rules = Balance.Default.MovingFire;

    private Contact? _target;
    private float _height;
    private float _dispersion;
    private float _pauseSeconds;
    private bool _isHalt;
    private int _shootAt;
    private int _roundsLeft;
    private int _readyAt;
    private int _reloadedAt = -1;

    /// <summary>True from the moment he picks an enemy until the last round of the burst is out.</summary>
    public bool IsFiring => _target is not null;

    /// <summary>
    /// An enemy in sight he could shoot at. Whether he does, and how, depends on how fast he
    /// moves, which way, and how close the enemy is.
    /// </summary>
    public void Engage(Soldier soldier, Contact contact, Vector2 ahead, bool isRunning, bool isBound)
    {
        if (_target is not null || world.Tick < _readyAt) return;
        var isAtHand = FireAction.IsAtHand(soldier, contact);
        var pause = FireAction.Pause(soldier, isAtHand) * Simulation.TickSeconds;
        if (world.Tick - soldier.LastShotTick < World.Ticks(pause * 0.85f)) return;

        var postures = Balance.Default.Postures;
        var offset = contact.Position - soldier.Position;
        var distance = offset.Length();
        var isClose = distance <= Rules.CloseRange;
        var isAhead = Vector2.Dot(offset, ahead) > -0.2f * distance;
        var standing = postures.StanceEyeHeights[Stance.Standing];
        float seconds;

        if (isClose && isAhead && world.Combat.FiringHeight(soldier, contact.Position, contact.Lift + contact.Height - 0.12f, standing) is not null)
        {
            // Too close to stop: he shoots as he goes, from the shoulder and hardly aimed.
            _isHalt = false;
            _height = standing;
            _dispersion = Rules.MoveDispersion;
            seconds = Rules.SnapSeconds;
        }
        else
        {
            // Within a bound the others keep the enemy down. He runs for the next cover.
            if (isBound) return;
            var kneeling = postures.StanceEyeHeights[Stance.Kneeling];
            if (world.Combat.FiringHeight(soldier, contact.Position, contact.Lift + contact.Height - 0.12f, kneeling) is not { } height) return;
            _isHalt = true;
            _height = height;
            // Out of breath, the rifle does not come to rest as quickly.
            _dispersion = isRunning ? Rules.RunHaltDispersion : 1;
            seconds = isClose ? Rules.SnapSeconds : isRunning ? Rules.RunHaltSeconds : Rules.HaltSeconds;
            if (isRunning && !isClose) pause = MathF.Max(pause, Rules.RunHaltEverySeconds * (0.8f + 0.4f * soldier.Random.Next()));
        }

        _target = contact;
        _roundsLeft = 0;
        _pauseSeconds = pause;
        _shootAt = world.Tick + World.Ticks(seconds * (0.8f + 0.4f * soldier.Random.Next()));
    }

    /// <summary>
    /// Runs once per tick of the move. Null: he goes on as he would anyway. Otherwise the speed
    /// he may keep while he shoots, which is zero for a halt.
    /// </summary>
    public float? Step(Soldier soldier)
    {
        Reload(soldier);
        if (_target is null) return null;

        var contact = soldier.Knowledge.About(_target.EnemyId);
        var condition = soldier.Condition;
        if (contact is not { IsVisible: true } || soldier.Weapon.Rounds == 0
            || condition.Pressure >= Pressure.Pinned || condition.Wound == Wound.Severe)
        {
            return Finish(soldier, 0);
        }

        soldier.WantedFacing = Formations.Facing(contact.Position - soldier.Position);
        soldier.RaiseTo(_height);
        float? pace = _isHalt ? 0 : Rules.CloseSpeed;
        if (world.Tick < _shootAt) return pace;
        var turn = MathF.Abs(MathF.IEEERemainder(soldier.WantedFacing - soldier.Facing, MathF.Tau));
        if (turn > WidestTurn) return pace;

        var weapon = soldier.Weapon;
        if (_roundsLeft == 0)
        {
            if (!world.Combat.IsLineFree(soldier, contact.Position, contact.Lift)) return Finish(soldier, 1);
            _roundsLeft = Math.Min(weapon.Values.RoundsPerBurst, weapon.Rounds);
        }
        else if (world.Tick - soldier.LastShotTick < World.Ticks(weapon.Values.SecondsPerRound))
        {
            return pace;
        }

        world.Combat.Fire(soldier, FireAction.AimPoint(world, soldier, contact), _dispersion);
        if (--_roundsLeft > 0) return pace;
        Finish(soldier, _pauseSeconds);
        return pace;
    }

    /// <summary>Gives the body back to the move, whatever state the shooting was in.</summary>
    public void Stop(Soldier soldier)
    {
        if (_target is not null) Finish(soldier, 0);
    }

    private float? Finish(Soldier soldier, float pauseSeconds)
    {
        _target = null;
        _readyAt = world.Tick + World.Ticks(pauseSeconds);
        soldier.RaisedTo = null;
        return null;
    }

    /// <summary>An empty magazine is changed on the way, which takes longer than at rest.</summary>
    private void Reload(Soldier soldier)
    {
        var weapon = soldier.Weapon;
        if (weapon.Rounds > 0 || weapon.SpareMagazines == 0)
        {
            _reloadedAt = -1;
            return;
        }
        if (_reloadedAt < 0) _reloadedAt = world.Tick + World.Ticks(weapon.Values.ReloadSeconds * Rules.ReloadFactor);
        if (world.Tick < _reloadedAt) return;
        weapon.Reload();
        _reloadedAt = -1;
    }
}
