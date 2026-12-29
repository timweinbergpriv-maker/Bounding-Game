using System.Numerics;

namespace Bounding.Sim;

/// <summary>Crates of ammunition put down for one player, outside of what an operation supplies.</summary>
public readonly record struct AmmunitionDump(int Player, Vector2 Position, int Magazines, int Capacity);

/// <summary>
/// Where ammunition comes from and how it gets to the men. Whoever stands at a supplied place gets magazines from there.
/// A squad that runs low sends a runner in a quiet moment, who carries some back for everybody.
/// </summary>
internal sealed class Ammunition(World world)
{
    private static readonly AmmunitionValues Rules = Balance.Default.Ammunition;

    /// <summary>So close to his comrades the runner hands out what he has brought.</summary>
    private const float HandOutRange = 30;

    public List<AmmunitionDump> Dumps { get; } = [];

    /// <summary>Puts down crates that hand out magazines to the squads of the player until they are empty.</summary>
    public void PutDown(int player, Vector2 place, int magazines) => Dumps.Add(new AmmunitionDump(player, place, magazines, magazines));

    /// <summary>True where a man of the player gets ammunition.</summary>
    public bool IsSupplied(int player, Vector2 place) => DumpAt(player, place) >= 0 || world.Operation?.IsSupplied(player, place) == true;

    /// <summary>The nearest place within reach that has ammunition for the player and is not in front of the enemy, or null.</summary>
    public Vector2? Nearest(int player, Vector2 from, IReadOnlyList<Contact> enemies)
    {
        Vector2? nearest = null;
        var dumps = Dumps.Where(dump => dump.Player == player && dump.Magazines > 0).Select(dump => dump.Position);
        foreach (var place in dumps.Concat(world.Operation?.Depots(player) ?? []))
        {
            var distance = Vector2.Distance(place, from);
            if (distance > Rules.FetchRange || (nearest is { } other && Vector2.Distance(other, from) <= distance)) continue;
            if (enemies.Any(enemy => Vector2.Distance(enemy.Position, place) < Rules.EnemyRange)) continue;
            if (Beside(player, place, from) is { } way) nearest = way;
        }
        return nearest;
    }

    /// <summary>A place to stand where the ammunition is handed out, on the side he comes from: a base or an outpost is itself in the way.</summary>
    private Vector2? Beside(int player, Vector2 place, Vector2 from)
    {
        var map = world.Map;
        var start = map.CellOf(from);
        var towards = Formations.Facing(from - place + new Vector2(0.01f, 0));
        for (var distance = 1.5f; distance <= 15; distance *= 1.7f)
        {
            foreach (var turn in new[] { 0, 0.7f, -0.7f, 1.4f, -1.4f, 2.4f, -2.4f })
            {
                var spot = place + Formations.Direction(towards + turn) * distance;
                if (map.IsPassable(spot) && map.HouseAt(spot) is null && IsSupplied(player, spot) && map.AreConnected(start, map.CellOf(spot))) return spot;
            }
        }
        return null;
    }

    public void Update()
    {
        var magazineTicks = World.Ticks(Balance.Default.Operation.MagazineSeconds);
        foreach (var man in world.Soldiers)
        {
            if (!man.Condition.IsConscious || man.Vehicle is not null) continue;
            if ((world.Tick + man.Id) % World.Ticks(Rules.FillSeconds) == 0) FillMagazine(man);
            if (man.Carried is not null && (world.Tick + man.Id) % Simulation.TicksPerSecond == 0) HandOut(man);
            if (Dumps.Count == 0 || (world.Tick + man.Id) % magazineTicks != 0 || man.Weapon.SpareMagazines >= man.Weapon.Values.SpareMagazines) continue;
            if (!TakeFromDump(man.Squad.Player, man.Position)) continue;
            man.Weapon.Receive();
            man.RefillsUntil = world.Tick + magazineTicks + World.Ticks(1);
        }
    }

    /// <summary>In a quiet moment he puts what is left in half empty magazines together.</summary>
    private void FillMagazine(Soldier man)
    {
        if (!man.Weapon.CanFillMagazine || man.Squad.IsInCombat || man.Condition is not { Pressure: Pressure.Calm, Spirit: not Spirit.Broken }) return;
        if (man.Action is not (null or GuardAction)) return;
        man.Weapon.FillMagazine();
        man.RefillsUntil = world.Tick + World.Ticks(Rules.FillSeconds / 2);
    }

    private int DumpAt(int player, Vector2 place) =>
        Dumps.FindIndex(dump => dump.Player == player && dump.Magazines > 0 && Vector2.Distance(dump.Position, place) <= Rules.DumpRange);

    private bool TakeFromDump(int player, Vector2 place)
    {
        var at = DumpAt(player, place);
        if (at < 0) return false;
        Dumps[at] = Dumps[at] with { Magazines = Dumps[at].Magazines - 1 };
        return true;
    }

    private bool Take(int player, Vector2 place) =>
        TakeFromDump(player, place) || world.Operation?.Draw(player, place, Balance.Default.Operation.MagazineCost) == true;

    /// <summary>True when somebody in the squad has used up so much that it is worth a walk.</summary>
    public static bool IsNeeded(IEnumerable<Soldier> men) =>
        men.GroupBy(man => man.Weapon.Type).Any(same => same.Average(man => man.Weapon.Share) < Rules.FetchBelow);

