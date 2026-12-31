using System.Numerics;

namespace Bounding.Sim;

/// <summary>By what something is seen.</summary>
internal enum Light : byte
{
    /// <summary>With the naked eye, by the light there is.</summary>
    Natural,

    /// <summary>By the warmth of it, through a thermal sight.</summary>
    Thermal,

    /// <summary>It gives light itself, such as a muzzle flash. Darkness does not hide it, only what is in the air.</summary>
    Own,
}

/// <summary>The parts of a running match that soldiers and their actions work with.</summary>
internal sealed class World
{
    public World(GameMap map)
    {
        Map = map;
        _darkness = 3 / map.Conditions.LightSight;
        _thermalDarkness = 3 / map.Conditions.ThermalSight;
        FeelWeather();
        Cover = new CoverMap(map);
        Places = new Places(map);
        Navigation = new Navigation(map);
        Perception = new Perception(this);
        Detours = new Detours(this);
        Combat = new Combat(this);
        Smoke = new Smoke(this);
        Grenades = new Grenades(this);
        Rockets = new Rockets(this);
        Mortars = new Mortars(this);
        Works = new Works(this);
        Destruction = new Destruction(this);
        Exposure = new Exposure(map);
        Net = new Net(this);
        Missions = new Missions(this);
        Drones = new Drones(this);
        Vehicles = new Vehicles(this);
        Hulls = new Hulls(this);
        Bodies = new Bodies(this);
        Lorries = new Lorries(this);
        Ammunition = new Ammunition(this);
        Flares = new Flares(this);
        Crossings = new Crossings(this);
    }

    public GameMap Map { get; }
    [field: NotSaved]
    public CoverMap Cover { get; }
    public Places Places { get; }
    public Navigation Navigation { get; }
    public Perception Perception { get; }
    public Detours Detours { get; }
    public Combat Combat { get; }
    public Smoke Smoke { get; }
    public Grenades Grenades { get; }
    public Rockets Rockets { get; }
    public Mortars Mortars { get; }
    public Works Works { get; }
    public Destruction Destruction { get; }
    [field: NotSaved]
    public Exposure Exposure { get; }
    public Net Net { get; }
    public Missions Missions { get; }
    public Drones Drones { get; }
    public Vehicles Vehicles { get; }
    [field: NotSaved]
    public Hulls Hulls { get; }
    [field: NotSaved]
    public Bodies Bodies { get; }
    [field: NotSaved]
    public Lorries Lorries { get; }

    [field: IfMissing(From = nameof(NoAmmunition))]
    public Ammunition Ammunition { get; }

    private Ammunition NoAmmunition() => new(this);

    [field: IfMissing(From = nameof(NoFlares))]
    public Flares Flares { get; }

    private Flares NoFlares() => new(this);

    [field: IfMissing(From = nameof(NoCrossings))]
    public Crossings Crossings { get; }

    private Crossings NoCrossings() => new(this);

    /// <summary>The rules of an operation, or null in a plain battle.</summary>
    public Operation? Operation { get; set; }

    /// <summary>What a match on the practice ground adds, or null in any other.</summary>
    public Sandbox? Sandbox { get; set; }

    public List<Squad> Squads { get; } = [];
    public List<Soldier> Soldiers { get; } = [];

    /// <summary>What happened during the current tick.</summary>
    public List<SimEvent> Events { get; } = [];

    public int Tick { get; set; }

    private const float SecondsBetweenAnswers = 2;
    private const float SecondsOfSameReport = 10;
    private const int UrgentTurnsPerTick = 8;
    private readonly Dictionary<int, int> _lastAnswers = [];
    private readonly Dictionary<(int Player, string Text), int> _lastReports = [];
    private int _urgentTick = -1;
    private int _urgentTurns;

    [NotSaved] private WeatherState? _felt;
    [NotSaved] private float _airVeil;
    [NotSaved] private readonly float _darkness;
    [NotSaved] private readonly float _thermalDarkness;

    /// <summary>Multiplies the distance at which steps, engines and drones are heard.</summary>
    [field: NotSaved]
    public float Hearing { get; private set; }

