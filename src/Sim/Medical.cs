using System.Numerics;

namespace Bounding.Sim;

/// <summary>What a wounded man needs from a comrade next.</summary>
internal enum Care : byte
{
    None,

    /// <summary>A bandage, which anyone can put on. It stops the bleeding, and for a light wound it is all there is to do.</summary>
    Bandage,

    /// <summary>A medic who treats him where he lies.</summary>
    Medic,

    /// <summary>The way to an aid station. He is stable, but nobody can do more for him out here.</summary>
    Station,
}

/// <summary>
/// The aid stations of an operation: their stretchers, the wounded they treat, and the way of the
/// treated back to their squads.
/// </summary>
internal sealed class Medical(World world, List<Structure> structures)
{
    /// <summary>He has found his squad again.</summary>
    private const float BackMetres = 15;
    private const float FollowMetres = 15;
    private const float ApartMetres = 1.3f;

    private static readonly MedicalValues Rules = Balance.Default.Medical;

    private readonly Dictionary<int, float> _treated = [];
    private readonly Dictionary<int, float> _stock = [];
    private int _made;

    public List<Stretcher> Stretchers { get; } = [];

    public bool IsServing(Structure structure) =>
        structure is { Kind: StructureKind.AidStation, IsDone: true } && structures.Contains(structure);

    /// <summary>The nearest aid station of his side, or null when there is none he could be brought to.</summary>
    public Structure? StationFor(Soldier man) => structures
        .Where(structure => structure.Player == man.Squad.Player && IsServing(structure))
        .Where(structure => world.Map.AreConnected(world.Map.CellOf(man.WayOut), world.Map.CellOf(PlaceAt(structure, man.Position))))
        .MinBy(structure => structure.DistanceTo(man.Position));

    /// <summary>True while he lies at a tent, where the men of the station look after him.</summary>
    public bool IsAtStation(Soldier man) => structures.Any(structure =>
        structure.Player == man.Squad.Player && IsServing(structure) && structure.DistanceTo(man.Position) <= Rules.TentRange);

    /// <summary>A free place in front of the tent on the side somebody comes from, apart from those who lie there already.</summary>
    public Vector2 PlaceAt(Structure station, Vector2 from)
    {
        var map = world.Map;
        var towards = Formations.Facing(from - station.Centre + new Vector2(0.001f, 0));
        var fallback = station.Outside(from, 2);
        for (var step = 0; step < 16; step++)
        {
            // First straight ahead, then further and further round to both sides.
            var angle = towards + (step + 1) / 2 * (step % 2 == 0 ? 1 : -1) * MathF.Tau / 16;
            var place = station.Outside(station.Centre + Formations.Direction(angle) * 50, 2);
            if (!map.IsPassable(place) || !map.AreConnected(map.CellOf(place), map.CellOf(from))) continue;
            if (!world.Soldiers.Any(other => NeedsCare(other) && Vector2.Distance(other.Position, place) < ApartMetres)) return place;
            if (!map.IsPassable(fallback)) fallback = place;
        }
        return fallback;
    }

    /// <summary>
    /// The stretcher that is soonest at the wounded man when somebody fetches it from here, or null.
    /// Medics use their own.
    /// </summary>
    public Stretcher? StretcherFor(Squad squad, Soldier patient)
    {
        var free = Stretchers.Where(stretcher => stretcher.Player == squad.Player && stretcher.Run is null
            && (stretcher.Patient is null || stretcher.Patient == patient) && (stretcher.Keeper is null || stretcher.Keeper == squad)).ToList();
        return free.Find(stretcher => stretcher.Patient == patient) ?? free.Find(stretcher => stretcher.Keeper == squad)
            ?? free.MinBy(stretcher => Detour(squad, stretcher, patient));
    }

    private static float Detour(Squad squad, Stretcher stretcher, Soldier patient) =>
        Vector2.Distance(squad.Centre, stretcher.Position) + Vector2.Distance(stretcher.Position, patient.Position);

