using System.Numerics;

namespace Bounding.Sim;

/// <summary>How the computer player attacks: it brings its squads together out of sight, beside the place it wants, and sends them in as one.</summary>
public sealed partial class OperationBot
{
    private const int AttackKey = 1;

    /// <summary>Enemies within this distance of a place count as holding it.</summary>
    private const float HoldMetres = 60;

    /// <summary>Squads this close to the meeting place have arrived.</summary>
    private const float GatheredMetres = 30;

    /// <summary>Squads this close to the place itself are in the fight for it.</summary>
    private const float InTheFight = 85;

    /// <summary>An attack that has lost this share of its men is called off.</summary>
    private const float MostLosses = 0.6f;
    private const float LongestAttackSeconds = 360;

    /// <summary>It wants this many men, or so many times those known at the place, and waits so long at the meeting place for the last of them.</summary>
    private const float LeastForce = 16;
    private const float Odds = 1.6f;
    private const float LongestGatherSeconds = 75;
    private const float LateShare = 0.7f;

    /// <summary>With fewer enemies known at it a site is taken in passing. A machine gun counts for three.</summary>
    private const float FewestHeld = 3;

    /// <summary>On a smaller map there is no room to come together out of sight, and whoever waits loses the sites.</summary>
    private const int LeastMapMetres = 300;

    /// <summary>What coming from the side is worth against being seen (2) and a way that is longer by so many times 120 m.</summary>
    private const float FlankWorth = 0.8f;

    [IfMissing(From = nameof(NoForce))] private readonly HashSet<int> _force = [];
    private HashSet<int> NoForce() => [];
    private Vector2? _aim;
    private Vector2 _meeting;
    private bool _isUnderWay;
    private int _stageStart;
    private int _failures;
    private float _strength;
    [NotSaved] private Exposure? _exposure;
    [NotSaved] private readonly Dictionary<Vector2, float> _held = [];

    private bool CanStorm => Skill.Storms && Math.Min(map.Width, map.Depth) >= LeastMapMetres;
    private bool IsAttacking(Unit unit) => _isUnderWay && _force.Contains(unit.Id);

    /// <summary>Goes for the places of the enemy with all the squads that nothing else needs. Returns the place that is under attack, if there is one.</summary>
    private Vector2? Attack(Snapshot snapshot, List<SiteState> sites, List<Unit> attackers, List<Unit> ready, List<Unit> mortars, Vector2 front, Vector2 enemyHome, List<Command> commands)
    {
        var enemies = Enemies(snapshot);
        if (_isUnderWay)
        {
            var isTaken = sites.Exists(site => site.Position == _aim && site.Owner == player);
            if (isTaken || attackers.Sum(Strength) < _strength * (1 - MostLosses) || snapshot.Tick - _stageStart > World.Ticks(LongestAttackSeconds))
            {
                _failures = isTaken ? 0 : _failures + 1;
                BreakOff(commands);
                ready = [.. ready, .. attackers];
            }
        }
        if (!_isUnderWay)
        {
            var aim = sites.Where(IsStormed).Select(site => (Vector2?)site.Position)
                .MinBy(place => Vector2.Distance(place!.Value, front) + 6 * Held(enemies, place.Value) - (place == _aim ? 40 : 0))
                ?? (_attacks ? enemyHome : null);
            if (aim is null) _aim = null;
            else if (aim != _aim)
            {
                (_aim, _stageStart) = (aim, snapshot.Tick);
                _meeting = Meeting(aim.Value, front, enemies);
            }
            if (_aim is { } goal)
            {
                var needed = MathF.Max(LeastForce, Odds * Held(enemies, goal));
                // It waits at its own front until it is strong enough, and only then moves up.
                var isStrong = ready.Sum(Strength) >= needed;
                if (!isStrong) _stageStart = snapshot.Tick;
                // Whoever got into the fight for the place on his way there goes in with the others, or he would lie in front of it for minutes.
                var here = ready.Where(unit => Vector2.Distance(unit.Centre, _meeting) < GatheredMetres || Vector2.Distance(unit.Centre, goal) < InTheFight).ToList();
                var isLate = snapshot.Tick - _stageStart > World.Ticks(LongestGatherSeconds);
                if (isStrong && here.Sum(Strength) >= needed * (isLate ? LateShare : 1) && (here.Count == ready.Count || isLate))
                {
                    _force.Clear();
                    foreach (var unit in here) _force.Add(unit.Id);
                    (_isUnderWay, _stageStart, _strength) = (true, snapshot.Tick, here.Sum(Strength));
                    int[] ids = [.. _force];
                    commands.Add(new SetMissionCommand(ids, AttackKey, MissionKind.Attack, [goal], 15));
                    foreach (var id in ids) _goals.Remove(id);
                    ready.RemoveAll(here.Contains);
                }
                else if (isStrong)
                {
                    foreach (var unit in ready) Send(snapshot, unit, new Order(Place(unit, _meeting)), commands);
                    ready.Clear();
                }
            }
        }
        if (_isUnderWay)
        {
            // The mortars drop their bombs on whoever is known to be there before the squads arrive.
            var known = enemies.Where(enemy => Vector2.Distance(enemy.Place, _aim!.Value) < HoldMetres).ToList();
            if (known.Count > 0 && snapshot.Tick - _stageStart < World.Ticks(40))
                foreach (var crew in mortars) commands.Add(new ActCommand([crew.Id], Deed.Bombard, known.MaxBy(enemy => enemy.Strength).Place));
        }
        foreach (var unit in ready) Send(snapshot, unit, new Order(Place(unit, front)), commands);
        return _isUnderWay ? _aim : null;
    }

