using System.Numerics;

namespace Bounding.Sim;

/// <summary>Things an order can be meant for, apart from bare ground.</summary>
public enum TargetKind : byte
{
    /// <summary>An enemy in view or suspected.</summary>
    Enemy,

    /// <summary>One of the own men who lies there and for whom somebody can do something.</summary>
    Wounded,

    /// <summary>A building of one's own that is not finished.</summary>
    Construction,

    /// <summary>A main base, of either side.</summary>
    Base,

    /// <summary>The flag of a place to take.</summary>
    Site,
    House,

    /// <summary>A finished hole, trench or row of sandbags.</summary>
    Works,
    LowWall,

    /// <summary>A mission the squads can join. Whoever draws the missions knows where they are and sends the command.</summary>
    Mission,

    /// <summary>One of the own vehicles with room for a squad.</summary>
    Vehicle,

    /// <summary>Wire, a tank trap or a mine of the enemy.</summary>
    Obstacle,

    /// <summary>A trench, an obstacle or another work of one's own that is planned or half done.</summary>
    WorkSite,

    /// <summary>A bridge that has been blown up, or one at which the own engineers have begun something.</summary>
    Bridge,
}

/// <summary>What can be done for a wounded man.</summary>
public enum Help : byte
{
    None,

    /// <summary>To bring him into cover and stop the bleeding.</summary>
    Rescue,

    /// <summary>To treat him on the spot, which only medics can.</summary>
    Treat,

    /// <summary>To bring him to an aid station.</summary>
    Bring,
}

/// <summary>What the player points at. Owner is -1 where nobody has it, or where that does not matter.</summary>
public readonly record struct OrderTarget(TargetKind Kind, Vector2 Place, int Owner = -1);

/// <summary>
/// Turns what the player points at into the commands he most likely means by it. The overlay asks
/// here both for what it announces under the mouse and for what it then sends.
/// </summary>
public static class TargetOrders
{
    internal const float FlagMetres = 3;
    private const float WorksMetres = 1.5f;

    /// <summary>A net is much wider than its pole.</summary>
    private const float NetMetres = 3;
    private const float WallMetres = 1.2f;

    /// <summary>So much of a row of cover around the target tells which way it runs.</summary>
    private const float RowMetres = 6;
    private const float EnemyMatters = 150;
    private const float NextHouseMetres = 40;

    /// <summary>Cells of a room for each man, so that a squad has space to move in it.</summary>
    private const int CellsForMan = 2;

    /// <summary>What lies at a place on the ground, or null for bare ground.</summary>
    public static OrderTarget? At(GameMap map, Snapshot snapshot, Vector2 place)
    {
        if (snapshot.Operation is { } operation)
        {
            foreach (var structure in operation.Structures)
                if (new Vector2(structure.X, structure.Z) is var corner && place == Vector2.Clamp(place, corner, corner + new Vector2(structure.Width, structure.Depth))) return Of(structure);
            foreach (var site in operation.Sites)
                if (Vector2.Distance(site.Position, place) <= FlagMetres) return new OrderTarget(TargetKind.Site, site.Position, site.Owner);
        }
        else
        {
            foreach (var point in map.CapturePoints)
                if (Vector2.Distance(point, place) <= FlagMetres) return new OrderTarget(TargetKind.Site, point);
        }
        if (map.HouseAt(place) is { } house) return new OrderTarget(TargetKind.House, Middle(house));
        foreach (var bridge in map.Bridges)
            if (IsDown(snapshot, bridge) && bridge.DistanceToSpan(place) <= FlagMetres) return new OrderTarget(TargetKind.Bridge, bridge.Centre);
        var planned = snapshot.Planned.Where(work => Vector2.Distance(Middle(work), place) <= (work.Kind == WorkKind.DroneNet ? NetMetres : WorksMetres))
            .OrderBy(work => Vector2.Distance(Middle(work), place)).ToList();
        return planned.Count > 0 ? new OrderTarget(TargetKind.WorkSite, Middle(planned[0])) : Finished(map, snapshot, place);
    }