    /// <summary>Multiplies the error with which a man places a shot he hears.</summary>
    [field: NotSaved]
    public float ShotError { get; private set; }

    /// <summary>Works out anew what the weather does, if it has changed.</summary>
    public void FeelWeather()
    {
        if (_felt == Map.Weather) return;
        var weather = Map.Weather;
        _felt = weather;
        _airVeil = 3 / Map.Sight;
        Hearing = Map.Conditions.Hearing * weather.Hearing;
        ShotError = weather.ShotError;
    }

    /// <summary>1 for a free view, 0 for none, with everything that stands or drifts in between, the weather and the darkness.</summary>
    public float Visibility(Vector3 from, Vector3 to, Light light = Light.Natural)
    {
        var visibility = Trace.Visibility(Map, from, to);
        return visibility <= 0 ? 0 : visibility * Smoke.Visibility(from, to) * Haze(Vector3.Distance(from, to), light, to);
    }

    /// <summary>
    /// What weather and darkness leave of the view over a distance: a twentieth where sight ends, as meteorologists measure it.
    /// What counts is how dark it is where one looks at, not where one stands.
    /// </summary>
    private float Haze(float distance, Light light, Vector3 to)
    {
        var darkness = light switch { Light.Natural => _darkness, Light.Thermal => _thermalDarkness, _ => 0 };
        if (darkness > 0) darkness = light == Light.Thermal ? MathF.Min(darkness, LitDarkness(to)) : LitDarkness(to);
        var veil = _airVeil + darkness;
        return veil == 0 ? 1 : MathF.Exp(-distance * veil);
    }

    private float LitDarkness(Vector3 place) => _darkness * Flares.DarknessAt(new Vector2(place.X, place.Z));

    /// <summary>True in a house and in a hole in the ground: places nobody leaves to run across the open.</summary>
    public bool IsSheltered(Vector2 place) =>
        Map.HouseAt(place) is not null || Map.DugAt((int)MathF.Floor(place.X), (int)MathF.Floor(place.Y)) >= 0.5f;

    /// <summary>
    /// True for a prepared position towards that side: a window, a hole or trench, or sandbags
    /// right in front. There a man rests his rifle and ducks between his shots.
    /// </summary>
    public bool IsPosition(Vector2 place, Vector2 towards)
    {
        int x = (int)MathF.Floor(place.X), z = (int)MathF.Floor(place.Y);
        if (!Map.Contains(x, z)) return false;
        if (Map.IsPost(x, z) || Map.DugAt(x, z) > 0) return true;
        if (towards.LengthSquared() < 0.0001f) return false;
        var step = Vector2.Normalize(towards);
        int stepX = MathF.Abs(step.X) > 0.38f ? MathF.Sign(step.X) : 0, stepZ = MathF.Abs(step.Y) > 0.38f ? MathF.Sign(step.Y) : 0;
        return Map.Contains(x + stepX, z + stepZ) && Map[x + stepX, z + stepZ] == Terrain.Sandbags;
    }

    /// <summary>
    /// The edge a man at the place fires over when he looks that way: the sill of his window, the
    /// rim of his hole or trench, or sandbags or a low wall right in front of him. Null in the open.
    /// </summary>
    public Edge? EdgeAt(Vector2 place, Vector2 towards)
    {
        int x = (int)MathF.Floor(place.X), z = (int)MathF.Floor(place.Y);
        if (!Map.Contains(x, z) || towards.LengthSquared() < 0.0001f) return null;
        var step = Vector2.Normalize(towards);
        if (Map.IsPost(x, z))
        {
            var (outX, outZ) = Map.OutwardOf(x, z);
            return step.X * outX + step.Y * outZ > 0.38f ? new Edge(Rest.Sill, Building.WindowSill) : null;
        }
        int stepX = MathF.Abs(step.X) > 0.38f ? MathF.Sign(step.X) : 0, stepZ = MathF.Abs(step.Y) > 0.38f ? MathF.Sign(step.Y) : 0;
        // Looking across a corner he has the edge in front of him when it runs on to either side.
        ReadOnlySpan<(int X, int Z)> ahead = stepX != 0 && stepZ != 0 ? [(stepX, stepZ), (stepX, 0), (0, stepZ)] : [(stepX, stepZ)];
        var depth = Map.DugAt(x, z);
        foreach (var (dx, dz) in ahead)
        {
            if (!Map.Contains(x + dx, z + dz)) continue;
            if (Map[x + dx, z + dz] is Terrain.Sandbags or Terrain.LowWall)
                return new Edge(Map[x + dx, z + dz] == Terrain.Sandbags ? Rest.Sandbags : Rest.Wall, Map.ObstacleHeight(x + dx, z + dz) + depth);
            if (depth - Map.DugAt(x + dx, z + dz) >= ShallowestRim) return new Edge(Rest.Rim, depth - Map.DugAt(x + dx, z + dz));
        }
        return null;
    }

