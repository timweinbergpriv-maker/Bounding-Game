using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// How the computer player uses the ground at the places it holds: squads that wait there move into houses that look
/// towards the enemy, one holds the position in front of an outpost, and a crew with rockets lies in wait beside the road
/// on which vehicles would come.
/// </summary>
public sealed partial class OperationBot
{
    /// <summary>
    /// A house farther than this from the middle of a place is not taken: whoever sits in it does not hold the place, and
    /// lost more sites on large maps than squads in the open.
    /// </summary>
    private const float HouseFromPlace = 20;

    /// <summary>What counts at the base is the distance to its walls, not to its middle.</summary>
    private const float HalfBase = 4;

    /// <summary>A squad that nobody has sent anywhere moves into a house only when no enemy is known this close.</summary>
    private const float QuietMetres = 90;

    /// <summary>What a house has to offer: as much view as from one good window. More than so many windows are of no use to a squad.</summary>
    private const float LeastView = 1;
    private const float MostWindows = 5;

    /// <summary>Whoever is closer to the outpost than this may hold the position in front of it.</summary>
    private const float PositionBefore = 13;

    /// <summary>The crew fires at this stretch of the road, measured from the place it covers, and from so far away.</summary>
    private const float NearestShot = 20;
    private const float FarthestShot = 120;
    private const float LeastRange = 35;
    private const float MostRange = 110;

    /// <summary>It does not go farther than this from the place, so that the others there cover it.</summary>
    private const float AmbushFromPlace = 60;
    private const int AmbushStep = 3;

    /// <summary>From the road so far behind the shot it is not to be seen.</summary>
    private const float SeenFromBehind = 45;

    /// <summary>Two crews do not lie side by side.</summary>
    private const float BetweenAmbushes = 25;

    private const float KneelingEyes = 1.1f;

    /// <summary>Which squad has been sent into which house, by its middle.</summary>
    [IfMissing] private readonly Dictionary<int, Vector2> _lodgers = [];

    /// <summary>Where a crew with rockets lies in wait, the place it covers and the way it looks.</summary>
    private readonly record struct Hideout(Vector2 Place, Vector2 Covers, float Facing);
    [IfMissing] private readonly Dictionary<int, Hideout> _hideouts = [];

    /// <summary>A search that found nothing for this place is not made again.</summary>
    [IfMissing] private readonly HashSet<Vector2> _openGround = [];

    [NotSaved] private Dictionary<Building, float>? _views;

    /// <summary>Squads that are to be at a place of their own take a house there instead of a spot in the open.</summary>
    private void Lodge(Snapshot snapshot, OperationState state, List<Unit> units, Vector2 home, Vector2 enemyHome, List<Command> commands)
    {
        foreach (var id in _lodgers.Keys.Where(id => !units.Exists(unit => unit.Id == id)).ToList()) _lodgers.Remove(id);
        var enemies = Enemies(snapshot);
        // Whoever guards the base does it from a house as well. From farther away he would not hold it.
        var places = state.Sites.Append(new SiteState(home, Rules.BaseRadius, SiteKind.Farm, player, -1, 0, IsLinked: true)).ToArray();
        // The gun has the first choice.
        foreach (var unit in units.Where(unit => unit.Type is SquadType.MachineGun or SquadType.Rifle or SquadType.Marksman)
            .OrderBy(unit => unit.Type == SquadType.MachineGun ? 0 : 1).ThenBy(unit => unit.Number))
        {
            var site = IsAttacking(unit) || _engineers.HasPost(unit.Id) || !_goals.TryGetValue(unit.Id, out var goal) ? null
                : places.Where(site => Vector2.Distance(site.Position, goal) <= Spread + SameGoal
                    && (site.Owner == player || IsLodgedAt(unit, site) || (site.Owner < 0 && Held(enemies, site.Position) == 0))).Select(site => (SiteState?)site).FirstOrDefault();
            if (site is not { } held)
            {
                _lodgers.Remove(unit.Id);
                continue;
            }
            var index = commands.FindIndex(command => command is MoveCommand && command.SquadIds is [var id] && id == unit.Id);
            if (_lodgers.TryGetValue(unit.Id, out var lodging))
            {
                if (map.HouseAt(lodging) is { IsEnterable: true } && Vector2.Distance(lodging, held.Position) <= held.Radius + HalfBase)
                {
                    if (index < 0) continue;
                    // The order is repeated because the house is not where the squad was sent.
                    commands.RemoveAt(index);
                    if (Vector2.Distance(unit.Centre, lodging) > SameGoal) commands.Add(IntoHouse(unit, lodging));
                    continue;
                }
                _lodgers.Remove(unit.Id);
            }
            if (index < 0)
            {
                // Without an order it only gets up for it when it is there and nobody disturbs it.
                var isQuiet = !enemies.Exists(enemy => Vector2.Distance(enemy.Place, unit.Centre) < QuietMetres);
                if (!isQuiet || Vector2.Distance(unit.Centre, held.Position) > held.Radius || snapshot.Squads.First(squad => squad.Id == unit.Id).Drill != Drill.March) continue;
            }
            var ahead = Vector2.Normalize(enemyHome - held.Position);
            var house = map.Buildings
                .Where(house => house.IsEnterable && Vector2.Distance(Middle(house), held.Position) <= (held.Position == home ? held.Radius + HalfBase : HouseFromPlace)
                    && !_lodgers.ContainsValue(Middle(house)) && !enemies.Exists(enemy => house.Contains(enemy.Place)))
                .Select(house => (House: house, View: ViewFrom(house, ahead)))
                .Where(pair => pair.View >= LeastView)
                .OrderByDescending(pair => pair.View - Vector2.Distance(Middle(pair.House), held.Position) / HouseFromPlace)
                .Select(pair => pair.House).FirstOrDefault();
            if (house is null) continue;
            if (index >= 0) commands.RemoveAt(index);
            _lodgers[unit.Id] = Middle(house);
            commands.Add(IntoHouse(unit, Middle(house)));
        }

        bool IsLodgedAt(Unit unit, SiteState site) => _lodgers.TryGetValue(unit.Id, out var house) && Vector2.Distance(house, site.Position) <= site.Radius;
        MoveCommand IntoHouse(Unit unit, Vector2 house) => new([unit.Id], new Order(house, Formations.Facing(enemyHome - house), Approach: Haste(snapshot, unit, house)));
    }