    private void BreakOff(List<Command> commands)
    {
        if (_isUnderWay) commands.Add(new RemoveMissionCommand(AttackKey));
        (_isUnderWay, _aim) = (false, null);
        _force.Clear();
    }

    /// <summary>Where to come together: out of sight of the goal and to the side of the straight way to it.</summary>
    private Vector2 Meeting(Vector2 aim, Vector2 front, List<(Vector2 Place, float Strength)> enemies)
    {
        _exposure ??= new Exposure(map);
        var back = Formations.Facing(front - aim + new Vector2(0.01f, 0));
        var watchers = enemies.Select(enemy => enemy.Place).Where(place => Vector2.Distance(place, aim) < 2 * HoldMetres).Take(6).Append(aim).ToList();
        var best = front;
        var most = float.MinValue;
        foreach (var distance in (float[])[70, 90, 110])
        {
            foreach (var degrees in (float[])[0, 30, -30, 55, -55, 80, -80])
            {
                var place = aim + Formations.Direction(back + float.DegreesToRadians(degrees)) * distance;
                if (place.X < 8 || place.Y < 8 || place.X > map.Width - 8 || place.Y > map.Depth - 8) continue;
                if (!map.IsPassable(place) || !map.AreConnected(map.CellOf(place), map.CellOf(front))) continue;
                var points = -2 * _exposure.At(place, watchers) - 2 * SeenOnTheWay(place) - Vector2.Distance(place, front) / 120 + MathF.Min(MathF.Abs(degrees), 55) / 55 * FlankWorth;
                // After a failure it comes from the other side.
                if (_failures % 2 == 1) points += MathF.Sign(degrees) * 0.5f;
                if (points > most) (best, most) = (place, points);
            }
        }
        return best;

        // Counted as if they went straight there.
        float SeenOnTheWay(Vector2 place) => Enumerable.Range(1, 4).Average(step => _exposure.At(Vector2.Lerp(front, place, step / 5f), watchers));
    }

    private static float Held(List<(Vector2 Place, float Strength)> enemies, Vector2 place) =>
        enemies.Where(enemy => Vector2.Distance(enemy.Place, place) < HoldMetres).Sum(enemy => enemy.Strength);

    /// <summary>What it knows of the enemy: those in view, and where others are suspected.</summary>
    private List<(Vector2 Place, float Strength)> Enemies(Snapshot snapshot) =>
    [
        .. snapshot.Soldiers.Where(man => man.Player != player && man.Wound < Wound.Critical && !man.IsAboard)
            .Select(man => (man.Position, man.Weapon == WeaponType.MachineGun ? 3f : 1f)),
        .. snapshot.Suspicions.Select(suspicion => (suspicion.Position, suspicion.Kind == ContactKind.MachineGun ? 3f : 1f)),
    ];

    private static float Strength(Unit unit) => unit.Fit + (unit.Type == SquadType.MachineGun ? 2 : 0);
}
