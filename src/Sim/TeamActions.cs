using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// Something the leader, or the player through him, wants done by one man. The man takes it up
/// when he can and is rid of it when its action has come to an end.
/// </summary>
/// <remarks>Every kind of duty is a class with its own fields and not a function, because a duty is part of a saved match.</remarks>
internal abstract class Duty(ActionKind kind, bool isDirect = false)
{
    public ActionKind Kind { get; } = kind;

    /// <summary>True for an order of the player, which counts for more than one of the leader.</summary>
    public bool IsDirect { get; set; } = isDirect;

    /// <summary>What it is for, to show the player, and where. Null for what is not worth showing.</summary>
    public virtual (Deed Deed, Vector2 Place)? Purpose => null;

    /// <summary>The wounded man it is for, or null.</summary>
    public virtual Soldier? Patient => null;

    /// <summary>The action that fulfils the duty, while it runs.</summary>
    public SoldierAction? Action { get; set; }

    public SoldierAction Begin() => Action = Create();

    protected abstract SoldierAction Create();
}

internal enum RescueKind : byte
{
    /// <summary>Drags him to safety and puts on a bandage.</summary>
    Bandage,

    /// <summary>What only medics can do: treats a severe wound where he lies.</summary>
    Treat,

    /// <summary>Drags him all the way to the aid station.</summary>
    Haul,
}

internal sealed class RescueDuty(World world, Soldier victim, Vector2 safePlace, RescueKind kind, bool isDirect) : Duty(ActionKind.Rescue, isDirect)
{
    public override (Deed Deed, Vector2 Place)? Purpose => (Deed.Recover, victim.Position);
    public override Soldier? Patient => victim;

    protected override SoldierAction Create() => new RescueAction(world, victim, safePlace, kind);
}

internal sealed class ThrowSmokeDuty(World world, Vector2 target, bool isDirect) : Duty(ActionKind.ThrowSmoke, isDirect)
{
    public override (Deed Deed, Vector2 Place)? Purpose => (Deed.Smoke, target);

    protected override SoldierAction Create() => new ThrowSmokeAction(world, target);
}

internal sealed class TakeWeaponDuty(World world, Soldier owner) : Duty(ActionKind.TakeWeapon)
{
    protected override SoldierAction Create() => new TakeWeaponAction(world, owner);
}

/// <summary>Direct when the player orders it. A leader has it done to cover another squad.</summary>
internal sealed class SuppressDuty(World world, Soldier shooter, Vector2 target, bool isDirect = true) : Duty(ActionKind.SuppressiveFire, isDirect)
{
    public override (Deed Deed, Vector2 Place)? Purpose => (Deed.Suppress, target);

    protected override SoldierAction Create() => new SuppressPlaceAction(world, shooter, target);
}

/// <summary>Walking to somewhere as one part of a longer action.</summary>
internal sealed class Walk(World world, Soldier soldier, Vector2 goal, int storey = 0)
{
    private readonly List<Vector2>? _path = world.Navigation.FindWay(soldier, goal, storey);
    private int _step;

    public bool IsImpossible => _path is null;

    /// <summary>Moves on and returns true on arrival.</summary>
    public bool Step(float speed)
    {
        soldier.WantedVelocity = Vector2.Zero;
        if (_path is null) return false;
        while (soldier.Climbed is null && _step < _path.Count && Vector2.Distance(soldier.Position, _path[_step]) < Within()) _step++;
        if (_step == _path.Count) return true;
        var ahead = world.Navigation.OnStairs(soldier, _path[_step]) ?? Vector2.Normalize(_path[_step] - soldier.Position);
        soldier.WantedVelocity = ahead * speed * world.Navigation.SpeedUnder(soldier);
        soldier.WantedFacing = Formations.Facing(ahead);
        return false;

        float Within() => _step + 1 < _path.Count && world.Navigation.IsStairs(_path[_step], _path[_step + 1]) ? 0.15f : 0.4f;
    }
}

internal sealed class ThrowSmokeAction(World world, Vector2 target) : SoldierAction(ActionKind.ThrowSmoke, "Wirft eine Rauchgranate")
{
    private const float ThrowSeconds = 1.5f;

    private int _ticksLeft = World.Ticks(ThrowSeconds);

    public override Gesture Gesture => Gesture.ThrowingSmoke;

    internal override bool IsInterruptible => false;

    internal override ActionStatus Step(Soldier soldier)
    {
        soldier.WantedFacing = Formations.Facing(target - soldier.Position);
        if (soldier.Stance == Stance.Standing) soldier.Stance = Stance.Kneeling;
        if (--_ticksLeft > 0) return ActionStatus.Running;
        soldier.SmokeGrenades--;
        world.Say(soldier, "Rauch!");
        world.Smoke.Add(target);
        return ActionStatus.Done;
    }
}