    private const float ShallowestRim = 0.3f;

    /// <summary>True right behind sandbags or a low wall. Nobody lies flat there: he could not fire over them, and squatting is as safe.</summary>
    public bool IsBreastwork(Vector2 place, Vector2 towards) => EdgeAt(place, towards) is { Kind: Rest.Sandbags or Rest.Wall };

    /// <summary>The place in the same cell that is right at the sandbags or the wall on that side, or the place itself.</summary>
    public Vector2 Snug(Vector2 place, Vector2 towards) => Map.Snug(place, towards);

    /// <summary>True when a man of the player is close enough to the place to see what lies there.</summary>
    public bool IsNearAnyOf(int player, Vector2 place) => Soldiers.Any(man => man.Squad.Player == player && man.Condition.IsConscious
        && Vector2.Distance(man.Position, place) <= Balance.Default.Operation.KnowRange);

    /// <summary>Whether a man lying at the place is in view of one of the suspected enemies.</summary>
    public bool IsSeenByAny(Vector2 place, IEnumerable<Contact> enemies, bool throughSmoke = false, float lift = 0)
    {
        var target = new Vector3(place.X, Map.HeightAt(place) + lift + 0.8f, place.Y);
        foreach (var enemy in enemies)
        {
            var eyes = new Vector3(enemy.Position.X, Map.HeightAt(enemy.Position) + enemy.Lift + 1.5f, enemy.Position.Y);
            if ((throughSmoke ? Trace.Visibility(Map, eyes, target) : Visibility(eyes, target, enemy.IsArmoured ? Light.Thermal : Light.Natural)) > 0.15f) return true;
        }
        return false;
    }

    /// <summary>
    /// Lets only a few men decide out of turn in the same tick. When a burst startles a whole
    /// platoon, the others react a moment later, which is also how it is.
    /// </summary>
    public bool TakeUrgentTurn()
    {
        if (_urgentTick != Tick) (_urgentTick, _urgentTurns) = (Tick, 0);
        return _urgentTurns++ < UrgentTurnsPerTick;
    }

    public void Say(Soldier speaker, string text) => Events.Add(new CallEvent(speaker.Id, text));

    /// <summary>The leader reports over the radio, to everyone or to another squad. A squad without one is silent.</summary>
    public void Report(Squad squad, string text, Squad? to = null)
    {
        if (squad.Leader is { Condition.IsConscious: true } leader) Events.Add(new RadioEvent(leader.Id, text, to?.Id));
    }

    /// <summary>For what several squads would say at the same moment: the first of them speaks for all.</summary>
    public bool ReportOnce(Squad squad, string text, Squad? to = null)
    {
        var key = (squad.Player, text);
        if (Tick - _lastReports.GetValueOrDefault(key, -100000) < Ticks(SecondsOfSameReport)) return false;
        _lastReports[key] = Tick;
        Report(squad, text, to);
        return true;
    }

    /// <summary>
    /// A squad answers an order. When the player gives many at once, only the first of them does.
    /// </summary>
    public void Acknowledge(Squad squad, string text)
    {
        if (Tick - _lastAnswers.GetValueOrDefault(squad.Player, -100000) < Ticks(SecondsBetweenAnswers)) return;
        _lastAnswers[squad.Player] = Tick;
        Report(squad, text);
    }

    public static int Ticks(float seconds) => (int)MathF.Round(seconds * Simulation.TicksPerSecond);
}
