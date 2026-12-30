using System.Numerics;

namespace Bounding.Sim;

/// <summary>How a defence is set up.</summary>
/// <param name="Waves">With this many waves beaten off the defence is won. 0 goes on until the position falls.</param>
/// <param name="Level">How strong the waves are, see <see cref="DefenceValues.Strengths"/>.</param>
public sealed record DefenceOptions(int Waves = 8, [field: IfMissing(BotLevel.Normal)] BotLevel Level = BotLevel.Normal);

public enum WavePhase : byte
{
    /// <summary>Time to dig in, to treat the wounded and to bring in new squads.</summary>
    Lull,

    /// <summary>A wave is attacking.</summary>
    Assault,
}

/// <summary>
/// How a defence stands. Wave is the one attacking, or the next one during a lull, and Waves how many there will be, 0 without an
/// end. SecondsLeft runs down to the next wave. Axes are the places at the edge of the map where it is expected; not every wave
/// comes only from where the scouts expect it. Fallen, the losses of the attackers, is told when the defence is over.
/// </summary>
public sealed record DefenceState(int Wave, int Waves, WavePhase Phase, float SecondsLeft, Vector2[] Axes, int Fallen);

/// <summary>
/// A position that one side holds against waves of the other. It goes on top of an operation, whose rules for base, supply and
/// new squads stay as they are, but the attackers have no base: they come over the edge of the map. A wave is beaten once most
/// of it is out of action. Whoever is left of it falls back and comes again with the next one, so nobody vanishes.
/// </summary>
internal sealed class Defence
{
    public const int Defender = 0;
    public const int Attacker = 1;

    private const float BorderStep = 20;
    private const float BorderInset = 6;

    /// <summary>Attackers never step onto the map this close to a defender.</summary>
    private const float ClearMetres = 70;

    /// <summary>The road of the defenders stays free of attackers for so many radians to both sides, seen from the position.</summary>
    private const float RoadAngle = 0.9f;

    /// <summary>Two parts of a wave come from directions at least this far apart.</summary>
    private const float ApartAngle = 1.0f;
    private const float FileSpacing = 16;
    private const float RankSpacing = 14;
    private const int FilesPerRank = 4;

    /// <summary>A position as far as this from the edge gives a wave room to form up and does not make it march for ever.</summary>
    private const float ShortWay = 90;
    private const float LongWay = 180;

    private static readonly DefenceValues Rules = Balance.Default.Defence;

    private readonly World _world;
    private readonly DefenceOptions _options;
    private readonly RandomStream _random;
    private readonly Vector2 _position;
    private readonly Vector2[] _entries;

    /// <summary>Obstacles of the defender within this distance of the position count.</summary>
    private const float ObstacleMetres = 90;

    private Vector2[] _axes = [];
    private int _until;
    private int _strengthAtStart;

    public Defence(World world, DefenceOptions options, uint seed, Vector2 position, Vector2? road)
    {
        (_world, _options, _position) = (world, options, position);
        _random = new RandomStream(seed, -7);
        _entries = Entries(road);
        Rest(Rules.FirstLullSeconds);
    }

    /// <summary>The wave that is attacking or comes next, counted from 1.</summary>
    public int Wave { get; private set; } = 1;

    public WavePhase Phase { get; private set; }

    public BotLevel Level => _options.Level;

    /// <summary>Where the next wave is expected to come from first.</summary>
    public Vector2 MainAxis => _axes[0];

    /// <summary>True once the last wave has been beaten off.</summary>
    public bool IsHeld { get; private set; }

    /// <summary>
    /// The site to hold: a village if there is one, in a fair distance from the edges of the map, and on the roads,
    /// or no lorry would ever arrive.
    /// </summary>
    public static IEnumerable<Locality> Positions(GameMap map, IReadOnlyList<Locality> sites) => sites.OrderBy(site =>
    {
        var toEdge = MathF.Min(MathF.Min(site.Position.X, site.Position.Y), MathF.Min(map.Width - site.Position.X, map.Depth - site.Position.Y));
        var kind = site.Kind switch { SiteKind.Village => 0, SiteKind.Town => 15, _ => 60 };
        return kind + 2 * MathF.Max(0, ShortWay - toEdge) + 0.5f * MathF.Max(0, toEdge - LongWay)
            + 0.1f * Vector2.Distance(site.Position, new Vector2(map.Width, map.Depth) / 2);
    });

