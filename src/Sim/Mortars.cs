using System.Numerics;

namespace Bounding.Sim;

/// <summary>Mortar bombs in the air. They come down steeply, so walls do not stop them, but roofs do.</summary>
internal sealed class Mortars(World world)
{
    private static readonly MortarValues Rules = Balance.Default.Mortar;

    private readonly List<Bomb> _live = [];

    private sealed record Bomb(Vector2 Place, int HitTick, int Player)
    {
        public bool IsHeard { get; set; }

        [field: IfMissing(Explosive.MortarBomb)]
        public Explosive Charge { get; init; } = Explosive.MortarBomb;
    }

    public static bool IsInRange(Vector2 from, Vector2 target) =>
        Vector2.Distance(from, target) is var distance && distance >= Rules.ShortestRange && distance <= Rules.Range;

    /// <summary>A tube needs open sky.</summary>
    public bool CanFireFrom(Vector2 place) => world.Map.HouseAt(place) is null;

    /// <summary>True when own men are so near to the place that a stray bomb could hit them.</summary>
    public bool EndangersOwnMen(int player, Vector2 target) => world.Soldiers.Any(soldier =>
        soldier.Squad.Player == player && soldier.Condition.IsAlive && Vector2.Distance(soldier.Position, target) < Rules.OwnMenClearance);

    /// <summary>True when a man of the side has the place in view and can correct the fire.</summary>
    public bool IsWatched(int player, Vector2 target)
    {
        var place = new Vector3(target.X, world.Map.HeightAt(target) + 1, target.Y);
        return world.Soldiers.Any(soldier => soldier.Squad.Player == player && soldier.Condition is { IsConscious: true, Pressure: < Pressure.Pinned }
            && Vector2.Distance(soldier.Position, target) <= Rules.SpotterRange && world.Visibility(soldier.Eyes, place, Light.Own) > 0.3f);
    }

    /// <summary>One bomb, which comes down within so many metres of the place.</summary>
    public void Launch(Soldier gunner, Vector2 target, float scatter)
    {
        gunner.Gear!.Left--;
        var angle = gunner.Random.Next() * MathF.Tau;
        var corner = new Vector2(world.Map.Width - 0.01f, world.Map.Depth - 0.01f);
        var place = Vector2.Clamp(target + Formations.Direction(angle) * scatter * MathF.Sqrt(gunner.Random.Next()), Vector2.Zero, corner);
        var seconds = Rules.FlightSeconds + Vector2.Distance(gunner.Position, place) / Rules.Range * Rules.LongerSeconds;
        _live.Add(new Bomb(place, world.Tick + World.Ticks(seconds), gunner.Squad.Player));
        world.Events.Add(new MortarEvent(gunner.Id, gunner.Above(0.9f), new Vector3(place.X, world.Map.HeightAt(place), place.Y), seconds));
        // The thump carries far: whoever hears it knows about where the tube stands.
        world.Perception.HearShot(gunner);
    }

    /// <summary>A bomb from a tube that stands somewhere off the map.</summary>
    /// <param name="charge">The shell of a gun does far more to a house.</param>
    public void Drop(int player, Vector2 place, float seconds, Explosive charge = Explosive.MortarBomb)
    {
        _live.Add(new Bomb(place, world.Tick + World.Ticks(seconds), player) { Charge = charge });
        world.Events.Add(new IncomingEvent(new Vector3(place.X, world.Map.HeightAt(place), place.Y), seconds));
    }

    public void Update()
    {
        for (var i = _live.Count - 1; i >= 0; i--)
        {
            var bomb = _live[i];
            if (!bomb.IsHeard && world.Tick >= bomb.HitTick - World.Ticks(Rules.WhistleSeconds)) Alarm(bomb);
            if (world.Tick < bomb.HitTick) continue;
            _live.RemoveAt(i);
            world.Grenades.Burst(bomb.Place, bomb.Charge, bomb.Player);
        }
    }

    /// <summary>The last second of its flight can be heard. Whoever is quick enough throws himself down.</summary>
    private void Alarm(Bomb bomb)
    {
        bomb.IsHeard = true;
        foreach (var soldier in world.Soldiers)
        {
            if (!soldier.Condition.IsConscious || Vector2.Distance(soldier.Position, bomb.Place) > Rules.WhistleRange) continue;
            if (soldier.Random.Next() < Balance.Default.Grenades.NoticeChance) soldier.Startle();
        }
    }
}

/// <summary>
/// Sets up the mortar and fires a number of bombs at a place, one after the other. While somebody
/// watches the place, every bomb comes down closer than the one before.
/// </summary>
internal sealed class FireMissionAction(World world, Vector2 target, int bombs) : SoldierAction(ActionKind.FireMission, "Schießt mit dem Mörser")
{
    private static readonly MortarValues Rules = Balance.Default.Mortar;

    private int _nextBomb = world.Tick + World.Ticks(Rules.SetUpSeconds);
    private int _left = bombs;
    private float _scatter = Rules.Scatter;

    public override Gesture Gesture => Gesture.ServingMortar;

    /// <summary>He goes on when bullets pass, but not when an enemy stands in front of him.</summary>
    internal override bool IsInterruptible => false;

    internal override ActionStatus Step(Soldier soldier)
    {
        if (soldier.Gear is not { Type: GearType.Mortar, Left: > 0 } gear || soldier.Condition.Pressure >= Pressure.Pinned) return ActionStatus.Failed;
        soldier.Stance = Stance.Kneeling;
        soldier.RaisedTo = null;
        soldier.WantedFacing = Formations.Facing(target - soldier.Position);
        if (soldier.Knowledge.Contacts.Any(contact => contact.IsVisible && Vector2.Distance(contact.Position, soldier.Position) < Rules.ShortestRange)) return ActionStatus.Failed;
        if (world.Tick < _nextBomb) return ActionStatus.Running;
        if (world.Mortars.EndangersOwnMen(soldier.Squad.Player, target)) return ActionStatus.Failed;

        world.Mortars.Launch(soldier, target, _scatter);
        if (world.Mortars.IsWatched(soldier.Squad.Player, target)) _scatter = MathF.Max(Rules.LeastScatter, _scatter * Rules.Correction);
        gear.ReadyFrom = world.Tick + World.Ticks(Rules.PauseSeconds);
        _nextBomb = world.Tick + World.Ticks(Rules.SecondsBetweenBombs);
        return --_left > 0 && gear.Left > 0 ? ActionStatus.Running : ActionStatus.Done;
    }
}

/// <summary>Only the player orders this, so it is always direct.</summary>
internal sealed class FireMissionDuty(World world, Vector2 target) : Duty(ActionKind.FireMission, isDirect: true)
{
    public override (Deed Deed, Vector2 Place)? Purpose => (Deed.Bombard, target);

    protected override SoldierAction Create() => new FireMissionAction(world, target, Balance.Default.Mortar.BombsOrdered);
}
