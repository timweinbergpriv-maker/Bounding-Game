using System.Numerics;

namespace Bounding.Sim;

/// <summary>What goes off. Each has its force in balance.json under "destruction".</summary>
public enum Explosive : byte
{
    HandGrenade,

    /// <summary>A heavy artillery shell.</summary>
    Shell,

    /// <summary>What a strike drone carries.</summary>
    DroneCharge,

    /// <summary>From a launcher on the shoulder. Its warhead goes through a wall and off behind it.</summary>
    Rocket,

    /// <summary>From a light mortar.</summary>
    MortarBomb,

    /// <summary>From the gun of a tank. Like a rocket it goes through a wall and off behind it.</summary>
    TankShell,

    /// <summary>Goes off under a man's foot.</summary>
    Mine,

    /// <summary>Goes off under a vehicle.</summary>
    TankMine,

    /// <summary>From the automatic gun of a fighting vehicle. It is small, but many of them follow each other.</summary>
    AutocannonShell,
}

/// <summary>How a house has come through the fighting so far.</summary>
public enum HouseCondition : byte
{
    Intact,

    /// <summary>Windows and tiles are gone. It serves as well as before.</summary>
    Damaged,

    /// <summary>Half of the roof is open. A few more hits bring it down.</summary>
    Shattered,

    /// <summary>A heap of rubble with stumps of wall: low cover, but no house any more.</summary>
    Ruin,
}

public enum WreckKind : byte
{
    /// <summary>A house, named by its first cell. The damage runs from 0 to 1.</summary>
    House,

    /// <summary>A single cell: a hole in a wall, a felled tree, a gap in a hedge.</summary>
    Cell,

    /// <summary>A bridge, named by its first cell. The damage is 1 when it is down and 0 when engineers have mended it.</summary>
    Bridge,
}

/// <summary>Something that has been damaged, as a player last saw it.</summary>
public readonly record struct WreckState(int X, int Z, WreckKind Kind, float Damage);

/// <summary>
/// What explosions do to houses, walls, hedges and trees, and which side has seen it. Every cell
/// wears down by itself until it gives way; a house also adds up everything that hits it and
/// falls in when it is too much.
/// </summary>
internal sealed class Destruction(World world)
{
    private const float SightRange = 250;

    /// <summary>What stands behind something else gets only this share.</summary>
    private const float ShelteredShare = 0.25f;

    /// <summary>A charge that goes off inside also lifts the roof and the floors: so many times its power.</summary>
    private const float InsideFactor = 3;

    private static readonly DestructionValues Rules = Balance.Default.Destruction;

    private readonly SortedDictionary<int, float> _wear = [];
    private readonly SortedDictionary<int, Wreck> _houses = [];
    private readonly SortedDictionary<int, Wreck> _cells = [];

    /// <summary>The bridges that have been down, by their place in the list of the map.</summary>
    [IfMissing] private readonly SortedDictionary<int, Wreck> _bridges = [];

    /// <summary>The tick at which the gun of a tank last hit each house.</summary>
    private readonly SortedDictionary<int, int> _shelled = [];

    /// <summary>True when the gun of a tank has hit the house within so many seconds: whoever is in there knows he is its target.</summary>
    public bool IsShelled(Building house, float seconds)
    {
        var number = world.Map.Buildings.IndexOf(house);
        return number >= 0 && _shelled.TryGetValue(number, out var tick) && world.Tick - tick <= World.Ticks(seconds);
    }

    private sealed class Wreck
    {
        public float Damage { get; set; }

        /// <summary>The damage each side has last seen.</summary>
        public SortedDictionary<int, float> KnownTo { get; } = [];
    }

    /// <summary>Damages whatever stands around the burst. The men have to be dealt with before, while the walls still stand.</summary>
    /// <param name="isUpstairs">It goes off on the upper floor: that costs the house, but tears no holes into the ground floor.</param>
    public void Strike(Vector3 centre, Explosive explosive, bool isUpstairs = false)
    {
        var charge = Rules.Charges[explosive];
        var place = new Vector2(centre.X, centre.Z);
        var strain = new SortedDictionary<int, float>();
        var broken = new List<int>();
        for (var z = (int)(place.Y - charge.Radius); z <= place.Y + charge.Radius; z++)
        {
            for (var x = (int)(place.X - charge.Radius); x <= place.X + charge.Radius; x++)
            {
                if (!world.Map.Contains(x, z) || !Rules.Toughness.TryGetValue(world.Map[x, z], out var toughness)) continue;
                var middle = new Vector2(x + 0.5f, z + 0.5f);
                var distance = Vector2.Distance(middle, place);
                if (distance >= charge.Radius) continue;
                var house = HouseNumber(x, z);
                var share = 1 - distance / charge.Radius;
                var force = charge.Power * share * share * (IsSheltered(centre, middle, distance) ? ShelteredShare : 1);

                if (house < 0 && world.Map[x, z] == Terrain.Building)
                {
                    // The buildings of a base wear down by the rules of the operation. As with the
                    // houses only the outer walls count, though here the map is solid behind them.
                    if (IsOuter(x, z)) world.Operation?.Hit(x, z, force);
                    continue;
                }
                if (house >= 0) strain[house] = strain.GetValueOrDefault(house) + force;
                // A house that cannot be entered has no single walls to break.
                if (house >= 0 && (isUpstairs || !world.Map.Buildings[house].IsEnterable)) continue;
                var cell = world.Map.Index(x, z);
                _wear[cell] = _wear.GetValueOrDefault(cell) + force;
                if (_wear[cell] >= toughness) broken.Add(cell);
            }
        }
        var hit = HouseNumber((int)MathF.Floor(place.X), (int)MathF.Floor(place.Y));
        if (hit >= 0) strain[hit] = strain.GetValueOrDefault(hit) + charge.Power * InsideFactor;
        else world.Operation?.Hit((int)MathF.Floor(place.X), (int)MathF.Floor(place.Y), charge.Power * InsideFactor);

        world.Works.Blow(place, charge);
        foreach (var cell in broken) Break(cell);
        foreach (var (number, force) in strain)
        {
            // One rocket is no reason to give up a house: the launcher has few. A vehicle fires on until nobody is left.
            if (explosive is Explosive.TankShell or Explosive.AutocannonShell) _shelled[number] = world.Tick;
            Strain(number, force);
        }
    }

