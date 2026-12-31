using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

/// <summary>Enemies near each other, as the own men know them. Reach is roughly how far around the place they may be.</summary>
public sealed class EnemyGroup
{
    private readonly Gathering _gathering = new();

    /// <summary>Where most of them are.</summary>
    public SimVector Place => _gathering.Place;

    /// <summary>The middle between all of them, which decides who belongs to the group.</summary>
    public SimVector Middle { get; set; }

    public SquadType Type { get; set; }

    /// <summary>False as long as nobody knows what kind of enemy it is.</summary>
    public bool IsTypeKnown { get; set; }

    /// <summary>True if at least one of them is in view and not only suspected.</summary>
    public bool IsSeen { get; set; }

    public float Reach { get; set; }

    public void Gather(ReadOnlySpan<SimVector> enemies) => _gathering.Update(enemies, Simulation.TickSeconds);
}

/// <summary>
/// Puts seen and suspected enemies together by their distance alone. Which squad they really belong
/// to is nothing that the own men could know. Groups last from one snapshot to the next.
/// </summary>
public sealed class EnemyGroups(IGameSession session)
{
    /// <summary>How far an enemy may be from the middle of his group: about the room that a squad takes.</summary>
    private const float GroupMetres = 22;

    private readonly record struct Known(SimVector Position, ContactKind Kind, bool IsMedic, bool IsSeen, float Uncertainty, GearType Gear);

    private sealed class Members(EnemyGroup group, SimVector middle)
    {
        public EnemyGroup Group { get; } = group;
        public SimVector Middle { get; set; } = middle;
        public List<Known> Enemies { get; } = [];
    }

    private Snapshot? _snapshot;
    private List<EnemyGroup> _groups = [];

    public IReadOnlyList<EnemyGroup> Current
    {
        get
        {
            if (!ReferenceEquals(_snapshot, session.Current) && !IsTooSoon()) Update(_snapshot = session.Current);
            return _groups;
        }
    }

    private Snapshot? _next;
    private ulong _nextSince;

    /// <summary>
    /// The picture that shows a new step has enough to do already, so the groups follow in the next one. When every picture shows
    /// another step there is no such next one, and they wait no longer.
    /// </summary>
    private bool IsTooSoon()
    {
        if (_snapshot is null) return false;
        if (ReferenceEquals(_next, session.Current)) return _nextSince == Engine.GetProcessFrames();
        var hasWaited = _next is not null && !ReferenceEquals(_next, _snapshot);
        (_next, _nextSince) = (session.Current, Engine.GetProcessFrames());
        return !hasWaited;
    }

    /// <summary>Somebody who watches both sides sees which men belong together.</summary>
    private readonly Dictionary<int, EnemyGroup> _squads = [];

    private void Update(Snapshot snapshot)
    {
        if (session.SeesAll)
        {
            ShowSquads(snapshot);
            return;
        }
        var groups = _groups.Select(group => new Members(group, group.Middle)).ToList();
        foreach (var enemy in EnemiesIn(snapshot))
        {
            var nearest = groups.MinBy(group => SimVector.DistanceSquared(group.Middle, enemy.Position));
            if (nearest is null || SimVector.Distance(nearest.Middle, enemy.Position) > GroupMetres)
                groups.Add(nearest = new Members(new EnemyGroup(), enemy.Position));
            nearest.Enemies.Add(enemy);
        }
        groups.RemoveAll(group => group.Enemies.Count == 0);
        foreach (var group in groups) group.Middle = MiddleOf(group.Enemies);
        Join(groups);
        foreach (var group in groups) Describe(group);
        _groups = [.. groups.Select(group => group.Group)];
    }

    private void ShowSquads(Snapshot snapshot)
    {
        var armour = snapshot.Vehicles.Where(vehicle => !vehicle.IsWreck).Select(vehicle => vehicle.SquadId).ToHashSet();
        var types = snapshot.Squads.ToDictionary(squad => squad.Id, squad => squad.Type);
        _groups = [];
        foreach (var men in snapshot.Soldiers.Where(man => man.Player != session.Player && man.IsFit && (!man.IsAboard || armour.Contains(man.SquadId))).GroupBy(man => man.SquadId))
        {
            if (!_squads.TryGetValue(men.Key, out var group)) _squads[men.Key] = group = new EnemyGroup { IsTypeKnown = true, IsSeen = true };
            group.Type = types[men.Key];
            group.Gather([.. men.Select(man => man.Position)]);
            group.Middle = group.Place;
            _groups.Add(group);
        }
    }

