using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// How a leader cares for men who are down: first smoke, then one rescuer, and never a second
/// one into the fire that hit the first.
/// </summary>
internal sealed class Casualties(World world, Squad squad)
{
    private const float SearchRange = 45;
    private const float MedicRange = 60;
    private const float SamePlace = 5;
    private const float QuietSeconds = 8;
    private const float LockedSeconds = 30;
    private const float SecondsBetweenSmoke = 20;
    private const float SmokeAhead = 7;
    private const float ApartMetres = 5;
    private const float ScreenSpacing = 12;
    private const float SmokeOverlap = 20;
    private const float FreshSmokeSeconds = 15;
    private const int SafePlaceRange = 30;

    /// <summary>For a light wound nobody goes far.</summary>
    private const float NeighbourRange = 12;

    private readonly Dictionary<int, int> _lockedUntil = [];
    private readonly Dictionary<int, (Soldier Rescuer, Wound Wound)> _rescues = [];
    private int _lastSmoke = -100000;
    private StretcherRun? _run;

    public bool HasSmoke => squad.Fit.Any(m => m.SmokeGrenades > 0);

    /// <summary>Whether somebody of the squad could throw smoke between the place and the enemy right now.</summary>
    public bool CanLay(Vector2 place, Vector2 enemy) => Thrower(Target(place, enemy), evenFlat: false) is not null;

    /// <summary>True while one of the squad is out fetching a man, or two are carrying one.</summary>
    public bool IsBusy => _rescues.Count > 0 || _run is { IsOver: false };

    /// <summary>Sends a rescuer to a man who is down, to a certain one if the player asked for him. Returns false when none could be sent.</summary>
    public bool Care(List<Contact> threats, Freedom freedom, bool isDirect = false, Soldier? wanted = null)
    {
        Review(threats, freedom);
        var fit = squad.Fit.ToList();
        // At most a third of the squad is busy with the wounded. Medics have no other task.
        if (squad.Type != SquadType.Medic && fit.Count > 2 && (_rescues.Count + 1) * 3 > fit.Count) return false;

        foreach (var victim in wanted is null ? Down().Concat(Hurt(threats, freedom, isDirect)) : [wanted])
        {
            var care = CareFor(victim);
            if (care == Sim.Care.Station)
            {
                if (Bring(fit, victim, isDirect)) return true;
                continue;
            }
            if (care == Sim.Care.Medic || victim.Condition.IsConscious)
            {
                if (Tend(fit, victim, care, isDirect)) return true;
                continue;
            }
            if (care == Sim.Care.None) continue;
            var isSafe = IsSafeToReach(victim, threats);
            if (!isSafe && (isDirect || freedom != Freedom.Tight))
            {
                var enemy = Nearest(victim.Position, threats)?.Position ?? victim.Position;
                // Without smoke of its own the squad asks whoever is close enough to throw some.
                if (!LaySmoke(victim.Position, enemy))
                    world.Net.Ask(squad, Need.Smoke, Occasion.Hidden, victim.Position, "Erbitten Rauch.", towards: enemy);
            }
            if (!isSafe && !isDirect) continue;
            if (Rescuer(fit, victim) is not { } rescuer) return false;

            var safePlace = SafePlace(victim, rescuer, threats);
            rescuer.Duty = new RescueDuty(world, victim, safePlace, RescueKind.Bandage, isDirect);
            _rescues[victim.Id] = (rescuer, rescuer.Condition.Wound);
            world.Say(rescuer, "Ich hole ihn!");
            return true;
        }
        return false;
    }

    /// <summary>What this squad can do for him next. None as well when somebody is already seeing to him.</summary>
    public Care CareFor(Soldier man)
    {
        if (!Medical.NeedsCare(man) || man.Squad.Player != squad.Player || Medical.IsSeenTo(man, world)) return Sim.Care.None;
        if (world.Operation?.Medical.IsAtStation(man) == true) return Sim.Care.None;
        var condition = man.Condition;
        if (condition.Wound == Wound.Light) return Sim.Care.Bandage;
        if (condition.Wound == Wound.Severe && squad.Type == SquadType.Medic) return Sim.Care.Medic;
        if (condition.IsBleeding) return man.Action?.Kind == ActionKind.SelfAid ? Sim.Care.None : Sim.Care.Bandage;
        return world.Operation?.Medical.StationFor(man) is null ? Sim.Care.None : Sim.Care.Station;
    }