    /// <summary>Once a second: whoever has a damaged thing in view from now on knows its present state.</summary>
    public void Update()
    {
        if (world.Tick % Simulation.TicksPerSecond != 0) return;
        foreach (var (number, wreck) in _houses)
        {
            var house = world.Map.Buildings[number];
            var middle = new Vector2(house.X + house.Width / 2f, house.Z + house.Depth / 2f);
            var height = house.Condition == HouseCondition.Ruin ? 1.5f : house.Height + 0.5f;
            Look(wreck, new Vector3(middle.X, world.Map.SurfaceAt(middle) + height, middle.Y), house);
        }
        foreach (var (cell, wreck) in _cells)
        {
            int x = cell % world.Map.Width, z = cell / world.Map.Width;
            var place = world.Map.Centre(cell);
            var house = world.Map.HouseAt(x, z);
            var top = 0.7f;
            if (house is not null)
            {
                // Seen from the street, a hole in a wall is known to whoever sees the ground in front of it.
                var (outX, outZ) = house.Outward(x, z);
                place += new Vector2(outX, outZ);
                top = 1;
            }
            Look(wreck, new Vector3(place.X, world.Map.SurfaceAt(place) + top, place.Y), house);
        }
        foreach (var (number, wreck) in _bridges)
        {
            var middle = world.Map.Bridges[number].Centre;
            Look(wreck, new Vector3(middle.X, world.Map.WaterLevel + Bridge.DeckHeight + 1, middle.Y), null);
        }
    }

    /// <summary>Damages a house before the match begins, so that both sides know it no other way.</summary>
    public void Ruin(Building house, float damage)
    {
        var number = world.Map.Buildings.IndexOf(house);
        Strain(number, damage * Rules.HouseStrength * 2 * (house.Width + house.Depth));
        for (var player = 0; player < 2; player++) _houses[number].KnownTo[player] = house.Damage;
    }

    /// <summary>A bridge has fallen or been mended.</summary>
    /// <param name="player">Who knows of it at once, or -1 for both sides: a blast like that nobody misses.</param>
    public void NoteBridge(int number, bool isDown, int player)
    {
        foreach (var cell in world.Map.CellsOfSpan(world.Map.Bridges[number]))
        {
            _wear.Remove(cell);
            _cells.Remove(cell);
        }
        if (!_bridges.TryGetValue(number, out var wreck)) _bridges[number] = wreck = new Wreck();
        wreck.Damage = isDown ? 1 : 0;
        for (var side = 0; side < 2; side++) if (player < 0 || player == side) wreck.KnownTo[side] = wreck.Damage;
    }

    /// <summary>From now on the side knows the present state of everything that is damaged.</summary>
    public void Reveal(int player)
    {
        foreach (var wreck in _houses.Values.Concat(_cells.Values).Concat(_bridges.Values)) wreck.KnownTo[player] = wreck.Damage;
    }

    /// <param name="all">Everything as it is now, whoever has seen it.</param>
    public WreckState[] KnownTo(int player, bool all = false)
    {
        var known = new List<WreckState>();
        // They come first: what has been broken on a mended bridge has to be broken after that.
        foreach (var (number, wreck) in _bridges)
            if ((all ? wreck.Damage : wreck.KnownTo.GetValueOrDefault(player, -1)) is var down and >= 0)
                known.Add(new WreckState(world.Map.Bridges[number].X, world.Map.Bridges[number].Z, WreckKind.Bridge, down));
        foreach (var (number, wreck) in _houses)
            if ((all ? wreck.Damage : wreck.KnownTo.GetValueOrDefault(player, -1)) is var damage and >= 0)
                known.Add(new WreckState(world.Map.Buildings[number].X, world.Map.Buildings[number].Z, WreckKind.House, damage));
        foreach (var (cell, wreck) in _cells)
            if (all || wreck.KnownTo.ContainsKey(player)) known.Add(new WreckState(cell % world.Map.Width, cell / world.Map.Width, WreckKind.Cell, 1));
        return [.. known];
    }

