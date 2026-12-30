using System.Numerics;

namespace Bounding.Sim;

/// <summary>Bullets and what they do: hits, wounds, suppression and shaken morale.</summary>
internal sealed class Combat(World world)
{
    private const float ChanceToPassWood = 0.65f;
    private const float ComradeRange = 10;
    private const float LeaderRange = 15;
    private const float ShockRange = 40;

    /// <summary>Losses of another squad weigh less than those of the own one.</summary>
    private const float OtherSquadShare = 0.5f;

    /// <summary>Own men this close to the muzzle are not hit; they keep out of the line.</summary>
    private const float SafeDistance = 4;

    /// <summary>And a line this far above or below a comrade is no danger to him.</summary>
    private const float HeadClearance = 0.5f;

    private static readonly PostureValues Postures = Balance.Default.Postures;

    /// <summary>Fires one round at a point. Aim, stance and condition of the shooter spread it.</summary>
    public void Fire(Soldier shooter, Vector3 target, float extraDispersion)
    {
        var weapon = shooter.Weapon;
        weapon.Spend();
        var isFirstOfBurst = world.Tick - shooter.LastShotTick > World.Ticks(1);
        shooter.LastShotTick = world.Tick;

        var from = shooter.Eyes;
        var way = target - from;
        // A rifle laid on a sill, on sandbags or on the edge of a trench is as steady as one fired lying down.
        var isRested = world.IsPosition(shooter.Position, new Vector2(way.X, way.Z))
            && world.Cover.Protection(world.Map.CellOf(shooter.Position), new Vector2(way.X, way.Z), shooter.Stance) >= 60;
        if (isRested && weapon.Type == WeaponType.MachineGun && world.Works.IsNest(world.Map.CellOf(shooter.Position))) extraDispersion *= Balance.Default.Works.NestSteadiness;
        var spread = weapon.Values.Dispersion / 1000 * way.Length() * extraDispersion
            * Postures.Dispersion[isRested ? Stance.Prone : shooter.Stance] * shooter.Condition.Dispersion;
        var side = Vector3.Normalize(new Vector3(-way.Z, 0, way.X));
        target += side * (spread * Normal(shooter.Random)) + Vector3.UnitY * (spread * Normal(shooter.Random));

        var end = from + Vector3.Normalize(target - from) * weapon.Values.Range;
        var reach = Trace.Reach(world.Map, from, end, () => shooter.Random.Next() < ChanceToPassWood);
        var victim = FirstInLine(shooter, from, end, ref reach);
        // The slit of a nest is narrow, and the rest of him is behind logs and earth.
        if (victim is not null && world.Works.IsNest(world.Map.CellOf(victim.Position)) && shooter.Random.Next() < Balance.Default.Works.NestStopsBullet) victim = null;
        // Logs and earth lie over a dugout. Only from its entrance does a bullet find the men in it.
        if (victim is not null && world.Works.Hides(shooter.Position, victim.Position)) victim = null;
        // Armour stops every bullet, whoever stands behind it.
        if (world.Vehicles.FirstInLine(from, end, ref reach, shooter.Vehicle) is { } hit)
        {
            victim = null;
            if (hit.Squad.Player != shooter.Squad.Player) hit.Squad.NoteIncoming();
        }
        var impact = Vector3.Lerp(from, end, reach);
        world.Events.Add(new ShotEvent(shooter.Id, weapon.Type, from, impact, victim is not null));

        if (isFirstOfBurst) world.Perception.HearShot(shooter);
        SuppressAlong(shooter, from, impact);
        world.Drones.Struck(shooter, from, impact);
        if (victim is not null) Injure(victim, impact.Y);
    }

    /// <summary>True when no own man stands in or close to the line of fire.</summary>
    /// <param name="targetLift">How high above the ground of its place the target stands.</param>
    public bool IsLineFree(Soldier shooter, Vector2 target, float targetLift = 0)
    {
        var way = target - shooter.Position;
        foreach (var other in world.Soldiers)
        {
            if (other == shooter || other.Squad.Player != shooter.Squad.Player || !other.Condition.IsAlive || (shooter.Vehicle is not null && other.Vehicle == shooter.Vehicle)) continue;
            var along = Vector2.Dot(other.Position - shooter.Position, way) / way.LengthSquared();
            if (along is <= 0 or >= 1 || along * way.Length() < SafeDistance) continue;
            if (Vector2.Distance(shooter.Position + way * along, other.Position) >= 0.8f) continue;
            // From a window upstairs one shoots over the heads of those below, and past whoever is on another floor.
            if ((shooter.Lift > 0 || other.Lift > 0 || targetLift > 0) && PassesClear(shooter, target, targetLift, along, other)) continue;
            return false;
        }
        return true;
    }

