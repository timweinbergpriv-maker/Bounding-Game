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

    /// <summary>Squads this close to the place itself go in from where they are. On their way to the meeting place they would only crawl about under fire.</summary>
    private const float InTheFight = 135;

    /// <summary>An attack that has lost this share of its men is called off.</summary>
    private const float MostLosses = 0.6f;
    private const float LongestAttackSeconds = 360;

    /// <summary>It wants this many men, or so many times those known at the place, and waits so long at the meeting place for the last of them.</summary>
    private const float LeastForce = 16;
    private const float Odds = 1.6f;
    private const float LongestGatherSeconds = 75;
    private const float LateShare = 0.7f;

    /// <summary>Guns that are ready this soon are worth waiting for before the squads go in.</summary>
    private const float LongestWaitForGuns = 60;

    /// <summary>What may still be missing for the shells. The lorries bring it while the squads wait.</summary>
    private const float SupplyOnItsWay = 60;

    /// <summary>Own men who are too close to the target get so long to come away from it before the squads go in without the guns.</summary>
    private const float LongestToClear = 25;

    /// <summary>How far it moves the target away from its own men, so that the guns may fire at all.</summary>
    private const float MostAside = 15;

    /// <summary>Whoever is too close to the target is told so often to come back.</summary>
    private const float SecondsBetweenCalls = 20;

    /// <summary>What a squad runs in a second. It sets off so that it is there when the last shells come down.</summary>
    private const float RunSpeed = 3;

    /// <summary>Behind its own shells every squad runs in at once, and is told again so often, since one that was thrown back would stay where it is.</summary>
    private const float SecondsBetweenRushes = 45;
    private const float BesideGoal = 0.5f;
    private const float SecondsBetweenBombs = 25;
    private const float OwnMenFromBombs = 40;

    /// <summary>Squads that come later join an attack under way so many seconds apart, if they bring at least this strength.</summary>
    private const float SecondsBetweenJoins = 40;
    private const float LeastToJoin = 5;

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

    /// <summary>Whether enough men are left for an attack once all other places have their squads.</summary>
    private bool _gathers;
    private int _stageStart;
    private int _joinedAt;
    private int _bombedAt;

    /// <summary>Whether the attack under way runs in behind its own shells instead of working its way forward.</summary>
    private bool _rushes;
    private int _rushedAt;

    /// <summary>Squads that have been told to stay at the meeting place whatever they see, and when.</summary>
    [IfMissing(From = nameof(NobodyHeld))] private readonly Dictionary<int, int> _heldBack = [];
    private Dictionary<int, int> NobodyHeld() => [];

    /// <summary>Since when own men have kept the guns from firing.</summary>
    private int? _blockedSince;
    private int _failures;
    private float _strength;
    [NotSaved] private Exposure? _exposure;
    [NotSaved] private readonly Dictionary<Vector2, float> _held = [];

    private bool CanStorm => Skill.Storms && Math.Min(map.Width, map.Depth) >= LeastMapMetres;
    private bool IsAttacking(Unit unit) => _isUnderWay && _force.Contains(unit.Id);

    /// <summary>Goes for the places of the enemy with all the squads that nothing else needs. Returns the place that is under attack, if there is one.</summary>
    private Vector2? Attack(Snapshot snapshot, OperationState state, List<SiteState> sites, List<Unit> attackers, List<Unit> ready, List<Unit> mortars, Vector2 front, Vector2 enemyHome, List<Command> commands)
    {
        var enemies = Enemies(snapshot);
        if (_isUnderWay)
        {
            var isTaken = sites.Exists(site => site.Position == _aim && site.Owner == player);
            // A place of its own that was lost is worth more than an attack on the enemy base.
            var isCalledBack = _aim == enemyHome && sites.Exists(IsStormed);
            if (isTaken || isCalledBack || attackers.Sum(Strength) < _strength * (1 - MostLosses) || snapshot.Tick - _stageStart > World.Ticks(LongestAttackSeconds))
            {
                _failures = isTaken || isCalledBack ? 0 : _failures + 1;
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
                _blockedSince = null;
                _heldBack.Clear();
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
                var isGathered = isStrong && here.Sum(Strength) >= needed * (isLate ? LateShare : 1) && (here.Count == ready.Count || isLate);
                if (isStrong) Bombard(snapshot, mortars, enemies, commands);
                if (isGathered && !WaitsForGuns(snapshot, state, goal, here, enemies, commands))
                {
                    _force.Clear();
                    foreach (var unit in here) _force.Add(unit.Id);
                    _heldBack.Clear();
                    (_isUnderWay, _stageStart, _joinedAt, _strength) = (true, snapshot.Tick, snapshot.Tick, here.Sum(Strength));
                    (_rushes, _blockedSince) = (state.Artillery.Mission is { IsHeld: false } mission && Vector2.Distance(mission.Target, goal) < HoldMetres, null);
                    int[] ids = [.. _force];
                    if (_rushes) Rush(snapshot, here, commands);
                    else commands.Add(new SetMissionCommand(ids, AttackKey, MissionKind.Attack, [goal], 15));
                    foreach (var id in ids) _goals.Remove(id);
                    ready.RemoveAll(here.Contains);
                }
                else if (isStrong)
                {
                    foreach (var unit in ready) GoToMeeting(snapshot, unit, goal, commands);
                    ready.Clear();
                }
            }
        }
        if (_isUnderWay)
        {
            // Whoever comes later goes in as well, several at a time, since the attack is planned anew for them.
            if (snapshot.Tick - _joinedAt > World.Ticks(SecondsBetweenJoins))
            {
                var fresh = ready.Where(unit => unit.Fit * 2 > Balance.Default.Squads[unit.Type].Size).ToList();
                if (fresh.Count > 0 && fresh.Sum(Strength) >= LeastToJoin)
                {
                    int[] ids = [.. fresh.Select(unit => unit.Id)];
                    if (_rushes) Rush(snapshot, fresh, commands);
                    else commands.Add(new JoinMissionCommand(ids, AttackKey));
                    foreach (var unit in fresh) { _force.Add(unit.Id); _goals.Remove(unit.Id); }
                    (_strength, _joinedAt) = (_strength + fresh.Sum(Strength), snapshot.Tick);
                    ready.RemoveAll(fresh.Contains);
                }
            }
            if (_rushes && snapshot.Tick - _rushedAt > World.Ticks(SecondsBetweenRushes))
            {
                Rush(snapshot, [.. attackers.Where(IsAttacking)], commands);
            }
            Bombard(snapshot, mortars, enemies, commands);
        }
        if (HoldPosition(snapshot, state, ready, enemyHome, commands) is { } holder) ready.Remove(holder);
        foreach (var unit in ready) Send(snapshot, unit, new Order(Place(unit, front)), commands);
        return _isUnderWay ? _aim : null;
    }

    /// <summary>Has the guns fire at the place once the squads are together. True as long as it is too early to set off.</summary>
    private bool WaitsForGuns(Snapshot snapshot, OperationState state, Vector2 goal, List<Unit> force, List<(Vector2 Place, float Strength)> enemies, List<Command> commands)
    {
        var guns = state.Artillery;
        var values = Balance.Default.Artillery;
        if (guns.Mission is { } mission)
        {
            if (Vector2.Distance(mission.Target, goal) >= HoldMetres || mission.Kind != FireKind.Explosive) return false;
            if (mission.IsHeld) return !IsBlockedTooLong(snapshot);
            // They run through the clearance the guns ask for while the last shells are in the air.
            var way = force.Min(unit => Vector2.Distance(unit.Centre, mission.Target)) - values.OwnMenClearance;
            return SecondsOfFire(mission) > way / RunSpeed;
        }
        var cost = values.Calls[FireKind.Explosive].Cost;
        if (guns.ReadyIn > LongestWaitForGuns || state.Supply < cost - SupplyOnItsWay) return false;
        var there = enemies.Where(enemy => Vector2.Distance(enemy.Place, goal) < HoldMetres / 2).Select(enemy => enemy.Place).ToList();
        var target = there.Count == 0 ? goal : there.Aggregate(Vector2.Zero, (sum, place) => sum + place) / there.Count;
        var own = snapshot.Soldiers.Where(man => man.Player == player && man.Wound < Wound.Dead).Select(man => man.Position).ToList();
        if (own.Count > 0)
        {
            var nearest = own.MinBy(man => Vector2.Distance(man, target));
            var missing = OwnMenAway - Vector2.Distance(nearest, target);
            if (missing > MostAside) return !IsBlockedTooLong(snapshot);
            if (missing > 0) target += Formations.Direction(Formations.Facing(target - nearest)) * missing;
        }
        if (FireRules.Check(map, snapshot, player, FireKind.Explosive, target) == FireProblem.OwnMen) return !IsBlockedTooLong(snapshot);
        if (guns.ReadyIn <= 0 && state.Supply >= cost) commands.Add(new FireSupportCommand(FireKind.Explosive, target));
        return true;

        float SecondsOfFire(FireMissionState fire) => fire.Phase == FirePhase.ForEffect
            ? fire.Left * values.SecondsBetweenShells
            : fire.Seconds + values.CorrectSeconds + fire.Left * values.SecondsBetweenShells;
    }

    /// <summary>
    /// Up to the meeting place a squad does as it sees fit. There it stays put, also when it sees the enemy, and whoever has got
    /// too near the place comes back: nobody fires shells at his own men.
    /// </summary>
    private void GoToMeeting(Snapshot snapshot, Unit unit, Vector2 goal, List<Command> commands)
    {
        if (Vector2.Distance(unit.Centre, goal) > InTheFight)
        {
            Send(snapshot, unit, new Order(Place(unit, _meeting)), commands);
            return;
        }
        // From here the way to the meeting place could lead right past the enemy.
        var isTooNear = unit.Men.Min(man => Vector2.Distance(man.Position, goal)) < OwnMenAway;
        if (_heldBack.TryGetValue(unit.Id, out var told) && (!isTooNear || snapshot.Tick - told < World.Ticks(SecondsBetweenCalls))) return;
        _heldBack[unit.Id] = snapshot.Tick;
        _goals.Remove(unit.Id);
        // Under fire a squad comes away in bounds and behind smoke. Simply told to go it would only lie there.
        if (isTooNear) commands.Add(new ActCommand([unit.Id], Deed.BreakAway, unit.Centre));
        else commands.Add(new MoveCommand([unit.Id], new Order(unit.Centre, Formations.Facing(goal - unit.Centre), Freedom: Freedom.Tight)));
    }

    private bool IsBlockedTooLong(Snapshot snapshot)
    {
        _blockedSince ??= snapshot.Tick;
        return snapshot.Tick - _blockedSince > World.Ticks(LongestToClear);
    }

    /// <summary>Every squad runs for its own side of the place, and the machine guns cover them from where they see it.</summary>
    private void Rush(Snapshot snapshot, List<Unit> squads, List<Command> commands)
    {
        _rushedAt = snapshot.Tick;
        foreach (var unit in squads) commands.Add(new AttackCommand([unit.Id], new Order(Vector2.Lerp(_aim!.Value, Place(unit, _aim.Value), BesideGoal)), AttackWay.Storm));
    }

    /// <summary>The mortars drop their bombs on whoever is known to be there, as long as no own men are near.</summary>
    private void Bombard(Snapshot snapshot, List<Unit> mortars, List<(Vector2 Place, float Strength)> enemies, List<Command> commands)
    {
        if (snapshot.Tick < _bombedAt + World.Ticks(SecondsBetweenBombs)) return;
        var own = snapshot.Soldiers.Where(man => man.Player == player && man.Wound < Wound.Dead).Select(man => man.Position).ToList();
        var known = enemies.Where(enemy => Vector2.Distance(enemy.Place, _aim!.Value) < HoldMetres && !own.Exists(man => Vector2.Distance(man, enemy.Place) < OwnMenFromBombs)).ToList();
        if (known.Count == 0 || mortars.Count == 0) return;
        _bombedAt = snapshot.Tick;
        foreach (var crew in mortars) commands.Add(new ActCommand([crew.Id], Deed.Bombard, known.MaxBy(enemy => enemy.Strength).Place));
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
        foreach (var distance in (float[])[85, 100, 115])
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