    /// <summary>
    /// Those whose life is not at stake any more, or who are still on their feet: who comes next once it
    /// is quiet. Medics bring in whoever has to go to the tent. Others only do so when the player wants it.
    /// </summary>
    private IEnumerable<Soldier> Hurt(List<Contact> threats, Freedom freedom, bool isDirect)
    {
        var isMedic = squad.Type == SquadType.Medic;
        if (squad.IsUnderFire(QuietSeconds)) return [];
        var centre = squad.Centre;
        var isOnTheWay = squad.Fit.Any(man => man.OrderedPlace is not null);
        return (isMedic ? world.Soldiers : squad.Members)
            .Where(man => man.Squad.Player == squad.Player && Medical.NeedsCare(man)
                && !_rescues.ContainsKey(man.Id) && world.Tick >= _lockedUntil.GetValueOrDefault(man.Id))
            .Select(man => (Man: man, Care: CareFor(man), Distance: Vector2.Distance(man.Position, centre)))
            .Where(hurt => hurt.Care switch
            {
                Sim.Care.Station => (isMedic || isDirect) && _run is null && (isDirect || (freedom != Freedom.Tight && !isOnTheWay))
                    && hurt.Distance < Balance.Default.Medical.FetchRange,
                Sim.Care.Medic => hurt.Distance < MedicRange,
                Sim.Care.Bandage when hurt.Man.Condition.IsConscious => hurt.Man.Condition.IsBleeding
                    ? hurt.Distance < SearchRange
                    : (isDirect || !isOnTheWay) && !hurt.Man.Squad.IsInCombat && hurt.Distance < (isMedic ? SearchRange : NeighbourRange),
                _ => false,
            })
            .Where(hurt => isDirect || threats.Count == 0 || !world.IsSeenByAny(hurt.Man.Position, threats, lift: hurt.Man.Lift))
            .OrderByDescending(hurt => hurt.Man.Condition.IsBleeding).ThenBy(hurt => hurt.Care == Sim.Care.Bandage ? 1 : 0)
            .ThenBy(hurt => hurt.Care == Sim.Care.Station ? 1 : 0).ThenBy(hurt => hurt.Distance).Select(hurt => hurt.Man).ToList();
    }

    /// <summary>Sends one man to someone who is still conscious: he looks after him right there.</summary>
    private bool Tend(List<Soldier> fit, Soldier victim, Care care, bool isDirect)
    {
        if (care == Sim.Care.None || Rescuer(fit, victim) is not { } helper) return false;
        helper.Duty = new RescueDuty(world, victim, victim.Position, care == Sim.Care.Medic ? RescueKind.Treat : RescueKind.Bandage, isDirect);
        _rescues[victim.Id] = (helper, helper.Condition.Wound);
        return true;
    }

    /// <summary>
    /// Has a stable man brought to the aid station: by two with a stretcher, or dragged by one when there is
    /// no second man or no stretcher that would be sooner there.
    /// </summary>
    private bool Bring(List<Soldier> fit, Soldier victim, bool isDirect)
    {
        if (world.Operation?.Medical is not { } medical || medical.StationFor(victim) is not { } station) return false;
        if (Rescuer(fit, victim) is not { } first) return false;
        if (Rescuer(fit, victim, first) is { } second && medical.StretcherFor(squad, victim) is { } stretcher
            && Medical.IsWorthFetching(squad, stretcher, victim, station))
        {
            // The one who is nearer to the stretcher fetches it.
            if (Vector2.Distance(second.Position, stretcher.Position) < Vector2.Distance(first.Position, stretcher.Position)) (first, second) = (second, first);
            _run = new StretcherRun(world, medical, victim, stretcher, station, first, second);
            foreach (var bearer in new[] { first, second })
            {
                bearer.Duty = new StretcherDuty(_run, isDirect);
                bearer.Reconsider();
            }
            world.Say(second, "Ich hole ihn!");
            return true;
        }
        // Dragged all the way he is better off than lying there, but medics rather wait for each other.
        if (!isDirect && fit.Count > 1) return false;
        first.Duty = new RescueDuty(world, victim, medical.PlaceAt(station, victim.Position), RescueKind.Haul, isDirect);
        _rescues[victim.Id] = (first, first.Condition.Wound);
        world.Say(first, "Ich hole ihn!");
        return true;
    }