    public DefenceState Report(int player, bool isOver)
    {
        // The scouts of the defender have found out about the first of the axes only.
        Vector2[] axes = player == Attacker ? _axes : [MainAxis];
        var left = Phase == WavePhase.Lull ? MathF.Max(0, _until - _world.Tick) * Simulation.TickSeconds : 0;
        return new DefenceState(Wave, _options.Waves, Phase, left, axes, isOver ? Fallen() : 0);
    }

    /// <summary>Lets the next wave come at once.</summary>
    public bool Call(int player)
    {
        if (player != Defender || Phase != WavePhase.Lull || _until <= _world.Tick) return false;
        _until = _world.Tick;
        return true;
    }

    /// <summary>Returns the news of this step, if there is any. The operation passes it on.</summary>
    public News? Update(Simulation simulation, bool isBaseInDanger)
    {
        if (Phase == WavePhase.Lull)
        {
            if (_world.Tick < _until) return null;
            Attack(simulation);
            return News.WaveComes;
        }
        var isSpent = Fit(Attacker) <= _strengthAtStart * Rules.BrokenShare;
        if (!isSpent && (_world.Tick < _until || isBaseInDanger)) return null;

        // A wave that hangs on too long is joined by the next one. After the last one that means the enemy has given up.
        // With nobody left to hold the position, it is only a matter of time until they walk in.
        if (!isSpent && IsLast && Fit(Defender) == 0) return null;
        if (IsLast)
        {
            IsHeld = true;
            return News.WaveBeaten;
        }
        Wave++;
        Rest(isSpent ? Rules.LullSeconds : 0);
        return isSpent ? News.WaveBeaten : null;
    }

    private void Rest(float seconds)
    {
        Phase = WavePhase.Lull;
        _until = _world.Tick + World.Ticks(seconds);
        _axes = [.. PickAxes(Wave >= Rules.SecondAxisFrom ? 2 : 1)];
    }

    private void Attack(Simulation simulation)
    {
        Phase = WavePhase.Assault;
        Resupply();
        // Where a defender has walked up to in the meantime nobody comes out of the blue.
        for (var i = 0; i < _axes.Length; i++)
            if (!IsClear(_axes[i])) _axes[i] = _entries.Where(IsClear).DefaultIfEmpty(_axes[i]).MinBy(entry => Vector2.Distance(entry, _axes[i]));

        var squads = Compose();
        for (var i = 0; i < squads.Count; i++)
        {
            // The larger part takes the main axis.
            var axis = _axes.Length > 1 && i % 3 == 2 ? 1 : 0;
            var number = squads.Take(i).Index().Count(other => (_axes.Length > 1 && other.Index % 3 == 2 ? 1 : 0) == axis);
            simulation.AddSquad(Attacker, squads[i], PlaceAt(_axes[axis], number), Formations.Facing(_position - _axes[axis]));
        }
        _strengthAtStart = Fit(Attacker);
        var way = _axes.Max(axis => Vector2.Distance(axis, _position));
        _until = _world.Tick + World.Ticks(Rules.LongestSeconds + way / Balance.Default.Movement.Speeds[Approach.Careful]);
    }

    /// <summary>
    /// The squads of this wave. Its worth grows from wave to wave; what is left of earlier ones counts towards it. Every kind
    /// gets its share, and the heavier ones only come later.
    /// </summary>
    private List<SquadType> Compose()
    {
        var worth = (Rules.FirstWorth + Rules.WorthPerWave * (Wave - 1)) * Rules.Strengths[_options.Level];
        worth = MathF.Min(worth, Rules.MostWorth) - Fit(Attacker);
        var kinds = Rules.Attackers.Where(kind => kind.Value.From <= Wave).ToList();
        var squads = new List<SquadType> { SquadType.Rifle };
        worth -= Rules.Attackers[SquadType.Rifle].Worth;
        // Against a position behind wire and traps engineers come along to open a way.
        if (_world.Works.CountObstacles(Defender, _position, ObstacleMetres) >= Rules.ObstaclesForEngineers
            && !_world.Squads.Any(squad => squad.Player == Attacker && squad.Type == SquadType.Engineer && squad.Fit.Any()))
        {
            squads.Add(SquadType.Engineer);
            worth -= Rules.EngineerWorth;
        }
        while (true)
        {
            var next = kinds.Where(kind => kind.Value.Worth <= worth && squads.Count(type => type == kind.Key) < kind.Value.Most)
                .OrderBy(kind => (squads.Count(type => type == kind.Key) + 0.5f + 0.5f * _random.Next()) / kind.Value.Share).ToList();
            if (next.Count == 0) return squads;
            squads.Add(next[0].Key);
            worth -= next[0].Value.Worth;
        }
    }

