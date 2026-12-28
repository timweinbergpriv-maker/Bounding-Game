using System.Numerics;

namespace Bounding.Sim;

/// <summary>Rockets from the shoulder: where they can be fired at, their flight and what they hit.</summary>
internal sealed class Rockets(World world)
{
    /// <summary>A hit this close to the place he aims at still does what it should.</summary>
    private const float GoodEnough = 3;

    /// <summary>Metres that the warhead goes through a wall before it goes off.</summary>
    private const float BehindWall = 0.7f;

    private static readonly LauncherValues Rules = Balance.Default.Launcher;

    private readonly List<Rocket> _live = [];

    private sealed record Rocket(Vector2 Place, int HitTick, int Player);

    /// <summary>True for a place that is neither too close nor too far away.</summary>
    public static bool IsInRange(Soldier gunner, Vector2 target) =>
        Vector2.Distance(gunner.Position, target) is var distance && distance >= Rules.ShortestRange && distance <= Rules.Range;

    /// <summary>
    /// The lowest eye height from which a rocket gets to the place or to the wall right in front
    /// of it, or null. Nobody fires one lying down: the jet at the back would burn his legs.
    /// </summary>
    public float? FiringHeight(Soldier gunner, Vector2 target)
    {
        if (gunner.Condition.Wound == Wound.Severe || !IsInRange(gunner, target) || !world.Combat.IsLineFree(gunner, target)) return null;
        var aim = Aim(target);
        foreach (var height in Balance.Default.Postures.EyeHeights)
        {
            if (height < Balance.Default.Postures.StanceEyeHeights[Stance.Kneeling]) continue;
            var from = gunner.Above(height);
            var hit = Vector3.Lerp(from, aim, Trace.Reach(world.Map, from, aim, () => false));
            if (Vector3.Distance(hit, aim) <= GoodEnough) return height;
        }
        return null;
    }

    /// <summary>Fires. The rocket flies straight until it hits something, or on and away when it hits nothing.</summary>
    public void Launch(Soldier gunner, Vector2 target)
    {
        gunner.Gear!.Left--;
        gunner.Gear.ReadyFrom = world.Tick + World.Ticks(Rules.ReloadSeconds);
        gunner.LastShotTick = world.Tick;
        var from = gunner.Eyes;
        var aim = Aim(target);
        var spread = Rules.Dispersion / 1000 * Vector3.Distance(from, aim) * gunner.Condition.Dispersion;
        var way = Vector3.Normalize(aim - from);
        var side = Vector3.Normalize(new Vector3(-way.Z, 0, way.X));
        aim += side * (spread * Combat.Normal(gunner.Random)) + Vector3.UnitY * (spread * Combat.Normal(gunner.Random));

        way = Vector3.Normalize(aim - from);
        var end = from + way * Rules.Range * 1.5f;
        var reach = Trace.Reach(world.Map, from, end, () => false);
        var hit = Vector3.Lerp(from, end, reach);
        var seconds = Vector3.Distance(from, hit) / Rules.Speed;
        world.Events.Add(new RocketEvent(gunner.Id, from, hit, seconds));
        world.Perception.HearShot(gunner);
        if (reach < 1) _live.Add(new Rocket(PlaceOfBurst(hit, way), world.Tick + World.Ticks(seconds), gunner.Squad.Player));
    }

    public void Update()
    {
        for (var i = _live.Count - 1; i >= 0; i--)
        {
            var rocket = _live[i];
            if (world.Tick < rocket.HitTick) continue;
            _live.RemoveAt(i);
            world.Grenades.Burst(rocket.Place, Explosive.Rocket, rocket.Player);
        }
    }

    private Vector3 Aim(Vector2 target) => new(target.X, world.Map.HeightAt(target) + Rules.AimHeight, target.Y);