    /// <summary>Whether fetching the stretcher first still gets him to the tent sooner than one man who drags him.</summary>
    public static bool IsWorthFetching(Squad squad, Stretcher stretcher, Soldier patient, Structure station)
    {
        if (stretcher.Keeper == squad || stretcher.Patient == patient) return true;
        var way = station.DistanceTo(patient.Position);
        return Detour(squad, stretcher, patient) / Balance.Default.Movement.TiredSpeed + way / Rules.StretcherSpeed < way / Rules.HaulSpeed;
    }

    public static bool NeedsCare(Soldier man) => man.Condition is { IsAlive: true, IsEvacuated: false, IsCaptive: false, NeedsCare: true };

    /// <summary>True when a comrade is with him, or has been told to go to him.</summary>
    public static bool IsSeenTo(Soldier man, World world) =>
        man.Rescuer is not null || world.Soldiers.Any(other => other.Duty?.Patient == man && other.Condition.IsConscious);

    public void Update()
    {
        Stock();
        foreach (var stretcher in Stretchers) Move(stretcher);
        Treat();
    }

    /// <summary>Everyone who is on his way back to his squad, from a station or because a vehicle has left without him. Also where there is no station.</summary>
    public static void BringBack(World world)
    {
        foreach (var man in world.Soldiers)
        {
            if (man.IsLeftBehind) CatchUp(man);
            if (man is { IsAway: true, IsCarried: false, Condition: { IsConscious: true, Wound: < Wound.Severe } }) Return(world, man);
        }
    }

    /// <summary>Every station has its stretchers, and gets new ones for those that were lost.</summary>
    private void Stock()
    {
        for (var i = Stretchers.Count - 1; i >= 0; i--)
        {
            var stretcher = Stretchers[i];
            if (stretcher.Patient is { } patient && (stretcher.Run is null && IsAtStation(patient) || !NeedsCare(patient)))
            {
                // Unloaded: the medics keep it, any other one goes back into the tent.
                patient.IsCarried = false;
                stretcher.Patient = null;
            }
            if (stretcher.Keeper is { } keeper && !keeper.Fit.Any() && stretcher.Run is null) stretcher.Keeper = null;
            var isIdle = stretcher is { Run: null, Patient: null, Keeper: null };
            if (isIdle && stretcher.Home is null) stretcher.Home = structures.Find(s => s.Player == stretcher.Player && IsServing(s) && s.DistanceTo(stretcher.Position) <= Rules.TentRange);
            stretcher.LostSeconds = isIdle && stretcher.Home is null ? stretcher.LostSeconds + Simulation.TickSeconds : 0;
            var isGone = stretcher.Home is { } home && !structures.Contains(home);
            if (stretcher.LostSeconds > Rules.RestockSeconds || (isGone && stretcher.Run is null)) Stretchers.RemoveAt(i);
        }

        foreach (var station in structures)
        {
            if (!IsServing(station)) continue;
            var ready = Stretchers.Where(stretcher => stretcher.Home == station).ToList();
            // Medics take one along whenever they are at the tent.
            foreach (var medics in world.Squads)
            {
                if (medics.Type != SquadType.Medic || medics.Player != station.Player || Stretchers.Exists(s => s.Keeper == medics)) continue;
                if (ready.Find(stretcher => stretcher.Run is null) is not { } one || station.DistanceTo(medics.Centre) > Rules.TentRange * 2) continue;
                if (!medics.Fit.Any()) continue;
                (one.Home, one.Keeper) = (null, medics);
                ready.Remove(one);
            }
            if (ready.Count >= Rules.StretchersPerStation) continue;
            // The first ones come with the tent.
            if (_stock.TryGetValue(station.Id, out var waited) && (waited += Simulation.TickSeconds) < Rules.RestockSeconds)
            {
                _stock[station.Id] = waited;
                continue;
            }
            var number = _stock.ContainsKey(station.Id) ? 1 : Rules.StretchersPerStation;
            _stock[station.Id] = 0;
            for (var i = 0; i < number; i++)
                Stretchers.Add(new Stretcher(_made++, station.Player, PlaceAt(station, station.Centre + Formations.Direction(i * 0.5f) * 50)) { Home = station });
        }
    }