    private static Vector2 Middle(Building house) => new(house.X + house.Width / 2f, house.Z + house.Depth / 2f);

    /// <summary>How much of the ground on the side of the enemy its windows, or the parapet of its roof, overlook: one for every window with a free view.</summary>
    private float ViewFrom(Building house, Vector2 ahead)
    {
        if (_views is null)
        {
            _views = [];
            map.Changed += (_, _) => _views.Clear();
        }
        if (_views.TryGetValue(house, out var known)) return known;
        var view = 0f;
        foreach (var opening in house.Openings)
        {
            var (x, z) = house.Outward(opening.X, opening.Z);
            var outward = new Vector2(x, z);
            if (opening.Kind != OpeningKind.Window || Vector2.Dot(outward, ahead) <= 0.5f) continue;
            var eyes = new Vector3(opening.X + 0.5f + x, house.Floor + opening.Storey * Building.StoreyHeight + 1.4f, opening.Z + 0.5f + z);
            var seen = 0f;
            foreach (var angle in (float[])[-0.4f, 0, 0.4f])
                foreach (var metres in (float[])[25, 50, 80])
                {
                    var place = new Vector2(eyes.X, eyes.Z) + Formations.Direction(Formations.Facing(outward) + angle) * metres;
                    if (map.Contains((int)place.X, (int)place.Y)) seen += Trace.Visibility(map, eyes, new Vector3(place.X, map.HeightAt(place) + KneelingEyes, place.Y)) / 9;
                }
            view += seen;
        }
        return _views[house] = MathF.Min(view, MostWindows);
    }

    /// <summary>One of the squads that wait takes the position in front of an outpost. Returns it, so that it is left alone.</summary>
    private Unit? HoldPosition(Snapshot snapshot, OperationState state, List<Unit> waiting, Vector2 enemyHome, List<Command> commands)
    {
        if (!Skill.UsesGround || waiting.Count < 2) return null;
        foreach (var outpost in state.Structures.Where(structure => structure.Player == player && structure is { Kind: StructureKind.Outpost, Built: >= 1 }).OrderBy(structure => Vector2.Distance(Middle(structure), enemyHome)))
        {
            var middle = Middle(outpost);
            if (EngineerBot.Roofs(snapshot, player, middle) == 0) continue;
            var place = middle + Vector2.Normalize(enemyHome - middle) * PositionBefore;
            var squads = waiting.Where(unit => unit.Type == SquadType.Rifle).ToList();
            if (squads.Count == 0) return null;
            var squad = squads.MinBy(unit => Vector2.Distance(unit.Centre, place) - (IsGoal(unit, place) ? 40 : 0));
            Send(snapshot, squad, new Order(place), commands);
            return squad;
        }
        return null;
    }