    /// <summary>Whether a bridge lies in the river, as far as the player knows.</summary>
    public static bool IsDown(Snapshot snapshot, Bridge bridge) =>
        Array.Exists(snapshot.Wrecks, wreck => wreck.Kind == WreckKind.Bridge && wreck.Damage >= 1 && wreck.X == bridge.X && wreck.Z == bridge.Z);

    /// <summary>The finished works and the walls at a place.</summary>
    private static OrderTarget? Finished(GameMap map, Snapshot snapshot, Vector2 place)
    {
        var works = snapshot.Works.Where(work => work.Progress >= 1 && work.Kind != WorkKind.DroneNet && Vector2.Distance(Middle(work), place) <= WorksMetres)
            .OrderBy(work => work.Kind.IsObstacle()).ThenBy(work => Vector2.Distance(Middle(work), place)).ToList();
        if (works.Count > 0) return new OrderTarget(works[0].Kind.IsObstacle() ? TargetKind.Obstacle : TargetKind.Works, Middle(works[0]), works[0].Player);
        var walls = CellsAround(map, place, WallMetres).Where(cell => map[(int)cell.X, (int)cell.Y] == Terrain.LowWall).ToList();
        return walls.Count > 0 ? new OrderTarget(TargetKind.LowWall, walls.MinBy(cell => Vector2.Distance(cell, place))) : null;
    }

    /// <summary>What a building of an operation is as a target. A finished one that is no base is only an obstacle.</summary>
    public static OrderTarget? Of(in StructureState structure)
    {
        var middle = new Vector2(structure.X + structure.Width / 2f, structure.Z + structure.Depth / 2f);
        return structure.Built < 1 ? new OrderTarget(TargetKind.Construction, middle, structure.Player)
            : structure.Kind == StructureKind.Base ? new OrderTarget(TargetKind.Base, middle, structure.Player) : null;
    }

    /// <summary>
    /// Has a work or a building that lies unfinished gone on with: by those of the chosen squads who can, or
    /// else by the nearest one that can and has the least to do. Empty when the player has nobody for it.
    /// </summary>
    /// <param name="own">The squads the player may command.</param>
    public static Command[] GoOn(GameMap map, Snapshot snapshot, int player, IReadOnlyCollection<int> chosen, IReadOnlyCollection<int> own, OrderTarget target)
    {
        var order = new Order(target.Place, null);
        if (Work([.. chosen.Where(own.Contains)]) is { Length: > 0 } meant) return meant;
        var men = snapshot.Soldiers.Where(man => man.Player == player && man is { Wound: < Wound.Severe, IsAboard: false } && man.Details?.Spirit != Spirit.Broken).ToLookup(man => man.SquadId);
        return snapshot.Squads.Where(squad => own.Contains(squad.Id) && men.Contains(squad.Id))
            .OrderBy(Burden).ThenBy(squad => men[squad.Id].Min(man => Vector2.Distance(man.Position, target.Place))).ThenBy(squad => squad.Id)
            .Select(squad => Work([squad.Id])).FirstOrDefault(work => work.Length > 0) ?? [];

        // Only what means work there. Whoever cannot do it would merely go there.
        Command[] Work(int[] squads) => [.. For(map, snapshot, player, squads, target, order).Where(command => target.Kind switch
        {
            TargetKind.WorkSite => command is FortifyCommand,
            TargetKind.Bridge => command is ActCommand,
            _ => command is MoveCommand,
        })];

        // Medics and the crews of heavy weapons dig only when nobody else is free.
        static int Burden(SquadState squad) => (squad.Type is SquadType.Rifle or SquadType.Engineer ? 0 : 2) + (squad.Drill is Drill.Build or Drill.Assault or Drill.Clear or Drill.Flank or Drill.BreakAway ? 2
            : squad.Plan is { Goal: not null } or { Deed: not null } || squad.Next is not null || squad.Drill != Drill.March ? 1 : 0);
    }

