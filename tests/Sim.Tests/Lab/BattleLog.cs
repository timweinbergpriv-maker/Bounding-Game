using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests.Lab;

/// <summary>
/// Watches a battle from above and counts what the soldiers get wrong. It may read the true
/// state of both sides, which the soldiers themselves never do.
/// </summary>
internal sealed class BattleLog(Simulation simulation, Action? step = null)
{
    /// <summary>An enemy this close and in plain view should not go unnoticed.</summary>
    public const float NearMetres = 20;

    private const int WatchInterval = 5;
    private const float KnownWithin = 12;
    private const float WatchSeconds = WatchInterval * Simulation.TickSeconds;

    private readonly int[] _firstNear = [-1, -1];

    /// <summary>Tick of the first shot of each side, or -1.</summary>
    public int[] FirstShot { get; } = [-1, -1];

    /// <summary>Tick at which the first man of a side knew roughly where an enemy is, or -1.</summary>
    public int[] FirstKnown { get; } = [-1, -1];

    /// <summary>True distance to the nearest enemy at that moment.</summary>
    public float[] KnownAtMetres { get; } = [float.NaN, float.NaN];

    /// <summary>Seconds from the moment an enemy stood near and in plain view until the side fired, or NaN.</summary>
    public float[] NearReaction { get; } = [float.NaN, float.NaN];

    public int[] Shots { get; } = [0, 0];

    /// <summary>Seconds of all men of a side together.</summary>
    public float[] InCombat { get; } = new float[2];

    /// <summary>In a fight, able to act and doing nothing but watching.</summary>
    public float[] Idle { get; } = new float[2];

    /// <summary>An enemy in view and in range, a free line of fire, and still not shooting.</summary>
    public float[] SeesButHolds { get; } = new float[2];

    /// <summary>The same while walking on by order.</summary>
    public float[] SeesButWalks { get; } = new float[2];

    /// <summary>An enemy stands near and in plain view, but the man knows nothing of him.</summary>
    public float[] Unaware { get; } = new float[2];

    /// <summary>All the time men had an enemy near and in plain view.</summary>
    public float[] NearEnemy { get; } = new float[2];

    /// <summary>Why the men who only watched did so, in seconds per reason.</summary>
    public Dictionary<string, float> IdleReasons { get; } = [];

    /// <summary>In a fight with a known enemy, upright and without cover towards him.</summary>
    public float[] Exposed { get; } = new float[2];

    /// <summary>How it looks. Glances: jumps of more than 45 degrees in where a man at rest wants to look.</summary>
    public float[] Glances { get; } = new float[2];

    /// <summary>Seconds of men at rest, to hold the glances against.</summary>
    public float[] AtRest { get; } = new float[2];

    /// <summary>Seconds in a house, and of those lying flat without being pinned or badly wounded.</summary>
    public float[] Indoors { get; } = new float[2];

    public float[] ProneIndoors { get; } = new float[2];

    /// <summary>Seconds on the move, and how often a man turned on his heel within a second.</summary>
    public float[] Moving { get; } = new float[2];

    public float[] Reversals { get; } = new float[2];

    /// <summary>Squad seconds with a destination, and of those more than 60 m off the way from where the order came to where it leads.</summary>
    public float[] Ordered { get; } = new float[2];

    public float[] Astray { get; } = new float[2];

    /// <summary>What the squads that had strayed were doing, in seconds.</summary>
    public Dictionary<string, float> AstrayDrills { get; } = [];

    private readonly Dictionary<int, float> _lastFacing = [];
    private readonly Dictionary<int, Vector2> _lastVelocity = [];

    public int Tick => simulation.Tick;

    public float Seconds(int ticks) => ticks * Simulation.TickSeconds;

    /// <summary>Seconds between the first shot of the fight and the first shot of this side, or NaN.</summary>
    public float ReturnFire(int player)
    {
        if (FirstShot[player] < 0 || FirstShot[1 - player] < 0) return float.NaN;
        return MathF.Max(0, Seconds(FirstShot[player] - FirstShot[1 - player]));
    }