/// <summary>Goes to a wounded man, drags him to where he can be looked after, and does that.</summary>
internal sealed class RescueAction(World world, Soldier victim, Vector2 safePlace, RescueKind kind)
    : SoldierAction(ActionKind.Rescue, kind == RescueKind.Haul ? "Zieht einen Verwundeten zum Sanitätszelt"
        : victim.Condition.IsConscious ? "Versorgt einen Verwundeten" : "Birgt einen Verwundeten")
{
    private static readonly WoundValues Rules = Balance.Default.Wounds;

    private const float CrawlShare = 0.6f;

    private Walk? _approach;
    private Walk? _retreat;
    private int _treatedTicks;

    /// <summary>On the way to the man nothing tells him from any other runner.</summary>
    public override Gesture Gesture => _retreat is null ? Gesture.None : _treatedTicks > 0 ? Gesture.Treating : Gesture.Dragging;

    internal override void Start(Soldier soldier) => victim.Rescuer = soldier;

    internal override void End(Soldier soldier)
    {
        base.End(soldier);
        if (victim.Rescuer == soldier) victim.Rescuer = null;
        if (kind != RescueKind.Haul) return;
        victim.IsCarried = false;
        victim.LeaveStairs();
    }

    /// <summary>
    /// How he holds himself while he pulls the man or works on him: flat when the fire is on him, otherwise on his
    /// knees. In a house and on its roof he squats lower than that, so that nothing of him shows over the sills or the parapet.
    /// </summary>
    private static void Stoop(Soldier soldier, bool isFlat)
    {
        if (!isFlat && soldier.IsBelowSills) soldier.Crouch();
        else (soldier.Stance, soldier.RaisedTo) = (isFlat ? Stance.Prone : Stance.Kneeling, null);
    }

    internal override ActionStatus Step(Soldier soldier)
    {
        if (!victim.Condition.IsAlive) return ActionStatus.Failed;
        _approach ??= new Walk(world, soldier, victim.Position, victim.Storey);
        if (_approach.IsImpossible) return ActionStatus.Failed;
        if (_retreat is null)
        {
            // Up and running while he can, crawling on when the fire forces him down.
            var isDown = soldier.Condition.Pressure >= Pressure.Pinned;
            // In a house and on its roof he stays below the sills and the parapet on his way to the man.
            var isStooped = !isDown && soldier.IsBelowSills;
            if (isStooped) soldier.Crouch();
            else (soldier.Stance, soldier.RaisedTo) = (isDown ? Stance.Prone : Stance.Standing, null);
            var pace = isDown ? Balance.Default.Movement.CrawlSpeed : isStooped ? Balance.Default.Movement.StoopedSpeed : Balance.Default.Movement.Speeds[Approach.Fast];
            if (!_approach.Step(pace) && !soldier.IsBeside(victim, 1)) return ActionStatus.Running;
            if (kind == RescueKind.Haul) victim.TakeAway();
            // Whoever is still conscious is looked after right where he is.
            if (kind != RescueKind.Haul && victim.Condition.IsConscious) safePlace = victim.Position;
            _retreat = new Walk(world, soldier, safePlace, kind == RescueKind.Haul ? 0 : victim.Storey);
        }

        if ((Vector2.Distance(soldier.Position, safePlace) > 1 || (kind == RescueKind.Haul && soldier.Lift > 0)) && !_retreat.IsImpossible && _treatedTicks == 0)
        {
            // Pinned down he stays flat and pulls the man along, which is slow.
            var isPinned = soldier.Condition.Pressure >= Pressure.Pinned;
            Stoop(soldier, isPinned);
            if (!_retreat.Step((kind == RescueKind.Haul ? Balance.Default.Medical.HaulSpeed : Rules.DragSpeed) * (isPinned ? CrawlShare : 1)))
            {
                // The victim is pulled along behind the rescuer.
                var offset = victim.Position - soldier.Position;
                var pulled = soldier.Position + Vector2.Normalize(offset + new Vector2(0.001f, 0)) * 0.8f;
                if (soldier.Climbed is not null || soldier.Storey > 0 || victim.Climbed is not null || victim.Storey > 0) victim.Follow(soldier, offset.Length() > 0.8f ? pulled : victim.Position);
                else if (offset.Length() > 0.8f && world.Map.IsPassable(pulled)) victim.Position = pulled;
                return ActionStatus.Running;
            }
        }

        soldier.WantedVelocity = Vector2.Zero;
        Stoop(soldier, soldier.Condition.Pressure > Pressure.Calm);
        // The last metre: the wounded man has to end up in the safe place, not his helper.
        var rest = safePlace - victim.Position;
        if (_treatedTicks == 0 && rest.Length() > 0.3f && !_retreat.IsImpossible)
        {
            // Around the corner of a house and not through it: inside a wall nobody would reach him any more.
            var step = rest / rest.Length() * MathF.Min(rest.Length(), Rules.DragSpeed * Simulation.TickSeconds);
            var pulled = world.Navigation.Slide(victim, step);
            var hasMoved = Vector2.Distance(victim.Position, pulled) > step.Length() / 4;
            victim.Position = pulled;
            if (hasMoved) return ActionStatus.Running;
        }
        soldier.WantedFacing = Formations.Facing(victim.Position - soldier.Position + new Vector2(0.001f, 0));
        if (kind == RescueKind.Haul) return ActionStatus.Done;
        var isMedic = soldier.Squad.Type == SquadType.Medic;
        var isLight = victim.Condition.Wound == Wound.Light;
        var seconds = kind == RescueKind.Treat ? Rules.MedicTreatSeconds : isMedic ? Rules.MedicAidSeconds : isLight ? Rules.LightAidSeconds : Rules.ComradeAidSeconds;
        if (++_treatedTicks < World.Ticks(seconds)) return ActionStatus.Running;
        if (kind == RescueKind.Treat) victim.Treat();
        else victim.Condition.Bandage();
        if (!isLight) world.Report(soldier.Squad, "Verwundeter geborgen.");
        return ActionStatus.Done;
    }
}