    /// <summary>
    /// What these squads are to do with the target, in the manner of the given order. Empty when it
    /// means nothing special to them: then they simply go there.
    /// </summary>
    public static Command[] For(GameMap map, Snapshot snapshot, int player, IReadOnlyCollection<int> squadIds, OrderTarget target, Order order)
    {
        var men = snapshot.Soldiers.Where(man => man.Player == player && man.Wound < Wound.Critical).ToLookup(man => man.SquadId);
        var squads = snapshot.Squads.Where(squad => squad.Player == player && squadIds.Contains(squad.Id) && men.Contains(squad.Id))
            .Select(squad => (squad.Type, Place: new SquadPlace(squad.Id,
                men[squad.Id].Aggregate(Vector2.Zero, (sum, man) => sum + man.Position) / men[squad.Id].Count(), men[squad.Id].Count())))
            .OrderBy(squad => Vector2.Distance(squad.Place.Centre, target.Place)).ThenBy(squad => squad.Place.Id).ToList();
        if (squads.Count == 0) return [];
        int[] all = [.. squads.Select(squad => squad.Place.Id)];
        var there = order with { Target = target.Place };

        switch (target.Kind)
        {
            case TargetKind.Enemy:
                // Drone teams strike from where they are, the others go for him.
                int[] fliers = [.. squads.Where(squad => squad.Type == SquadType.Drone).Select(squad => squad.Place.Id)];
                Command[] strikes = fliers.Length == 0 ? [] : [new ActCommand(fliers, Deed.DroneStrike, target.Place)];
                return !squads.Exists(squad => squad.Type.IsFighting() || squad.Type.Part() == SquadPart.Armour) ? strikes : [new AttackCommand([.. all.Except(fliers)], there), .. strikes];

            case TargetKind.Wounded:
                // One squad is enough, and medics do it best. The others stay at what they are doing. Nobody climbs out of a vehicle for it.
                var helper = squads.OrderBy(squad => squad.Type == SquadType.Medic ? 0 : 1).FirstOrDefault(squad => squad.Type.Part() != SquadPart.Armour);
                if (helper == default) return [];
                var man = snapshot.Soldiers.Where(man => man.Player == player && man.Wound is Wound.Severe or Wound.Critical).MinBy(man => Vector2.Distance(man.Position, target.Place));
                if (HelpFor(man, snapshot, helper.Type == SquadType.Medic) == Help.None) return [];
                return [new ActCommand([helper.Place.Id], Deed.Recover, target.Place)];

            case TargetKind.Construction:
                int[] engineers = [.. squads.Where(squad => squad.Type == SquadType.Engineer).Select(squad => squad.Place.Id)];
                return target.Owner == player && engineers.Length > 0 ? [new MoveCommand(engineers, there)] : [];

            case TargetKind.WorkSite:
                // The number of the plan is not in the target, so the pieces at the place tell it.
                var numbers = snapshot.Planned.Where(work => Middle(work) == target.Place).Select(work => work.Plan).ToHashSet();
                int[] builders = [.. squads.Where(squad => squad.Type.Part() != SquadPart.Armour && !men[squad.Place.Id].Any(man => man.IsAboard)
                    && snapshot.Planned.Any(work => numbers.Contains(work.Plan) && work.Kind.CanBeBuiltBy(squad.Type))).Select(squad => squad.Place.Id)];
                if (builders.Length > 0) return [new FortifyCommand(builders, snapshot.Planned.First(work => Middle(work) == target.Place).Kind, target.Place, target.Place, Joins: true)];
                // Whoever cannot build may still man what is there.
                return Finished(map, snapshot, target.Place) is { } finished ? For(map, snapshot, player, squadIds, finished, order) : [];

            // What the own side has put up stays, unless the player says so on the card.
            case TargetKind.Obstacle:
                int[] clearers = [.. squads.Where(squad => squad.Type == SquadType.Engineer).Select(squad => squad.Place.Id)];
                return target.Owner != player && clearers.Length > 0 ? [new ActCommand(clearers, Deed.Clear, target.Place)] : [];

            case TargetKind.Bridge:
                int[] menders = [.. squads.Where(squad => squad.Type == SquadType.Engineer).Select(squad => squad.Place.Id)];
                var number = map.Bridges.FindIndex(bridge => bridge.Centre == target.Place);
                if (menders.Length == 0 || number < 0) return [];
                if (IsDown(snapshot, map.Bridges[number])) return [new ActCommand(menders, Deed.Mend, target.Place)];
                return Array.Exists(snapshot.Bridges, work => work.Bridge == number && work.Deed == Deed.Demolish) ? [new ActCommand(menders, Deed.Demolish, target.Place)] : [];

            case TargetKind.Base or TargetKind.Site:
                return [new MoveCommand(all, there)];

            case TargetKind.Vehicle:
                // One squad fills it. The others stay at what they are doing.
                var seats = snapshot.Vehicles.Where(vehicle => HasRoom(vehicle, player)).OrderBy(vehicle => Vector2.Distance(vehicle.Position, target.Place))
                    .Select(vehicle => Balance.Default.Vehicles[vehicle.Type].Seats).FirstOrDefault();
                var rider = squads.FirstOrDefault(squad => squad.Type.Part() != SquadPart.Armour && squad.Place.Size <= seats && !men[squad.Place.Id].Any(man => man.IsAboard));
                return rider == default ? [] : [new ActCommand([rider.Place.Id], Deed.Board, target.Place)];

            case TargetKind.House:
                return Occupy(map, snapshot, player, squads, there);

            case TargetKind.Works or TargetKind.LowWall:
                return [new MoveCommand(all, Behind(map, snapshot, player, squads[0].Place.Centre, target, there))];

            default:
                return [];
        }
    }

