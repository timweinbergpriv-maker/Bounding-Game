using System.Numerics;

namespace Bounding.Sim;

/// <summary>Rockets from the shoulder and shells of tanks: where they can be fired at, their flight and what they hit.</summary>
internal sealed class Rockets(World world)
{
    /// <summary>A hit this close to the place he aims at still does what it should.</summary>
    private const float GoodEnough = 3;

    /// <summary>Metres that the warhead goes through a wall before it goes off.</summary>
    private const float BehindWall = 0.7f;

    /// <summary>So many metres higher he aims at a house when he does not get to the foot of its wall.</summary>
    private const float HigherUp = 1;

    private static readonly LauncherValues Rules = Balance.Default.Launcher;

    private readonly List<Rocket> _live = [];

    private sealed record Rocket(Vector2 Place, int HitTick, int Player, Explosive Explosive, [field: IfMissing(0)] int Storey = 0);

    /// <summary>True for a place that is neither too close nor too far away.</summary>
    public static bool IsInRange(Soldier gunner, Vector2 target) =>
        Vector2.Distance(gunner.Position, target) is var distance && distance >= Rules.ShortestRange && distance <= Rules.Range;

    /// <summary>
    /// The lowest eye height from which a rocket gets to the place or to the wall right in front
    /// of it, or null. Nobody fires one lying down: the jet at the back would burn his legs.
    /// </summary>
    public float? FiringHeight(Soldier gunner, Vector2 target, float lift = 0) => Lay(gunner, target, lift)?.Height;

    /// <summary>
    /// From which height he aims at what. In a house any part of the wall will do, and he aims
    /// higher where a garden wall stands in front of it.
    /// </summary>
    private (float Height, Vector3 Aim)? Lay(Soldier gunner, Vector2 target, float lift)
    {
        if (gunner.Condition.Wound == Wound.Severe || !IsInRange(gunner, target) || !world.Combat.IsLineFree(gunner, target, lift)) return null;
        var house = world.Map.HouseAt(target);
        foreach (var above in house is null ? [Rules.AimHeight] : house.Stairs is null || lift > 0 ? (float[])[Rules.AimHeight, Rules.AimHeight + HigherUp]
            : [Rules.AimHeight, Rules.AimHeight + HigherUp, Rules.AimHeight + Building.StoreyHeight])
        {
            var aim = new Vector3(target.X, world.Map.HeightAt(target) + lift + above, target.Y);
            foreach (var height in Balance.Default.Postures.EyeHeights)
            {
                if (height < Balance.Default.Postures.StanceEyeHeights[Stance.Kneeling]) continue;
                var from = gunner.Above(height);
                if (GetsThere(from, aim, house) && world.Vehicles.IsLineFree(gunner, from, aim)) return (height, aim);
            }
        }
        return null;
    }

    /// <summary>True when a rocket fired from the place, on one knee or standing, would get to the target.</summary>
    public bool ReachesFrom(Vector2 place, Vector2 target)
    {
        if (Vector2.Distance(place, target) is var distance && (distance < Rules.ShortestRange || distance > Rules.Range)) return false;
        var aim = new Vector3(target.X, world.Map.HeightAt(target) + Rules.AimHeight, target.Y);
        var ground = world.Map.HeightAt(place);
        foreach (var height in Balance.Default.Postures.EyeHeights)
        {
            if (height < Balance.Default.Postures.StanceEyeHeights[Stance.Kneeling]) continue;
            if (GetsThere(new Vector3(place.X, ground + height, place.Y), aim, null)) return true;
        }
        return false;
    }

    /// <summary>The same for a gun on a vehicle, which cannot choose its height.</summary>
    public Vector3? AimFrom(Soldier gunner, Vector2 target, float above)
    {
        var from = gunner.Eyes;
        var house = world.Map.HouseAt(target);
        foreach (var higher in house is null ? [0] : (float[])[0, HigherUp])
        {
            var aim = new Vector3(target.X, world.Map.HeightAt(target) + above + higher, target.Y);
            if (GetsThere(from, aim, house) && world.Vehicles.IsLineFree(gunner, from, aim)) return aim;
        }
        return null;
    }