    private IEnumerable<Known> EnemiesIn(Snapshot snapshot)
    {
        var medics = snapshot.Squads.Where(squad => squad.Type == SquadType.Medic).Select(squad => squad.Id).ToHashSet();
        var armour = snapshot.Vehicles.Where(vehicle => !vehicle.IsWreck).Select(vehicle => vehicle.SquadId).ToHashSet();
        // Of seen enemies only what can be seen of them: their weapons, a launcher and the bag of a medic.
        foreach (var man in snapshot.Soldiers)
            if (man.Player != session.Player && man.IsFit)
                yield return new Known(man.Position, man.IsAboard && armour.Contains(man.SquadId) ? ContactKind.Vehicle : man.Weapon == WeaponType.MachineGun ? ContactKind.MachineGun : ContactKind.Infantry, medics.Contains(man.SquadId), true, 0, man.Gear);
        foreach (var suspicion in snapshot.Suspicions)
            yield return new Known(suspicion.Position, suspicion.Kind, false, false, suspicion.Uncertainty, GearType.None);
    }

    /// <summary>Two groups become one when everybody fits into it. The older one stays.</summary>
    private static void Join(List<Members> groups)
    {
        for (var i = 0; i < groups.Count; i++)
        {
            for (var j = i + 1; j < groups.Count; j++)
            {
                // Everybody within reach of a common middle also means that the two middles are no farther apart than this.
                if (SimVector.Distance(groups[i].Middle, groups[j].Middle) > 2 * GroupMetres) continue;
                List<Known> all = [.. groups[i].Enemies, .. groups[j].Enemies];
                var middle = MiddleOf(all);
                if (all.Exists(enemy => SimVector.Distance(enemy.Position, middle) > GroupMetres)) continue;
                groups[i].Enemies.AddRange(groups[j].Enemies);
                groups[i].Middle = middle;
                groups.RemoveAt(j);
                // The larger group may now take in one that it could not before.
                j = i;
            }
        }
    }

    private static void Describe(Members members)
    {
        var (group, enemies) = (members.Group, members.Enemies);
        group.Middle = members.Middle;
        group.Gather([.. enemies.Select(enemy => enemy.Position)]);
        group.IsSeen = enemies.Exists(enemy => enemy.IsSeen);
        group.IsTypeKnown = enemies.Exists(enemy => enemy.Kind != ContactKind.Unknown);
        // The most dangerous one gives the group its sign.
        group.Type = enemies.Exists(enemy => enemy.Gear == GearType.Cannon) ? SquadType.Tank
            : enemies.Exists(enemy => enemy.Gear == GearType.Autocannon) ? SquadType.FightingVehicle
            : enemies.Exists(enemy => enemy.Gear == GearType.AirGun) ? SquadType.AntiAir
            : enemies.Exists(enemy => enemy.Kind == ContactKind.Vehicle) ? SquadType.Carrier
            : enemies.Exists(enemy => enemy.Kind == ContactKind.MachineGun) ? SquadType.MachineGun
            : enemies.Exists(enemy => enemy.Gear == GearType.Launcher) ? SquadType.AntiTank
            : enemies.Exists(enemy => enemy.Gear == GearType.Mortar) ? SquadType.Mortar
            : enemies.TrueForAll(enemy => enemy.IsMedic) ? SquadType.Medic : SquadType.Rifle;
        group.Reach = Mathf.Min(GroupMetres, enemies.Max(enemy => SimVector.Distance(enemy.Position, group.Place) + enemy.Uncertainty));
    }

    private static SimVector MiddleOf(List<Known> enemies) =>
        enemies.Aggregate(SimVector.Zero, (sum, enemy) => sum + enemy.Position) / enemies.Count;
}