    /// <summary>
    /// The warhead goes through the outer wall of a house and off in the room behind it. Whatever
    /// else it hits, also a wall inside after it came in through a window, it goes off in front of.
    /// </summary>
    private Vector2 PlaceOfBurst(Vector3 hit, Vector3 way)
    {
        var (place, ahead) = (new Vector2(hit.X, hit.Z), Vector2.Normalize(new Vector2(way.X, way.Z)));
        var behind = place + ahead * (1 + BehindWall);
        var corner = new Vector2(world.Map.Width - 0.01f, world.Map.Depth - 0.01f);
        var before = place - ahead * 0.3f;
        return Vector2.Clamp(IsRoom(behind) && !IsRoom(before) ? behind : before, Vector2.Zero, corner);

        bool IsRoom(Vector2 at) => world.Map.IsRoom((int)MathF.Floor(at.X), (int)MathF.Floor(at.Y));
    }
}

/// <summary>Gets up on one knee, aims and fires a rocket at a place.</summary>
internal sealed class LaunchAction(World world, Vector2 target) : SoldierAction(ActionKind.LaunchRocket, "Zielt mit der Panzerfaust")
{
    private int _ticksLeft = World.Ticks(Balance.Default.Launcher.AimSeconds);

    public override Gesture Gesture => Gesture.Launching;

    internal override bool IsInterruptible => false;

    internal override ActionStatus Step(Soldier soldier)
    {
        if (soldier.Gear is not { Type: GearType.Launcher, Left: > 0 } gear || soldier.Condition.Pressure >= Pressure.Pinned) return ActionStatus.Failed;
        soldier.WantedFacing = Formations.Facing(target - soldier.Position);
        // He loads with his head down.
        if (world.Tick + _ticksLeft < gear.ReadyFrom)
        {
            soldier.LowerTo(soldier.EyeHeight);
            return ActionStatus.Running;
        }
        if (world.Rockets.FiringHeight(soldier, target) is not { } height) return ActionStatus.Failed;
        soldier.RaiseTo(height);
        if (--_ticksLeft > 0) return ActionStatus.Running;
        world.Rockets.Launch(soldier, target);
        return ActionStatus.Done;
    }
}

/// <summary>Only the player orders this, so it is always direct.</summary>
internal sealed class LaunchDuty(World world, Vector2 target) : Duty(ActionKind.LaunchRocket, isDirect: true)
{
    public override (Deed Deed, Vector2 Place)? Purpose => (Deed.Bombard, target);

    protected override SoldierAction Create() => new LaunchAction(world, target);
}

/// <summary>Takes the launcher and its rockets from a man who can no longer use them.</summary>
internal sealed class TakeGearDuty(World world, Soldier owner) : Duty(ActionKind.TakeWeapon)
{
    protected override SoldierAction Create() => new TakeGearAction(world, owner);
}

internal sealed class TakeGearAction(World world, Soldier owner) : SoldierAction(ActionKind.TakeWeapon, "Übernimmt die Ausrüstung")
{
    private const float HandlingSeconds = 3;

    private Walk? _walk;
    private int _ticksLeft = World.Ticks(HandlingSeconds);

    public override Gesture Gesture => _ticksLeft < World.Ticks(HandlingSeconds) ? Gesture.PickingUp : Gesture.None;

    internal override ActionStatus Step(Soldier soldier)
    {
        if (owner.Gear is null || soldier.Gear is not null) return ActionStatus.Failed;
        _walk ??= new Walk(world, soldier, owner.Position);
        if (_walk.IsImpossible) return ActionStatus.Failed;
        var isPinned = soldier.Condition.Pressure >= Pressure.Pinned;
        soldier.Stance = isPinned ? Stance.Prone : Stance.Kneeling;
        if (Vector2.Distance(soldier.Position, owner.Position) > 1
            && !_walk.Step(isPinned ? Balance.Default.Movement.CrawlSpeed : 2)) return ActionStatus.Running;
        soldier.WantedVelocity = Vector2.Zero;
        if (--_ticksLeft > 0) return ActionStatus.Running;
        (soldier.Gear, owner.Gear) = (owner.Gear, null);
        return ActionStatus.Done;
    }
}