    /// <summary>Whether a squad can get into this vehicle.</summary>
    public static bool HasRoom(in VehicleState vehicle, int player) =>
        vehicle is { IsWreck: false, Aboard: 0 } && vehicle.Player == player && Balance.Default.Vehicles[vehicle.Type].Seats > 0;

    /// <summary>
    /// As many squads as there is room for go into the house, the others into the nearest houses
    /// around it. Whoever finds none stays beside it, and so do medics and crews as long as others can go.
    /// </summary>
    private static Command[] Occupy(GameMap map, Snapshot snapshot, int player, List<(SquadType Type, SquadPlace Place)> squads, Order order)
    {
        if (map.HouseAt(order.Target) is not { } chosen) return [];
        var houses = new Queue<Building>(map.Buildings
            .Where(house => house == chosen || (house.IsEnterable && Vector2.Distance(Middle(house), order.Target) <= NextHouseMetres))
            .OrderBy(house => house == chosen ? 0 : Vector2.Distance(Middle(house), order.Target)));
        var commands = new List<Command>();
        var outside = new List<SquadPlace>();
        var room = RoomIn(chosen);
        var isEmpty = true;
        foreach (var (type, squad) in squads.OrderBy(squad => squad.Type.IsFighting() ? 0 : 1))
        {
            if ((!type.IsFighting() && commands.Count > 0) || type.Part() == SquadPart.Armour)
            {
                outside.Add(squad);
                continue;
            }
            while (houses.Count > 0 && !isEmpty && room < squad.Size)
            {
                houses.Dequeue();
                if (houses.TryPeek(out var next)) (room, isEmpty) = (RoomIn(next), true);
            }
            if (!houses.TryPeek(out var house))
            {
                outside.Add(squad);
                continue;
            }
            commands.Add(new MoveCommand([squad.Id], order with
            {
                Target = Middle(house),
                Facing = order.Facing ?? ToEnemy(snapshot, player, Middle(house)),
            }));
            room -= squad.Size;
            isEmpty = false;
        }
        if (outside.Count > 0)
        {
            // On the side they come from, a few steps from the wall.
            var middle = outside.Aggregate(Vector2.Zero, (sum, squad) => sum + squad.Centre) / outside.Count;
            var away = middle - order.Target;
            var place = order.Target + (away.Length() < 1 ? Vector2.UnitX : Vector2.Normalize(away)) * (Math.Max(chosen.Width, chosen.Depth) / 2f + 4);
            commands.Add(new MoveCommand([.. outside.Select(squad => squad.Id)], order with { Target = map.Outside(place) }));
        }
        return [.. commands];

        static int RoomIn(Building house) => house.Rooms.Sum(cells => cells.Length) * (house.Stairs is null ? 1 : 2) / CellsForMan;
    }