    private Vector2 PlaceAt(Vector2 axis, int number)
    {
        var inwards = Formations.Facing(_position - axis);
        // Along the edge, alternately to both sides, and the next rank further in.
        var file = number % FilesPerRank;
        var aside = (file % 2 == 0 ? 1 : -1) * ((file + 1) / 2) * FileSpacing;
        var place = axis + Formations.Right(inwards) * aside + Formations.Direction(inwards) * (number / FilesPerRank * RankSpacing);
        var map = _world.Map;
        place = Vector2.Clamp(place, new Vector2(BorderInset), new Vector2(map.Width - BorderInset, map.Depth - BorderInset));
        return IsOpen(place) ? place : axis;
    }

    /// <summary>Whoever fell back to the edge of the map has been given new ammunition there.</summary>
    private void Resupply()
    {
        foreach (var soldier in _world.Soldiers)
        {
            if (soldier.Squad.Player != Attacker || !soldier.Condition.IsConscious) continue;
            if (Vector2.Distance(soldier.Position, _position) < ClearMetres) continue;
            soldier.Weapon.SpareMagazines = Math.Max(soldier.Weapon.SpareMagazines, soldier.Weapon.Values.SpareMagazines);
            if (soldier.Gear is { } gear) gear.Left = gear.Values.Supply;
        }
    }

    private IEnumerable<Vector2> PickAxes(int count)
    {
        var picked = new List<Vector2>();
        for (var i = 0; i < count; i++)
        {
            var left = _entries.Where(entry => picked.TrueForAll(other => AngleBetween(entry, other) >= ApartAngle)).ToList();
            if (left.Count == 0) break;
            picked.Add(left[Math.Min((int)(_random.Next() * left.Count), left.Count - 1)]);
        }
        return picked;
    }

    /// <summary>The places at the edge of the map from which men can walk to the position, away from the road of the defenders.</summary>
    private Vector2[] Entries(Vector2? road)
    {
        var map = _world.Map;
        float right = map.Width - BorderInset, bottom = map.Depth - BorderInset;
        var places = new List<Vector2>();
        for (var x = BorderStep; x < right; x += BorderStep) places.AddRange([new(x, BorderInset), new(x, bottom)]);
        for (var z = BorderStep; z < bottom; z += BorderStep) places.AddRange([new(BorderInset, z), new(right, z)]);
        var open = places.Where(IsOpen).ToArray();
        var apart = open.Where(place => Vector2.Distance(place, _position) >= ClearMetres && (road is not { } own || AngleBetween(place, own) >= RoadAngle)).ToArray();
        return apart.Length > 0 ? apart : [open.MaxBy(place => Vector2.Distance(place, road ?? _position))];
    }

    private bool IsOpen(Vector2 place)
    {
        var map = _world.Map;
        return map.IsPassable(place) && map.HouseAt(place) is null
            && _world.Squads.Take(1).All(squad => map.AreConnected(map.CellOf(place), map.CellOf(squad.Members[0].Position)));
    }

    private bool IsClear(Vector2 place) => !_world.Soldiers.Any(soldier => soldier.Squad.Player == Defender
        && soldier.Condition.IsConscious && Vector2.Distance(soldier.Position, place) < ClearMetres);

    private float AngleBetween(Vector2 a, Vector2 b) =>
        MathF.Abs(MathF.IEEERemainder(Formations.Facing(a - _position) - Formations.Facing(b - _position), MathF.Tau));

    private bool IsLast => _options.Waves > 0 && Wave >= _options.Waves;

    /// <summary>The men of a player who can still go on.</summary>
    private int Fit(int player) => _world.Soldiers.Count(soldier => soldier.Squad.Player == player
        && soldier.Condition is { Wound: < Wound.Severe, IsConscious: true, Spirit: not Spirit.Broken });

    private int Fallen() => _world.Soldiers.Count(soldier => soldier.Squad.Player == Attacker && !soldier.Condition.IsConscious);
}