    private bool GetsThere(Vector3 from, Vector3 aim, Building? house)
    {
        var hit = Vector3.Lerp(from, aim, Trace.Reach(world.Map, from, aim, () => false));
        var inside = hit + Vector3.Normalize(aim - from) * BehindWall;
        return Vector3.Distance(hit, aim) <= GoodEnough || (house is not null && world.Map.HouseAt(new(inside.X, inside.Z)) == house);
    }

    /// <summary>Fires. The rocket flies straight until it hits something, or on and away when it hits nothing.</summary>
    public void Launch(Soldier gunner, Vector2 target, float lift = 0)
    {
        if (Lay(gunner, target, lift) is not (_, var aim)) return;
        gunner.Gear!.Left--;
        gunner.Gear.ReadyFrom = world.Tick + World.Ticks(Rules.ReloadSeconds);
        var from = gunner.Eyes;
        var (hit, seconds) = Fly(gunner, from, aim, Rules.Dispersion, Rules.Range * 1.5f, Rules.Speed, Explosive.Rocket);
        world.Events.Add(new RocketEvent(gunner.Id, from, hit, seconds));
    }

    /// <summary>The same with the gun of the vehicle that he commands.</summary>
    /// <param name="isFused">It goes off at the distance of the place at the latest, not only where it strikes something.</param>
    public void Fire(Soldier commander, Vector3 aim, float extraDispersion, bool isFused)
    {
        var values = commander.Vehicle!.Values.Cannon!;
        Spend(commander.Gear!, values, values.ReloadSeconds);
        var from = commander.Eyes;
        var range = isFused ? MathF.Max(1, Vector3.Distance(from, aim) + values.FuseScatter * extraDispersion * Combat.Normal(commander.Random)) : values.Range * 1.5f;
        var (hit, seconds) = Fly(commander, from, aim, values.Dispersion * extraDispersion, range, values.Speed, values.Shell, isFused);
        world.Events.Add(new CannonEvent(commander.Id, from, hit, seconds, values.IsAutomatic));
    }

    /// <summary>
    /// The same at a drone. The shell goes off beside it and brings it down when that is near enough. So small a charge
    /// up there does nothing to those below.
    /// </summary>
    public void FireAt(Soldier commander, Drone drone, float extraDispersion)
    {
        var (values, rules) = (commander.Vehicle!.Values.Cannon!, commander.Vehicle.Values.AirDefence!);
        Spend(commander.Gear!, values, rules.PauseSeconds);
        commander.LastShotTick = world.Tick;
        var from = commander.Eyes;
        var distance = Vector3.Distance(from, drone.Position);
        var spread = rules.Dispersion / 1000 * distance * extraDispersion * commander.Condition.Dispersion;
        var burst = drone.Position + spread * new Vector3(Combat.Normal(commander.Random), Combat.Normal(commander.Random), Combat.Normal(commander.Random));
        world.Perception.HearShot(commander);
        world.Events.Add(new CannonEvent(commander.Id, from, burst, distance / values.Speed, values.IsAutomatic));
        world.Events.Add(new BlastEvent(burst, values.Shell));
        if (Vector3.Distance(burst, drone.Position) <= rules.BurstRadius) world.Drones.ShootDown(drone, commander);
    }

    private void Spend(Gear gear, CannonValues values, float pause)
    {
        gear.Left--;
        gear.InBurst = (gear.InBurst + 1) % values.Burst;
        gear.ReadyFrom = world.Tick + World.Ticks(gear.InBurst > 0 ? values.SecondsPerShell : pause);
    }