    private static void Move(Stretcher stretcher)
    {
        if (stretcher.Run is { } run)
        {
            // A bearer who has another task now, or is hurt himself, has left it for good.
            if (!HoldsOn(run.Front, run) || !HoldsOn(run.Rear, run)) run.End(ActionStatus.Failed);
            else run.Move();
        }
        if (stretcher.Patient is { } patient)
        {
            patient.IsCarried = true;
            patient.Position = stretcher.Position;
            patient.Facing = patient.WantedFacing = stretcher.Facing;
        }
        else if (stretcher.Keeper?.Fit.LastOrDefault() is { } bearer) stretcher.Position = bearer.WayOut;
    }

    private static bool HoldsOn(Soldier bearer, StretcherRun run) =>
        bearer.Condition.IsConscious && bearer.Condition.Wound < Wound.Severe && bearer.Duty is StretcherDuty duty && duty.Run == run;

    /// <summary>The station works on a few of the wounded at a time, the worst first.</summary>
    private void Treat()
    {
        foreach (var station in structures)
        {
            if (!IsServing(station)) continue;
            var patients = world.Soldiers
                .Where(man => man.Squad.Player == station.Player && NeedsCare(man) && man.Rescuer is null
                    && station.DistanceTo(man.Position) <= Rules.TentRange && man.Velocity.LengthSquared() < 0.05f)
                .OrderByDescending(man => man.Condition.IsBleeding).ThenByDescending(man => man.Condition.Wound).ThenBy(man => man.Id)
                .Take(Rules.Beds).ToList();
            foreach (var man in patients)
            {
                man.Condition.StopBleeding();
                var seconds = _treated.GetValueOrDefault(man.Id) + Simulation.TickSeconds;
                _treated[man.Id] = seconds;
                if (seconds < Rules.TreatSeconds[man.Condition.Wound]) continue;
                _treated.Remove(man.Id);
                var wasOut = !man.Condition.IsConscious;
                man.Treat();
                if (wasOut) world.Events.Add(new NewsEvent(station.Player, News.Healed, man.Position));
            }
        }
    }

    /// <summary>Whoever was left behind too badly hurt to walk goes after his squad once he can.</summary>
    private static void CatchUp(Soldier man)
    {
        var isNear = Vector2.Distance(man.Squad.Gathering, man.Position) <= BackMetres;
        // As long as the others sit in the vehicle he is not with them before he does, too.
        var isWithThem = man.Vehicle is not null || !man.IsAway && isNear && man.Squad.Ride is null;
        if (isWithThem || man.IsCarried || !man.Condition.IsConscious) man.IsLeftBehind = false;
        else if (!isNear && man.Condition.Wound < Wound.Severe) man.IsAway = true;
    }

    /// <summary>Walks a treated man back to his squad, wherever that is by now.</summary>
    private static void Return(World world, Soldier man)
    {
        var squad = man.Squad;
        // He cannot get into a vehicle that drives past him.
        var isPassing = squad.Ride is { } ride && (ride.Way is not null || ride.Speed != 0);
        if (!squad.Fit.Any() || !isPassing && Vector2.Distance(squad.Gathering, man.Position) <= BackMetres)
        {
            (man.IsAway, man.IsJoining) = (false, false);
            squad.Regain(man);
            return;
        }
        if (world.Tick % Simulation.TicksPerSecond != 0) return;
        if (man.OrderedPlace is { } place && Vector2.Distance(place, squad.Gathering) < FollowMetres) return;
        man.Receive(world.Map.Outside(squad.Gathering), man.Facing);
    }
}
