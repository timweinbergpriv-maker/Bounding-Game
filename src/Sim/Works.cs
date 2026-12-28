using System.Numerics;

namespace Bounding.Sim;

/// <summary>What soldiers can build with a spade and sandbags.</summary>
public enum WorkKind : byte
{
    /// <summary>A hole for one man, deep enough to lie in below the ground.</summary>
    Foxhole,

    /// <summary>A stretch of trench to stand and walk in.</summary>
    Trench,

    Sandbags,
}

/// <summary>A piece of work as a player knows it. Progress runs from 0 to 1.</summary>
public readonly record struct WorkState(int X, int Z, WorkKind Kind, float Progress);

/// <summary>
/// Holes, trenches and sandbags: who is building what, how far it is and which side has seen it.
/// Finished work changes the map, so that everything else reckons with it.
/// </summary>
internal sealed class Works(World world)
{
    private const float SightRange = 120;

    private static readonly WorkValues Rules = Balance.Default.Works;

    private readonly SortedDictionary<int, Site> _sites = [];

    private sealed class Site(WorkKind kind, int player)
    {
        public WorkKind Kind { get; set; } = kind;
        public int Player { get; } = player;
        public float Seconds { get; set; }
        public bool IsDone { get; set; }
        public HashSet<int> KnownTo { get; } = [player];
    }

    public static float Depth(WorkKind kind) => kind == WorkKind.Trench ? Rules.TrenchDepth : Rules.FoxholeDepth;

    private static float SecondsFor(WorkKind kind) => kind switch
    {
        WorkKind.Trench => Rules.TrenchSeconds,
        WorkKind.Sandbags => Rules.SandbagSeconds,
        _ => Rules.FoxholeSeconds,
    };

    /// <summary>True where this kind of work is possible and not there yet.</summary>
    public bool IsOpen(int cell, WorkKind kind)
    {
        int x = cell % world.Map.Width, z = cell / world.Map.Width;
        if (_sites.TryGetValue(cell, out var site) && site.IsDone && site.Kind >= kind) return false;
        return kind == WorkKind.Sandbags
            ? world.Map[x, z] is Terrain.Grass or Terrain.Field or Terrain.Road && world.Map.DugAt(x, z) == 0
            : world.Map.CanDig(x, z) && world.Map.DugAt(x, z) < Depth(kind);
    }

    /// <summary>One tick of work by one man. True when the piece is finished.</summary>
    public bool Work(Soldier soldier, int cell, WorkKind kind)
    {
        if (!IsOpen(cell, kind)) return true;
        if (!_sites.TryGetValue(cell, out var site) || site.IsDone || site.Kind != kind)
        {
            // A hole that is there already is that much of the trench.
            var start = site is { IsDone: true, Kind: WorkKind.Foxhole } && kind == WorkKind.Trench
                ? Rules.TrenchSeconds * Rules.FoxholeDepth / Rules.TrenchDepth : 0;
            _sites[cell] = site = new Site(kind, soldier.Squad.Player) { Seconds = start };
        }
        site.Seconds += Simulation.TickSeconds * (soldier.Squad.Type == SquadType.Engineer ? Rules.EngineerSpeed : 1);
        if (site.Seconds < SecondsFor(kind)) return false;

        site.IsDone = true;
        int x = cell % world.Map.Width, z = cell / world.Map.Width;
        if (kind == WorkKind.Sandbags) world.Map.Set(x, z, Terrain.Sandbags);
        else world.Map.Dig(x, z, Depth(kind));
        return true;
    }

    /// <summary>Once a second: whoever has a piece of work in view from now on knows it is there.</summary>
    public void Update()
    {
        if (world.Tick % Simulation.TicksPerSecond != 0) return;
        foreach (var (cell, site) in _sites)
        {
            var place = world.Map.Centre(cell);
            var top = new Vector3(place.X, world.Map.SurfaceAt(place) + 0.3f, place.Y);
            foreach (var soldier in world.Soldiers)
            {
                if (!soldier.Condition.IsConscious || site.KnownTo.Contains(soldier.Squad.Player)) continue;
                if (Vector2.Distance(soldier.Position, place) > SightRange) continue;
                if (world.Visibility(soldier.Eyes, top) > 0.3f) site.KnownTo.Add(soldier.Squad.Player);
            }
        }
    }

    /// <summary>The piece has been blown to bits.</summary>
    public void Remove(int cell) => _sites.Remove(cell);

    public WorkState[] KnownTo(int player) => [.. _sites.Where(pair => pair.Value.KnownTo.Contains(player))
        .Select(pair => new WorkState(pair.Key % world.Map.Width, pair.Key / world.Map.Width, pair.Value.Kind,
            pair.Value.IsDone ? 1 : pair.Value.Seconds / SecondsFor(pair.Value.Kind)))];
}

/// <summary>Digs or stacks at one cell until the piece is finished.</summary>
internal sealed class DigAction(World world, int cell, WorkKind kind)
    : SoldierAction(ActionKind.Dig, kind == WorkKind.Sandbags ? "Stapelt Sandsäcke" : "Gräbt sich ein")
{
    internal int Cell => cell;

    public override Gesture Gesture => Gesture.Digging;

    internal override ActionStatus Step(Soldier soldier)
    {
        soldier.WantedVelocity = Vector2.Zero;
        soldier.Stance = Stance.Kneeling;
        soldier.RaisedTo = null;
        if (!world.Works.Work(soldier, cell, kind)) return ActionStatus.Running;
        soldier.Squad.Tactics.FinishWork(soldier);
        return ActionStatus.Done;
    }
}