    private bool PassesClear(Soldier shooter, Vector2 target, float targetLift, float along, Soldier other)
    {
        var height = float.Lerp(shooter.Eyes.Y, world.Map.HeightAt(target) + targetLift + 1, along) - other.Ground;
        return height < -HeadClearance || height > other.TopHeight + HeadClearance;
    }

    /// <summary>
    /// The lowest eye height, from the given one up, from which a bullet reaches the place, or null.
    /// For an aimed shot he must see the place from there as well: leaves and tall grass let a
    /// bullet through but no glance.
    /// </summary>
    public float? FiringHeight(Soldier shooter, Vector2 place, float targetHeight, float lowest = 0, bool mustSee = false)
    {
        if (!IsLineFree(shooter, place, targetHeight > Building.StoreyHeight ? targetHeight - 1 : 0)) return null;
        var target = new Vector3(place.X, world.Map.HeightAt(place) + targetHeight, place.Y);
        foreach (var height in Postures.EyeHeights)
        {
            if (height < lowest) continue;
            if (shooter.Condition.Wound == Wound.Severe && height > Postures.StanceEyeHeights[Stance.Prone]) return null;
            if (Trace.Reach(world.Map, shooter.Above(height), target, () => true) <= 0.97f) continue;
            if (world.Vehicles.IsInTheWay(shooter.Above(height), target, shooter.Vehicle)) continue;
            // Smoke is not asked about here: what he sees through it, his eyes have decided already.
            if (mustSee && Trace.Visibility(world.Map, shooter.Above(height), target) < Perception.FaintestSight) continue;
            return height;
        }
        return null;
    }

    /// <summary>A man is out of action or hurt: comrades who are near take it badly.</summary>
    public void Shock(Soldier victim)
    {
        var isDead = !victim.Condition.IsAlive;
        world.Events.Add(new CasualtyEvent(victim.Id, victim.Condition.Wound));
        foreach (var other in world.Soldiers)
        {
            if (other == victim || !other.Condition.IsConscious) continue;
            if (other.Squad.Player == victim.Squad.Player)
            {
                if (Vector2.Distance(other.Position, victim.Position) > ShockRange) continue;
                if (isDead && other.Squad == victim.Squad) other.Condition.LoseComrade();
                else other.Condition.ChangeMorale(
                    (isDead ? Balance.Default.Morale.ComradeKilled : Balance.Default.Morale.ComradeWounded)
                    * (other.Squad == victim.Squad ? 1 : OtherSquadShare));
            }
            else if (!victim.Condition.IsConscious && other.Knowledge.About(victim.Id) is { IsVisible: true })
            {
                other.Condition.ChangeMorale(Balance.Default.Morale.EnemyDown);
            }
        }
        if (victim.Condition.IsConscious) return;
        victim.FallDown();
        world.Places.Release(victim);
        victim.Squad.Tactics.Reconsider();
        if (!victim.Squad.LosesLeader(victim)) return;
        foreach (var member in victim.Squad.Members)
            if (member.Condition.IsConscious) member.Condition.ChangeMorale(Balance.Default.Morale.LeaderLost);
    }

    private Soldier? FirstInLine(Soldier shooter, Vector3 from, Vector3 end, ref float reach)
    {
        Soldier? first = null;
        var start = new Vector2(from.X, from.Z);
        var way = new Vector2(end.X, end.Z) - start;
        var length = way.Length();
        foreach (var other in world.Soldiers)
        {
            if (other == shooter || !other.Condition.IsAlive || other.Vehicle is not null) continue;
            var along = Vector2.Dot(other.Position - start, way) / (length * length);
            if (along <= 0 || along >= reach) continue;
            if (other.Squad.Player == shooter.Squad.Player && along * length < SafeDistance) continue;
            if (Vector2.Distance(start + way * along, other.Position) > Postures.BodyRadius) continue;
            var height = from.Y + (end.Y - from.Y) * along - other.Ground;
            if (height < 0 || height > other.TopHeight) continue;
            first = other;
            reach = along;
        }
        return first;
    }