    public int Down(int player) =>
        simulation.Soldiers.Count(s => s.Squad.Player == player && !s.Condition.IsConscious);

    public int Men(int player) => simulation.Soldiers.Count(s => s.Squad.Player == player);

    public void Step()
    {
        (step ?? simulation.Step)();
        foreach (var simEvent in simulation.Events)
        {
            if (simEvent is not ShotEvent shot) continue;
            var player = simulation.Soldiers[shot.SoldierId].Squad.Player;
            Shots[player]++;
            if (FirstShot[player] < 0) FirstShot[player] = simulation.Tick;
            if (_firstNear[player] >= 0 && float.IsNaN(NearReaction[player]))
                NearReaction[player] = Seconds(simulation.Tick - _firstNear[player]);
        }
        WatchLooks();
        if (simulation.Tick % WatchInterval == 0) Watch();
        if (simulation.Tick % Simulation.TicksPerSecond == 0) WatchWays();
    }

    private void WatchLooks()
    {
        foreach (var soldier in simulation.Soldiers)
        {
            if (!soldier.Condition.IsConscious || soldier.Activity != Activity.Idle)
            {
                _lastFacing.Remove(soldier.Id);
                continue;
            }
            var player = soldier.Squad.Player;
            AtRest[player] += Simulation.TickSeconds;
            if (_lastFacing.TryGetValue(soldier.Id, out var before)
                && MathF.Abs(MathF.IEEERemainder(soldier.WantedFacing - before, MathF.Tau)) > MathF.PI / 4) Glances[player]++;
            _lastFacing[soldier.Id] = soldier.WantedFacing;
        }
    }

    private void WatchWays()
    {
        var world = simulation.World;
        foreach (var soldier in simulation.Soldiers)
        {
            if (!soldier.Condition.IsConscious) continue;
            var player = soldier.Squad.Player;
            if (world.Map.HouseAt(soldier.Position) is not null && soldier.Activity == Activity.Idle)
            {
                Indoors[player]++;
                var mustLie = soldier.Condition.Wound >= Wound.Severe || soldier.Condition.Pressure >= Pressure.Pinned;
                if (soldier.Stance == Stance.Prone && !mustLie) ProneIndoors[player]++;
            }
            if (soldier.Velocity.Length() < 0.5f)
            {
                _lastVelocity.Remove(soldier.Id);
                continue;
            }
            Moving[player]++;
            if (_lastVelocity.TryGetValue(soldier.Id, out var before)
                && Vector2.Dot(Vector2.Normalize(before), Vector2.Normalize(soldier.Velocity)) < -0.5f) Reversals[player]++;
            _lastVelocity[soldier.Id] = soldier.Velocity;
        }
        foreach (var squad in simulation.Squads)
        {
            if (!squad.HasDestination || !squad.Fit.Any()) continue;
            Ordered[squad.Player]++;
            Vector2 start = squad.Start, way = squad.OrderCentre - start;
            var along = way.LengthSquared() < 1 ? 0 : Math.Clamp(Vector2.Dot(squad.Centre - start, way) / way.LengthSquared(), 0, 1);
            if (Vector2.Distance(squad.Centre, start + way * along) <= 60) continue;
            Astray[squad.Player]++;
            if (squad.Player != 0) continue;
            var doing = squad.Tactics.Drill + (squad.Tactics.Report is { } report ? ", " + report : "");
            AstrayDrills[doing] = AstrayDrills.GetValueOrDefault(doing) + 1;
        }
    }