    /// <summary>
    /// Has smoke thrown between the enemy and a place: one grenade where the player points, a
    /// screen of three when the squad hides something that takes time. False when nobody can throw that far.
    /// </summary>
    /// <param name="evenFlat">True to get out of the fire: for that even a man who lies flat with fear gets a grenade away.</param>
    public bool LaySmoke(Vector2 place, Vector2 enemy, bool isDirect = false, bool evenFlat = false)
    {
        if (!isDirect && world.Tick - _lastSmoke < World.Ticks(SecondsBetweenSmoke)) return true;
        var way = enemy - place;
        if (way.Length() < 1) return Throw(place, isDirect, evenFlat);
        var ahead = Vector2.Normalize(way);
        var target = Target(place, enemy);
        if (!Throw(target, isDirect, evenFlat)) return false;
        // One cloud hides one man. The others beside him would keep the firefight going right there.
        var aside = new Vector2(-ahead.Y, ahead.X) * ScreenSpacing;
        Throw(target + aside, isDirect, evenFlat);
        Throw(target - aside, isDirect, evenFlat);
        return true;
    }

    /// <summary>Where the first cloud goes: a little towards the enemy, or right at the place when he is there.</summary>
    private static Vector2 Target(Vector2 place, Vector2 enemy)
    {
        var way = enemy - place;
        return way.Length() < 1 ? place : place + Vector2.Normalize(way) * MathF.Min(SmokeAhead, way.Length() / 2);
    }

    // A man in panic throws nothing: he would keep the grenade and the task, and the squad would wait for smoke that never comes.
    private Soldier? Thrower(Vector2 target, bool evenFlat) => squad.Fit
        .Where(m => m.SmokeGrenades > 0 && m.Duty is null && m.Condition.Spirit != Spirit.Broken && (evenFlat || m.Condition.Pressure < Pressure.Paralysed))
        .Where(m => Vector2.Distance(m.Position, target) < Balance.Default.Smoke.ThrowRange)
        .MinBy(m => m.Condition.Suppression);

    private bool Throw(Vector2 target, bool isDirect, bool evenFlat = false)
    {
        var thrower = Thrower(target, evenFlat);
        if (thrower is null) return false;
        thrower.Duty = new ThrowSmokeDuty(world, target, isDirect);
        thrower.Reconsider();
        _lastSmoke = world.Tick;
        return true;
    }

    /// <summary>A rescuer who was hit shows that the place is under fire: nobody else goes there for a while.</summary>
    private void Review(List<Contact> threats, Freedom freedom)
    {
        if (_run is { IsOver: true }) _run = null;
        foreach (var (victim, (rescuer, wound)) in _rescues.ToList())
        {
            var wasHit = rescuer.Condition.Wound > wound;
            if (wasHit) _lockedUntil[victim] = world.Tick + World.Ticks(LockedSeconds);
            if (wasHit && rescuer.Duty?.Kind == ActionKind.Rescue) rescuer.Duty = null;
            if (wasHit || rescuer.Duty?.Kind != ActionKind.Rescue) _rescues.Remove(victim);
        }

        // Smoke does not last as long as dragging a man does: keep it up while someone is out there.
        if (_rescues.Count == 0 || freedom == Freedom.Tight || !squad.IsUnderFire(QuietSeconds)) return;
        if (world.Tick - _lastSmoke < World.Ticks(Balance.Default.Smoke.Seconds - SmokeOverlap)) return;
        var place = _rescues.Values.First().Rescuer.Position;
        if (world.IsSeenByAny(place, threats, throughSmoke: true)) LaySmoke(place, Nearest(place, threats)?.Position ?? place);
    }

    /// <summary>
    /// The player wants a man at that place fetched for whom somebody of the squad has set out anyway: from now
    /// on that counts as his order. Returns the man, or null when nobody is on the way.
    /// </summary>
    public Soldier? Urge(Vector2 place)
    {
        Soldier? found = null;
        foreach (var man in squad.Fit)
        {
            if (man.Duty is not { Patient: { } patient } duty || Vector2.Distance(patient.Position, place) > SamePlace) continue;
            duty.IsDirect = true;
            man.Reconsider();
            found = patient;
        }
        return found;
    }

    /// <summary>The man of the own side who lies at a place and for whom this squad can do something, or null.</summary>
    public Soldier? LyingAt(Vector2 place) => world.Soldiers
        .Where(man => man.Condition.Wound >= Wound.Severe && CareFor(man) != Sim.Care.None && Vector2.Distance(man.Position, place) <= SamePlace)
        .MinBy(man => Vector2.Distance(man.Position, place));