    private void Look(Wreck wreck, Vector3 mark, Building? house)
    {
        foreach (var soldier in world.Soldiers)
        {
            var player = soldier.Squad.Player;
            if (!soldier.Condition.IsConscious || wreck.KnownTo.GetValueOrDefault(player, -1) == wreck.Damage) continue;
            var isInside = house is not null && house.Contains(soldier.Position);
            if (!isInside && Vector2.Distance(soldier.Position, new Vector2(mark.X, mark.Z)) > SightRange) continue;
            if (isInside || world.Visibility(soldier.Eyes, mark) > 0.3f) wreck.KnownTo[player] = wreck.Damage;
        }
    }

    /// <summary>True when something solid stands between the burst and the cell.</summary>
    private bool IsSheltered(Vector3 centre, Vector2 middle, float distance)
    {
        if (distance < 1.5f) return false;
        var target = new Vector3(middle.X, world.Map.SurfaceAt(middle) + 0.5f, middle.Y);
        // The line ends where it enters the cell itself, at most a diagonal before its middle.
        return Trace.Reach(world.Map, centre + Vector3.UnitY * 0.3f, target, () => true) * distance < distance - 0.8f;
    }

    private bool IsOuter(int x, int z) =>
        world.Map[x - 1, z] != Terrain.Building || world.Map[x + 1, z] != Terrain.Building
        || world.Map[x, z - 1] != Terrain.Building || world.Map[x, z + 1] != Terrain.Building;

    /// <summary>The place in the list of the house that stands on the cell, or -1.</summary>
    private int HouseNumber(int x, int z) =>
        world.Map.Buildings.FindIndex(house => house.Condition != HouseCondition.Ruin && house.Contains(x, z));

    /// <summary>
    /// A vehicle drives over the cell: trees, garden walls, hedges and sandbags give way. Returns what it struck, or null
    /// when nothing stood there that it notices.
    /// </summary>
    public Terrain? Crush(int x, int z)
    {
        if (!world.Map.Contains(x, z) || world.Map[x, z] is not (Terrain.Tree or Terrain.LowWall or Terrain.Hedge or Terrain.Sandbags) || world.Map.StopsVehicles(x, z)) return null;
        var struck = world.Map[x, z];
        Break(world.Map.Index(x, z));
        return struck;
    }

    private void Break(int cell)
    {
        int x = cell % world.Map.Width, z = cell / world.Map.Width;
        _wear.Remove(cell);
        if (world.Map[x, z] is Terrain.Sandbags or Terrain.Wire or Terrain.TankTrap)
        {
            // They are drawn as a piece of work, and can be built again.
            world.Works.Remove(cell);
            if (world.Map[x, z] is Terrain.Sandbags or Terrain.Wire or Terrain.TankTrap) world.Map.Set(x, z, Terrain.Grass);
            return;
        }
        world.Map.Wreck(x, z);
        _cells.TryAdd(cell, new Wreck { Damage = 1 });
    }

    private void Strain(int number, float force)
    {
        var house = world.Map.Buildings[number];
        var before = house.Condition;
        house.Damage = MathF.Min(1, house.Damage + force / (Rules.HouseStrength * 2 * (house.Width + house.Depth)));
        if (!_houses.TryGetValue(number, out var wreck)) _houses[number] = wreck = new Wreck();
        wreck.Damage = house.Damage;
        if (house.Condition == before) return;

        var inside = world.Soldiers.Where(soldier => soldier.Condition.IsAlive && house.Contains(soldier.Position)).ToList();
        var squads = world.Squads.Where(squad => inside.Any(soldier => soldier.Squad == squad)
            || (squad.HasDestination && house.Contains(squad.OrderCentre))).ToList();
        if (house.Condition == HouseCondition.Ruin)
        {
            world.Map.Collapse(house);
            foreach (var soldier in world.Soldiers.Where(soldier => house.Contains(soldier.Position))) soldier.ComeDown();
            foreach (var soldier in inside) Bury(soldier);
            foreach (var squad in squads) squad.LosesHouse();
        }
        foreach (var squad in squads.Where(squad => inside.Any(soldier => soldier.Squad == squad)))
        {
            if (house.Condition == HouseCondition.Ruin) world.Report(squad, "Das Haus ist eingestürzt.");
            else if (house.Condition == HouseCondition.Shattered) world.Report(squad, "Das Haus hält nicht mehr lange.");
        }
    }

    /// <summary>What comes down on a man when the house falls in around him.</summary>
    private void Bury(Soldier soldier)
    {
        var roll = soldier.Random.Next();
        var wound = Wound.None;
        foreach (var (kind, chance) in Rules.Buried)
        {
            wound = kind;
            if ((roll -= chance) < 0) break;
        }
        if (roll < 0 && wound > soldier.Condition.Wound) world.Combat.Strike(soldier, wound);
        if (soldier.Condition.IsConscious) soldier.Condition.Suppress(100, fromFlank: false);
    }
}