    private void Watch()
    {
        var world = simulation.World;
        foreach (var soldier in simulation.Soldiers)
        {
            if (!soldier.Condition.IsConscious) continue;
            var player = soldier.Squad.Player;
            WatchKnowledge(soldier, player);
            WatchNearEnemies(world, soldier, player);
            if (!soldier.Squad.IsInCombat) continue;

            InCombat[player] += WatchSeconds;
            var isAble = soldier.Condition is { Pressure: < Pressure.Pinned, Wound: < Wound.Severe, Spirit: not Spirit.Broken };
            if (!isAble) continue;
            var kind = soldier.Action?.Kind;
            var isWatching = kind is null or ActionKind.Guard or ActionKind.Rest;
            if (isWatching)
            {
                Idle[player] += WatchSeconds;
                if (player == 0) IdleReasons[WhyIdle(world, soldier)] = IdleReasons.GetValueOrDefault(WhyIdle(world, soldier)) + WatchSeconds;
            }

            if (isWatching || kind == ActionKind.FollowOrder)
            {
                var hasTarget = soldier.Weapon.Rounds > 0 && soldier.Knowledge.Contacts.Any(c => c.IsVisible
                    && Vector2.Distance(c.Position, soldier.Position) < soldier.Weapon.Values.Range
                    && world.Combat.FiringHeight(soldier, c.Position, c.Height - 0.12f) is not null);
                if (hasTarget) (isWatching ? SeesButHolds : SeesButWalks)[player] += WatchSeconds;
            }

            var threat = Mind.MostUrgent(soldier.Knowledge.Contacts.Where(c => c.Uncertainty <= KnownWithin).ToList(), soldier.Position);
            if (threat is null || soldier.Stance == Stance.Prone || soldier.Activity != Activity.Idle) continue;
            var protection = world.Cover.Protection(world.Map.CellOf(soldier.Position), threat.Position - soldier.Position, soldier.Stance);
            if (protection < 50) Exposed[player] += WatchSeconds;
        }
    }

    private string WhyIdle(World world, Soldier soldier)
    {
        var inRange = soldier.Knowledge.Contacts
            .Where(c => Vector2.Distance(c.Position, soldier.Position) < soldier.Weapon.Values.Range).ToList();
        if (soldier.Weapon.Rounds == 0) return "Magazin leer";
        if (inRange.Count == 0) return "kennt keinen Gegner";
        var seen = inRange.Where(c => c.IsVisible).ToList();
        if (seen.Count > 0) return seen.Any(c => world.Combat.IsLineFree(soldier, c.Position)) ? "sieht ihn, Gelände im Weg" : "sieht ihn, Eigene im Weg";
        var sure = inRange.Where(c => c.Uncertainty <= KnownWithin).ToList();
        if (sure.Count == 0) return "weiß nur ungefähr, wo er ist";
        var fresh = sure.Where(c => Seconds(simulation.Tick - c.Tick) <= 20).ToList();
        if (fresh.Count == 0) return "lange nichts mehr von ihm gesehen";
        if (!fresh.Any(c => world.Combat.IsLineFree(soldier, c.Position))) return "Eigene im Weg";
        if (!fresh.Any(c => world.Combat.FiringHeight(soldier, c.Position, 1) is not null)) return "kein Schussfeld auf seine Stellung";
        return "könnte seine Stellung beschießen";
    }

    private void WatchKnowledge(Soldier soldier, int player)
    {
        if (FirstKnown[player] >= 0 || !soldier.Knowledge.Contacts.Any(c => c.Uncertainty <= KnownWithin)) return;
        FirstKnown[player] = simulation.Tick;
        KnownAtMetres[player] = simulation.Soldiers
            .Where(e => e.Squad.Player != player && e.Condition.IsConscious)
            .Select(e => Vector2.Distance(e.Position, soldier.Position)).DefaultIfEmpty(float.NaN).Min();
    }

    private void WatchNearEnemies(World world, Soldier soldier, int player)
    {
        foreach (var enemy in simulation.Soldiers)
        {
            if (enemy.Squad.Player == player || !enemy.Condition.IsConscious) continue;
            if (Vector2.Distance(enemy.Position, soldier.Position) > NearMetres) continue;
            if (world.Visibility(soldier.Eyes, enemy.Top) < 0.5f) continue;
            NearEnemy[player] += WatchSeconds;
            if (_firstNear[player] < 0) _firstNear[player] = simulation.Tick;
            if (soldier.Knowledge.About(enemy.Id) is not { Uncertainty: <= 5 }) Unaware[player] += WatchSeconds;
            return;
        }
    }
}