    /// <summary>Crews with rockets lie in wait where the road from the enemy comes to the foremost place. The others go on being squads like any other.</summary>
    private void LieInWait(Snapshot snapshot, List<Unit> free, Vector2 front, Vector2 enemyHome, List<Command> commands)
    {
        foreach (var id in _hideouts.Keys.Where(id => !free.Exists(unit => unit.Id == id)).ToList()) _hideouts.Remove(id);
        if (!Skill.UsesGround || !_hasMetVehicles) return;
        foreach (var crew in free.Where(unit => unit.Type == SquadType.AntiTank).ToList())
        {
            if (!_hideouts.TryGetValue(crew.Id, out var hideout) || hideout.Covers != front)
            {
                _hideouts.Remove(crew.Id);
                if (_openGround.Contains(front)) continue;
                if (FindHideout(front, enemyHome, [.. _hideouts.Values.Select(other => other.Place)]) is not { } found)
                {
                    if (_hideouts.Count == 0) _openGround.Add(front);
                    continue;
                }
                _hideouts[crew.Id] = hideout = found;
            }
            Send(snapshot, crew, new Order(hideout.Place, hideout.Facing, Approach: Haste(snapshot, crew, hideout.Place)), commands, within: SameGoal);
            free.Remove(crew);
        }
    }

    /// <summary>
    /// A place beside the road with something solid in front, from which a rocket strikes a vehicle in the side, and which is
    /// not in view from where the vehicle comes.
    /// </summary>
    private Hideout? FindHideout(Vector2 front, Vector2 enemyHome, List<Vector2> others)
    {
        _roads ??= SupplyRoads.Of(map);
        var before = _roads.WaysFrom(_roads.NearestTo(enemyHome));
        var point = _roads.NearestTo(front);
        if (point < 0 || before[point] < 0) return null;
        var way = new List<Vector2>();
        for (var metres = 0f; metres < FarthestShot + SeenFromBehind && before[point] != point; point = before[point])
        {
            way.Add(_roads.Points[point]);
            metres += Vector2.Distance(_roads.Points[point], _roads.Points[before[point]]);
        }
        Hideout? best = null;
        var most = float.MinValue;
        var last = new Vector2(float.MinValue);
        for (var i = 0; i < way.Count - 1; i++)
        {
            var shot = way[i];
            if (Vector2.Distance(shot, front) is < NearestShot or > FarthestShot || Vector2.Distance(shot, last) < 12) continue;
            last = shot;
            var course = Vector2.Normalize(way[i + 1] - shot);
            var behind = way.Skip(i).FirstOrDefault(place => Vector2.Distance(place, shot) >= SeenFromBehind, way[^1]);
            for (var z = -AmbushFromPlace; z <= AmbushFromPlace; z += AmbushStep)
                for (var x = -AmbushFromPlace; x <= AmbushFromPlace; x += AmbushStep)
                {
                    var place = new Vector2(MathF.Floor(front.X + x) + 0.5f, MathF.Floor(front.Y + z) + 0.5f);
                    var range = Vector2.Distance(place, shot);
                    if (range is < LeastRange or > MostRange || Vector2.Distance(place, front) > AmbushFromPlace || !map.Contains((int)place.X, (int)place.Y)
                        || !map.IsPassable(place) || map.TerrainAt(place) == Terrain.Road || map.HouseAt(place) is not null || others.Exists(other => Vector2.Distance(other, place) < BetweenAmbushes)) continue;
                    var towards = (shot - place) / range;
                    var cover = CoverAt(place, towards);
                    var side = MathF.Abs(towards.X * course.Y - towards.Y * course.X);
                    // Whoever lies on the side of the enemy is found first.
                    var points = cover + side - Vector2.Distance(place, front) / AmbushFromPlace - MathF.Max(0, Vector2.Dot(place - front, Vector2.Normalize(enemyHome - front))) / AmbushFromPlace;
                    if (cover < 0.3f || points <= most || !map.AreConnected(map.CellOf(place), map.CellOf(front))) continue;
                    if (Sight(place, shot) < 0.7f) continue;
                    points -= Sight(place, behind);
                    if (points > most) (best, most) = (new(place, front, Formations.Facing(towards)), points);
                }
        }
        return best;

        float Sight(Vector2 from, Vector2 to) => Trace.Visibility(map, new Vector3(from.X, map.HeightAt(from) + KneelingEyes, from.Y), new Vector3(to.X, map.HeightAt(to) + 1.5f, to.Y));

        // What stands within two steps in front of a man who kneels, as a share of his height.
        float CoverAt(Vector2 place, Vector2 towards)
        {
            var most = 0f;
            for (var step = 1; step <= 2; step++)
            {
                var ahead = place + towards * step;
                if (!map.Contains((int)ahead.X, (int)ahead.Y) || GameMap.Values(map.TerrainAt(ahead)).Material is not (ObstacleMaterial.Stone or ObstacleMaterial.Brick or ObstacleMaterial.Earth or ObstacleMaterial.Wood)) continue;
                most = MathF.Max(most, Math.Clamp(map.CoverHeight((int)ahead.X, (int)ahead.Y) / KneelingEyes, 0, 1) * (step == 1 ? 1 : 0.7f));
            }
            return most;
        }
    }
}