    /// <summary>The runner takes what his squad lacks, those with the least first, as far as he can carry it. False when there is nothing to be had.</summary>
    public bool Load(Soldier runner)
    {
        var lacking = runner.Squad.Fit.Where(man => man.Vehicle is null)
            .ToDictionary(man => man, man => man.Weapon.Values.SpareMagazines - man.Weapon.SpareMagazines);
        var carried = runner.Carried ?? new int[Enum.GetValues<WeaponType>().Length];
        for (var type = 0; type < carried.Length; type++)
        {
            // What he still has from last time counts.
            for (var i = 0; i < carried[type]; i++)
                if (Neediest((WeaponType)type) is { } man) lacking[man]--;
        }
        while (Neediest(null) is { } next)
        {
            var weight = carried.Select((count, type) => count * Balance.Default.Weapons[(WeaponType)type].MagazineWeight).Sum();
            if (weight + next.Weapon.Values.MagazineWeight > Rules.Load || !Take(runner.Squad.Player, runner.Position)) break;
            lacking[next]--;
            carried[(int)next.Weapon.Type]++;
        }
        runner.Carried = carried.Sum() > 0 ? carried : null;
        return runner.Carried is not null;

        Soldier? Neediest(WeaponType? type) => lacking.Where(pair => pair.Value > 0 && (type is null || pair.Key.Weapon.Type == type))
            .OrderByDescending(pair => pair.Value / (float)pair.Key.Weapon.Values.SpareMagazines).ThenBy(pair => pair.Key.Id).Select(pair => pair.Key).FirstOrDefault();
    }

    /// <summary>Back with his comrades he gives everybody near him what he lacks.</summary>
    private void HandOut(Soldier runner)
    {
        var near = runner.Squad.Fit.Where(man => man.Vehicle is null && Vector2.Distance(man.Position, runner.Position) <= HandOutRange).ToList();
        // On the way he does not help himself first, unless nobody else is left.
        if (near.Count < 2 && runner.Squad.Fit.Count() > 1) return;
        var hasGiven = false;
        while (near.Where(man => runner.Carried![(int)man.Weapon.Type] > 0 && man.Weapon.SpareMagazines < man.Weapon.Values.SpareMagazines)
            .MinBy(man => man.Weapon.Share) is { } taker)
        {
            runner.Carried![(int)taker.Weapon.Type]--;
            taker.Weapon.Receive();
            taker.RefillsUntil = world.Tick + World.Ticks(Balance.Default.Operation.MagazineSeconds);
            hasGiven = true;
        }
        if (runner.Carried!.Sum() == 0) runner.Carried = null;
        if (hasGiven) world.Report(runner.Squad, "Munition übergeben.");
    }
}

/// <summary>A man of the squad goes for ammunition. The leader decides that by himself in a quiet moment.</summary>
internal sealed class FetchAmmunitionDuty(World world, Vector2 depot, Vector2 home) : Duty(ActionKind.FetchAmmunition)
{
    protected override SoldierAction Create() => new FetchAmmunitionAction(world, depot, home);
}

/// <summary>Goes to where ammunition is handed out, packs what the squad lacks and carries it back.</summary>
internal sealed class FetchAmmunitionAction(World world, Vector2 depot, Vector2 home) : SoldierAction(ActionKind.FetchAmmunition, "Holt Munition für den Trupp")
{
    private const float LoadSeconds = 6;
    private const float BesideMetres = 25;

    private Walk? _walk;
    private int _ticks;
    private bool _isOnTheWayBack;

    public override Gesture Gesture => _ticks > 0 && !_isOnTheWayBack ? Gesture.PickingUp : Gesture.None;

    /// <summary>After a fight on the way he looks for a new way from where he is.</summary>
    internal override void Start(Soldier soldier) => _walk = null;

    internal override ActionStatus Step(Soldier soldier)
    {
        var isPinned = soldier.Condition.Pressure >= Pressure.Pinned;
        soldier.Stance = isPinned ? Stance.Prone : Stance.Standing;
        var pace = isPinned ? Balance.Default.Movement.CrawlSpeed : Balance.Default.Ammunition.Speed;
        if (!_isOnTheWayBack)
        {
            if (_ticks == 0)
            {
                _walk ??= new Walk(world, soldier, depot);
                if (_walk.IsImpossible) return ActionStatus.Failed;
                if (!_walk.Step(pace)) return ActionStatus.Running;
            }
            soldier.WantedVelocity = Vector2.Zero;
            soldier.Stance = Stance.Kneeling;
            if (++_ticks < World.Ticks(LoadSeconds)) return ActionStatus.Running;
            // Empty by now, or lost: he goes back all the same.
            world.Ammunition.Load(soldier);
            _isOnTheWayBack = true;
            _walk = null;
        }
        if (_walk is null)
        {
            // The others may have moved in the meantime.
            var others = soldier.Squad.Fit.Where(man => man != soldier).ToList();
            var goal = others.Count == 0 || others.Exists(man => Vector2.Distance(man.Position, home) < BesideMetres)
                ? home : others.MinBy(man => Vector2.Distance(man.Position, soldier.Position))!.Position;
            _walk = new Walk(world, soldier, goal);
        }
        if (_walk.IsImpossible) return ActionStatus.Failed;
        if (!_walk.Step(pace)) return ActionStatus.Running;
        soldier.WantedVelocity = Vector2.Zero;
        return ActionStatus.Done;
    }
}