    /// <summary>Whether one man may be sent to him from where the squad is.</summary>
    public bool IsInReach(Soldier victim) =>
        Vector2.Distance(victim.Position, squad.Centre) < (squad.Type == SquadType.Medic ? MedicRange : SearchRange);

    private static Contact? Nearest(Vector2 place, List<Contact> threats) =>
        threats.MinBy(c => Vector2.Distance(c.Position, place));

    private IEnumerable<Soldier> Down()
    {
        var range = squad.Type == SquadType.Medic ? MedicRange : SearchRange;
        var centre = squad.Centre;
        return (squad.Type == SquadType.Medic ? world.Soldiers.Where(s => s.Squad.Player == squad.Player) : squad.Members)
            .Where(s => s.Condition is { IsConscious: false, IsAlive: true, IsBleeding: true } && s.Rescuer is null
                && !_rescues.ContainsKey(s.Id) && world.Tick >= _lockedUntil.GetValueOrDefault(s.Id)
                && Vector2.Distance(s.Position, centre) < range)
            .OrderBy(s => Vector2.Distance(s.Position, centre));
    }

    /// <summary>The place is out of the enemy's sight, behind fresh smoke, or the fire has died down.</summary>
    private bool IsSafeToReach(Soldier victim, List<Contact> threats)
    {
        if (!squad.IsUnderFire(QuietSeconds)) return true;
        if (threats.Count == 0 || world.IsSeenByAny(victim.Position, threats, lift: victim.Lift)) return false;
        // Smoke that is about to clear is no cover for something that takes most of a minute.
        return !world.IsSeenByAny(victim.Position, threats, throughSmoke: true, victim.Lift)
            || world.Tick - _lastSmoke < World.Ticks(FreshSmokeSeconds);
    }

    private Soldier? Rescuer(List<Soldier> fit, Soldier victim, Soldier? besides = null) => fit
        .Where(m => m != victim && m != besides && m.Rescuer is null)
        .Where(m => m.Duty is null && m.Condition is { Wound: < Wound.Severe, Spirit: Spirit.Steady, Pressure: < Pressure.Pinned })
        .Where(m => m != squad.Leader || fit.Count <= 2)
        .Where(m => world.Map.AreConnected(world.Map.CellOf(m.WayOut), world.Map.CellOf(victim.WayOut)))
        .MinBy(m => Vector2.Distance(m.Position, victim.Position));

    /// <summary>
    /// The nearest place where a man lying down is hidden from all known enemies or behind
    /// something solid, or simply further away from them.
    /// </summary>
    internal Vector2 SafePlace(Soldier victim, Soldier rescuer, List<Contact> threats)
    {
        var from = victim.Position;
        // Upstairs he is as safe where he lies as anywhere the stairs lead to.
        if (victim.Storey > 0) return from;
        if (threats.Count == 0)
        {
            // Nobody knows where the enemy is. With the others is better than out on his own.
            var comrade = squad.Fit.Where(m => m != rescuer).MinBy(m => Vector2.Distance(m.Position, from));
            return comrade is not null && Vector2.Distance(comrade.Position, from) > ApartMetres && squad.IsUnderFire(60)
                ? comrade.Position : from;
        }
        var spots = threats.Select(c => c.Position).ToList();
        var map = world.Map;
        var here = map.CellOf(from);
        for (var radius = 0; radius <= SafePlaceRange; radius += 2)
        {
            for (var step = 0; step < 16; step++)
            {
                var place = from + Formations.Direction(step * MathF.Tau / 16) * radius;
                if (!map.Contains((int)place.X, (int)place.Y) || !world.Places.CanStandAt((int)place.X, (int)place.Y)) continue;
                var cell = map.CellOf(place);
                if (!map.AreOnOneSide(here, cell)) continue;
                if (world.Exposure.At(place, spots) < 0.2f) return place;
                if (spots.All(spot => world.Cover.Protection(cell, spot - place, Stance.Prone) >= 60)) return map.Centre(cell);
            }
        }
        var nearest = spots.MinBy(spot => Vector2.Distance(spot, from));
        var away = Vector2.Normalize(from - nearest + new Vector2(0.01f, 0));
        var goal = Vector2.Clamp(from + away * 15, Vector2.One, new Vector2(map.Width - 1, map.Depth - 1));
        return world.Places.CanStandAt((int)goal.X, (int)goal.Y) && map.AreOnOneSide(here, map.CellOf(goal)) ? goal : from;
    }
}