    private (Vector3 Hit, float Seconds) Fly(Soldier gunner, Vector3 from, Vector3 aim, float dispersion, float range, float speed, Explosive explosive, bool isFused = false)
    {
        gunner.LastShotTick = world.Tick;
        var spread = dispersion / 1000 * Vector3.Distance(from, aim) * gunner.Condition.Dispersion;
        var way = Vector3.Normalize(aim - from);
        var side = Vector3.Normalize(new Vector3(-way.Z, 0, way.X));
        aim += side * (spread * Combat.Normal(gunner.Random)) + Vector3.UnitY * (spread * Combat.Normal(gunner.Random));

        way = Vector3.Normalize(aim - from);
        var end = from + way * range;
        var reach = Trace.Reach(world.Map, from, end, () => false);
        world.Vehicles.FirstInLine(from, end, ref reach, gunner.Vehicle, speed);
        var hit = Vector3.Lerp(from, end, reach);
        var seconds = Vector3.Distance(from, hit) / speed;
        world.Perception.HearShot(gunner);
        if (reach < 1 || isFused)
        {
            var place = reach < 1 ? PlaceOfBurst(hit, way) : Vector2.Clamp(new(hit.X, hit.Z), Vector2.Zero, new(world.Map.Width - 0.01f, world.Map.Depth - 0.01f));
            var storey = world.Map.HouseAt(place) is { Storeys: > 1 } house && hit.Y >= house.Floor + Building.StoreyHeight ? 1 : 0;
            _live.Add(new Rocket(place, world.Tick + World.Ticks(seconds), gunner.Squad.Player, explosive, storey));
        }
        return (hit, seconds);
    }

    public void Update()
    {
        for (var i = _live.Count - 1; i >= 0; i--)
        {
            var rocket = _live[i];
            if (world.Tick < rocket.HitTick) continue;
            _live.RemoveAt(i);
            world.Grenades.Burst(rocket.Place, rocket.Explosive, rocket.Player, rocket.Storey);
        }
    }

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

        bool IsRoom(Vector2 at) => world.Map.IsIndoors((int)MathF.Floor(at.X), (int)MathF.Floor(at.Y));
    }
}

/// <summary>Gets up on one knee, aims and fires a rocket at a place, or at an enemy whom he then follows and leads by as much as he moves.</summary>
internal sealed class LaunchAction(World world, Vector2 target, int enemy = -1, float lift = 0) : SoldierAction(ActionKind.LaunchRocket, "Zielt mit der Panzerfaust")
{
    private int _ticksLeft = World.Ticks(Balance.Default.Launcher.AimSeconds);
    private Vector2 _target = target;
    [IfMissing(0f)] private float _lift = lift;

    public override Gesture Gesture => Gesture.Launching;

    internal override bool IsInterruptible => false;

    internal override ActionStatus Step(Soldier soldier)
    {
        if (soldier.Gear is not { Type: GearType.Launcher, Left: > 0 } gear || soldier.Condition.Pressure >= Pressure.Pinned) return ActionStatus.Failed;
        if (enemy >= 0 && soldier.Knowledge.About(enemy) is { IsVisible: true } seen)
            (_target, _lift) = (seen.Position + seen.Velocity * (Vector2.Distance(seen.Position, soldier.Position) / Balance.Default.Launcher.Speed), seen.Lift);
        soldier.WantedFacing = Formations.Facing(_target - soldier.Position);
        // He loads with his head down.
        if (world.Tick + _ticksLeft < gear.ReadyFrom)
        {
            soldier.LowerTo(soldier.EyeHeight);
            return ActionStatus.Running;
        }
        if (world.Rockets.FiringHeight(soldier, _target, _lift) is not { } height) return ActionStatus.Failed;
        soldier.RaiseTo(height);
        if (--_ticksLeft > 0) return ActionStatus.Running;
        world.Rockets.Launch(soldier, _target, _lift);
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
        _walk ??= new Walk(world, soldier, owner.Position, owner.Storey);
        if (_walk.IsImpossible) return ActionStatus.Failed;
        var isPinned = soldier.Condition.Pressure >= Pressure.Pinned;
        soldier.Stance = isPinned ? Stance.Prone : Stance.Kneeling;
        if (!soldier.IsBeside(owner, 1)
            && !_walk.Step(isPinned ? Balance.Default.Movement.CrawlSpeed : 2)) return ActionStatus.Running;
        soldier.WantedVelocity = Vector2.Zero;
        if (--_ticksLeft > 0) return ActionStatus.Running;
        (soldier.Gear, owner.Gear) = (owner.Gear, null);
        return ActionStatus.Done;
    }
}