    /// <summary>Lines the squad up along the cover, on the side away from the enemy or, as long as none is known, on its own side.</summary>
    private static Order Behind(GameMap map, Snapshot snapshot, int player, Vector2 from, OrderTarget target, Order order)
    {
        var works = snapshot.Works.Where(work => work.Progress >= 1 && !work.Kind.IsObstacle() && work.Kind != WorkKind.DroneNet).ToList();
        var isWall = target.Kind == TargetKind.LowWall;
        var isRaised = isWall || works.Any(work => work.Kind == WorkKind.Sandbags && Middle(work) == target.Place);
        var row = isWall ? CellsAround(map, target.Place, RowMetres).Where(cell => map[(int)cell.X, (int)cell.Y] == Terrain.LowWall).ToList()
            : [.. works.Select(Middle).Where(middle => Vector2.Distance(middle, target.Place) <= RowMetres)];
        if (row.Count < 2) return order;

        // The direction in which the cells spread the most.
        float xx = 0, xy = 0, yy = 0;
        foreach (var offset in row.Select(cell => cell - target.Place))
            (xx, xy, yy) = (xx + offset.X * offset.X, xy + offset.X * offset.Y, yy + offset.Y * offset.Y);
        var along = Formations.Direction(MathF.Atan2(2 * xy, xx - yy) / 2);
        var ahead = new Vector2(-along.Y, along.X);
        var towards = order.Facing is { } wanted ? Formations.Direction(wanted)
            : ToEnemy(snapshot, player, target.Place) is { } enemy ? Formations.Direction(enemy) : target.Place - from;
        if (Vector2.Dot(ahead, towards) < 0) ahead = -ahead;
        return order with
        {
            Target = isRaised ? target.Place - ahead : target.Place,
            Facing = order.Facing ?? Formations.Facing(ahead),
            Formation = Formation.Line,
        };
    }

    /// <summary>The direction to the nearest enemy the player knows of, or null when none is near.</summary>
    private static float? ToEnemy(Snapshot snapshot, int player, Vector2 place)
    {
        var enemies = snapshot.Soldiers.Where(man => man.Player != player && man.Wound < Wound.Critical).Select(man => man.Position)
            .Concat(snapshot.Suspicions.Select(suspicion => suspicion.Position))
            .Where(enemy => Vector2.Distance(enemy, place) is > 1 and < EnemyMatters).ToList();
        return enemies.Count == 0 ? null : Formations.Facing(enemies.MinBy(enemy => Vector2.Distance(enemy, place)) - place);
    }

    /// <summary>What a squad, or medics, would do for one of the own men who lies there. Only his owner knows how he is.</summary>
    public static Help HelpFor(in SoldierState man, Snapshot snapshot, bool byMedics)
    {
        if (man is not { Wound: Wound.Severe or Wound.Critical, Details: { } details }) return Help.None;
        var (place, player) = (man.Position, man.Player);
        var stations = (snapshot.Operation?.Structures ?? []).Where(s => s is { Kind: StructureKind.AidStation, Built: >= 1 } && s.Player == player).ToList();
        // At the tent he is in good hands.
        if (stations.Any(s => s.DistanceTo(place) <= Balance.Default.Medical.TentRange)) return Help.None;
        if (man.Wound == Wound.Severe && byMedics) return Help.Treat;
        if (details.IsBleeding) return Help.Rescue;
        return stations.Count > 0 ? Help.Bring : Help.None;
    }

    private static IEnumerable<Vector2> CellsAround(GameMap map, Vector2 place, float radius)
    {
        for (var z = (int)MathF.Floor(place.Y - radius); z <= place.Y + radius; z++)
            for (var x = (int)MathF.Floor(place.X - radius); x <= place.X + radius; x++)
                if (map.Contains(x, z) && Vector2.Distance(new Vector2(x + 0.5f, z + 0.5f), place) <= radius) yield return new Vector2(x + 0.5f, z + 0.5f);
    }

    private static Vector2 Middle(Building house) => new(house.X + house.Width / 2f, house.Z + house.Depth / 2f);
    private static Vector2 Middle(PlannedWork work) => new(work.X + 0.5f, work.Z + 0.5f);
    private static Vector2 Middle(WorkState work) => new(work.X + 0.5f, work.Z + 0.5f);
}