    private void SuppressAlong(Soldier shooter, Vector3 from, Vector3 to)
    {
        var values = shooter.Weapon.Values;
        var rules = Balance.Default.Suppression;
        var way = to - from;
        foreach (var other in world.Soldiers)
        {
            if (other.Squad.Player == shooter.Squad.Player || !other.Condition.IsConscious || other.Vehicle is not null) continue;
            var along = Math.Clamp(Vector3.Dot(other.Top - from, way) / way.LengthSquared(), 0, 1);
            var distance = Vector3.Distance(from + way * along, other.Top);
            if (distance > 3 * values.HalfDistance) continue;

            var amount = values.Suppression / (1 + MathF.Pow(distance / values.HalfDistance, rules.Exponent));
            var towardsShooter = shooter.Position - other.Position;
            // In a room, what strikes the wall outside is heard but hardly felt. A round that comes in through a window is.
            var isBehindWalls = world.Map.IsIndoors((int)other.Position.X, (int)other.Position.Y) && !world.Map.IsIndoors((int)to.X, (int)to.Z);
            // A floor between him and the round does the same: what is meant for the men a storey higher or lower passes him by.
            var passes = from + way * along;
            var isOnOtherStorey = world.Map.HouseAt((int)other.Position.X, (int)other.Position.Y) is { Storeys: > 1 } house
                && passes.Y - house.Floor >= Building.StoreyHeight != other.Lift >= Building.StoreyHeight / 2;
            if (isBehindWalls || isOnOtherStorey) amount *= rules.BehindWalls;
            // At a window or in a door he has the wall around him: what strikes it beside him counts for less than what comes at his opening.
            else if (IsAtOpening(other) && !world.Map.IsIndoors((int)to.X, (int)to.Z) && Vector2.Distance(new Vector2(to.X, to.Z), other.Position) > OwnOpeningMetres) amount *= rules.AtOpening;
            else if (world.Cover.Protection(world.Map.CellOf(other.Position), towardsShooter, other.Stance) >= 60) amount *= rules.BehindCover;
            if (!HasComradeNearby(other)) amount *= rules.Alone;
            var leader = other.Squad.Leader;
            if (leader is not null && leader != other && Vector2.Distance(leader.Position, other.Position) < LeaderRange) amount *= rules.NearLeader;

            var wasCalm = other.Condition.SecondsSinceFire > 5;
            var angle = MathF.IEEERemainder(Formations.Facing(towardsShooter) - other.Facing, MathF.Tau);
            other.Condition.Suppress(amount, fromFlank: MathF.Abs(angle) > float.DegreesToRadians(100));
            other.Squad.NoteIncoming();
            if (wasCalm && other.Stance == Stance.Standing) other.Startle();
        }
    }

    /// <summary>A round that ends this close to a man at a window was meant for his window.</summary>
    private const float OwnOpeningMetres = 1;

    private bool IsAtOpening(Soldier soldier)
    {
        int x = (int)soldier.Position.X, z = (int)soldier.Position.Y;
        if (world.Map.HouseAt(x, z) is null) return false;
        // Upstairs everybody stands at a window: the rooms there have no places away from them.
        return soldier.Lift > 0 || world.Map.GapsAt(x, z) is not null;
    }

    private static bool HasComradeNearby(Soldier soldier)
    {
        foreach (var other in soldier.Squad.Members)
            if (other != soldier && other.Condition.IsConscious && Vector2.Distance(other.Position, soldier.Position) < ComradeRange) return true;
        return false;
    }

    /// <summary>Takes a man out as a bullet would. For battles that are set up instead of fought.</summary>
    internal void Strike(Soldier victim, Wound wound)
    {
        victim.Condition.Suffer(wound, victim.Random);
        Shock(victim);
    }

    private void Injure(Soldier victim, float impactHeight)
    {
        var share = (impactHeight - victim.Ground) / victim.TopHeight;
        // Whoever only looks over a wall shows his head. Lying, a hit from the front is head or shoulders.
        var part = share > 0.85f ? BodyPart.Head : share > 0.45f || victim.Stance == Stance.Prone ? BodyPart.Torso : BodyPart.Limbs;
        var (wasFit, wasLeader) = (victim.Condition.IsConscious, victim == victim.Squad.Leader);
        victim.Condition.Hit(part, victim.Random);
        Shock(victim);
        // When the leader falls, his successor reports it as soon as he has taken over.
        if (!wasFit || wasLeader || victim.Condition.IsConscious) return;
        if (!victim.Condition.IsAlive) world.Report(victim.Squad, "Ein Mann gefallen.");
        else victim.Squad.Tactics.ReportWounded();
    }

    internal static float Normal(RandomStream random)
    {
        var radius = MathF.Sqrt(-2 * MathF.Log(1 - random.Next()));
        return radius * MathF.Cos(MathF.Tau * random.Next());
    }
}