/// <summary>Takes the machine gun from a man who can no longer use it.</summary>
internal sealed class TakeWeaponAction(World world, Soldier owner) : SoldierAction(ActionKind.TakeWeapon, "Übernimmt das MG")
{
    private const float HandlingSeconds = 3;

    private Walk? _walk;
    private int _ticksLeft = World.Ticks(HandlingSeconds);

    /// <summary>Only once he has reached the gun.</summary>
    public override Gesture Gesture => _ticksLeft < World.Ticks(HandlingSeconds) ? Gesture.PickingUp : Gesture.None;

    internal override ActionStatus Step(Soldier soldier)
    {
        if (owner.Weapon.Type != WeaponType.MachineGun) return ActionStatus.Failed;
        _walk ??= new Walk(world, soldier, owner.Position, owner.Storey);
        if (_walk.IsImpossible) return ActionStatus.Failed;
        var isPinned = soldier.Condition.Pressure >= Pressure.Pinned;
        soldier.Stance = isPinned ? Stance.Prone : Stance.Kneeling;
        if (!soldier.IsBeside(owner, 1)
            && !_walk.Step(isPinned ? Balance.Default.Movement.CrawlSpeed : 2)) return ActionStatus.Running;
        soldier.WantedVelocity = Vector2.Zero;
        if (--_ticksLeft > 0) return ActionStatus.Running;
        (soldier.Weapon, owner.Weapon) = (owner.Weapon, soldier.Weapon);
        world.Say(soldier, "Habe das MG!");
        return ActionStatus.Done;
    }
}

/// <summary>Fires at a place named by the player for a while.</summary>
internal sealed class SuppressPlaceAction(World world, Soldier shooter, Vector2 target)
    : SoldierAction(ActionKind.SuppressiveFire, "Schießt auf die befohlene Stelle")
{
    private const float Seconds = 20;
    private const float Spread = 3;

    private readonly int _until = world.Tick + World.Ticks(Seconds);
    private FireAction? _fire = Create(world, shooter, target);
    private int _reloadTicks;

    internal override void Start(Soldier soldier) => _fire?.Start(soldier);

    internal override ActionStatus Step(Soldier soldier)
    {
        if (_fire is null || world.Tick >= _until) return ActionStatus.Done;
        var weapon = soldier.Weapon;
        if (weapon.Rounds > 0) return _fire.Step(soldier) == ActionStatus.Failed ? ActionStatus.Failed : ActionStatus.Running;
        if (weapon.NextMagazine == 0) return ActionStatus.Failed;

        // Changing the magazine is part of the task.
        soldier.LowerTo(soldier.EyeHeight);
        if (++_reloadTicks < World.Ticks(weapon.Values.ReloadSeconds)) return ActionStatus.Running;
        _reloadTicks = 0;
        weapon.Reload();
        _fire = Create(world, soldier, target);
        _fire?.Start(soldier);
        return ActionStatus.Running;
    }

    /// <summary>Into a house with two floors every second man fires at the upper one, as far as he gets there. Whoever gets nowhere else takes it as well.</summary>
    private static float LiftFor(World world, Soldier shooter, Vector2 target)
    {
        if (world.Map.HouseAt(target) is not { Stairs: not null }) return 0;
        var canReachUpper = world.Combat.FiringHeight(shooter, target, Building.StoreyHeight + 1) is not null;
        return canReachUpper && (shooter.Id % 2 == 1 || world.Combat.FiringHeight(shooter, target, 1) is null) ? Building.StoreyHeight : 0;
    }

    private static FireAction? Create(World world, Soldier shooter, Vector2 target)
    {
        var place = new Contact { EnemyId = -1, Kind = ContactKind.Unknown, Position = target, Uncertainty = Spread, Tick = world.Tick, Lift = LiftFor(world, shooter, target) };
        return world.Combat.FiringHeight(shooter, target, place.Lift + 1) is { } height
            ? new FireAction(world, place, height, ActionKind.SuppressiveFire, "")
            : null;
    }
}
