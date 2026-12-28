using System.Numerics;

namespace Bounding.Sim;

internal enum AttackStage : byte
{
    Prepare,
    Approach,
    Suppress,
    Storm,
    Regroup,
    Failed,
    Done,
}

/// <summary>
/// An attack by several squads, as it is taught: the machine guns and, without any, one squad go
/// where they overlook the objective and keep it down. The others get close under cover, from
/// the side so that they do not walk into the fire of their own guns, and storm when the fire
/// is on. Shortly before they are there the fire is lifted. An attack that fails is tried again
/// from another side, and after the third time the squads hold what they have.
/// </summary>
internal sealed class AttackPlan(DrawnMission mission, Vector2 objective, float radius)
{
    private const float ApproachSeconds = 240;
    private const float ApproachSecondsInContact = 90;
    private const float SuppressSeconds = 10;
    private const float SuppressAgainSeconds = 15;
    private const float StormSeconds = 300;
    private const float StormOdds = 2;
    private const float HiddenEnough = 0.35f;
    private const float HiddenWay = 0.6f;
    private const float StormFrom = 70;
    private const float StrengthMargin = 25;
    private const float RegroupSeconds = 45;
    private const float LiftMetres = 35;
    private const float TargetMargin = 40;
    private const float ClosestSupport = 40;
    private const float AidDepth = 20;
    private const float SmokeMetres = 22;
    private const float StormSpacing = 10;
    private const float AssaultGap = 30;
    private const int MostAttempts = 3;
    private const int MostSpots = 4;

    private readonly List<float> _tried = [];
    private Vector2 _supportPlace;
    private Vector2 _assaultPlace;
    private Vector2 _stormFrom;
    private Vector2 _fireAt;
    private int _stageStart;
    private int _lastSuppress = -100000;
    private int _attempts;
    private int _revision = -1;
    private bool _hasLifted;
    private bool _goesStraight;
    private bool _hasSmoked;
    private int _gunsFor = -1;

    public AttackStage Stage { get; private set; }

    private World World => mission.World;
    private float Seconds => (World.Tick - _stageStart) * Simulation.TickSeconds;

    /// <summary>Carries the attack on and says in a few words how it is going.</summary>
    public string Update(List<Assignment> fighters, List<Contact> known)
    {
        if (mission.Revision != _revision)
        {
            // Squads came or went: the parts are handed out anew unless the storm is on already.
            _revision = mission.Revision;
            if (Stage == AttackStage.Failed) _attempts = 0;
            if (Stage is AttackStage.Failed or AttackStage.Approach or AttackStage.Suppress) Enter(AttackStage.Prepare);
        }
        var support = fighters.Where(assignment => assignment.Role == MissionRole.Support).ToList();
        var assault = fighters.Where(assignment => assignment.Role == MissionRole.Assault).ToList();

        switch (Stage)
        {
            case AttackStage.Prepare:
                if (fighters.Count == 0) return "Kein Trupp ist mehr einsatzfähig";
                if (fighters.All(assignment => assignment.Squad.Type.Part() == SquadPart.Support))
                {
                    // Machine guns and rocket teams do not storm. Until somebody comes who can, they keep the enemy down.
                    FireOnly(fighters, known);
                    return "Nur Trupps für Feuerschutz da: sie halten den Gegner nieder";
                }
                Prepare(fighters, known);
                Enter(AttackStage.Approach);
                return "Geht in Stellung";

            case AttackStage.Approach:
                if (assault.Count == 0) return GiveUp(fighters);
                var limit = fighters.Any(assignment => assignment.Squad.IsInCombat) ? ApproachSecondsInContact : ApproachSeconds;
                var isSupportReady = support.All(DrawnMission.IsInPlace) || Seconds > limit;
                if (!isSupportReady || !(_goesStraight || assault.All(DrawnMission.IsInPlace) || Seconds > limit))
                {
                    if (support.Count == 0 || !isSupportReady) return "Geht in Stellung";
                    // Whoever is in position keeps the enemy's head down while the others close in.
                    if (World.Tick - _lastSuppress >= World.Ticks(SuppressAgainSeconds)) Suppress(support, known);
                    return "Feuerschutz steht, die anderen rücken vor";
                }
                if (support.Count > 0 && Targets(known).Count > 0)
                {
                    Enter(AttackStage.Suppress);
                    Suppress(support, known);
                    if (support[0].Squad.Leader is { } leader) World.Say(leader, "Feuerschutz steht!");
                    return "Hält den Gegner am Ziel nieder";
                }
                BeginStorm(assault, known);
                return "Stürmt das Ziel";

            case AttackStage.Suppress:
                if (assault.Count == 0) return GiveUp(fighters);
                if (Seconds < SuppressSeconds) return "Hält den Gegner am Ziel nieder";
                BeginStorm(assault, known);
                return "Stürmt das Ziel";

            case AttackStage.Storm:
                if (assault.Count == 0) return GiveUp(fighters);
                CoverTheStorm(support, assault, known);
                var isThere = assault.All(assignment => assignment.Squad.Tactics.Drill != Drill.Assault
                    && Vector2.Distance(DrawnMission.CentreOf(assignment.Squad), objective) < radius + 12);
                var isClear = !known.Any(contact => mission.IsFresh(contact) && Vector2.Distance(contact.Position, objective) <= radius + 5);
                if (isThere && isClear)
                {
                    Enter(AttackStage.Done);
                    return "Ziel genommen";
                }
                // Once they are in there they fight it out. Only an attack that does not get there is called off.
                if (isThere) return "Kämpft am Ziel";
                if (Seconds > StormSeconds) return GiveUp(fighters);
                return PressOn(assault, known) ? "Stürmt das Ziel" : "Rückt auf das Ziel vor";

            case AttackStage.Regroup:
                if (Seconds < RegroupSeconds || fighters.Count == 0) return "Angriff abgebrochen, die Trupps sammeln sich";
                Enter(AttackStage.Prepare);
                return "Greift erneut an";

            case AttackStage.Failed:
                return "Angriff gescheitert, die Trupps halten ihre Stellung";

            default:
                return "Ziel genommen";
        }
    }

    private void Enter(AttackStage stage)
    {
        Stage = stage;
        _stageStart = World.Tick;
        _gunsFor = -1;
    }

    /// <summary>With machine guns alone: go where the objective can be seen and fire at what is known there.</summary>
    private void FireOnly(List<Assignment> guns, List<Contact> known)
    {
        if (_gunsFor != mission.Revision)
        {
            _gunsFor = mission.Revision;
            var back = Formations.Facing(DrawnMission.Middle(guns) - objective + new Vector2(0.01f, 0));
            _supportPlace = FindSupportPlace(guns, back);
            _fireAt = objective;
        }
        Order(guns, MissionRole.Support, _supportPlace);
        PlaceAid();
        if (guns.All(DrawnMission.IsInPlace) && World.Tick - _lastSuppress >= World.Ticks(SuppressAgainSeconds)) Suppress(guns, known);
    }

    /// <summary>Hands out the parts and finds the places to fire and to storm from.</summary>
    private void Prepare(List<Assignment> fighters, List<Contact> known)
    {
        var support = fighters.Where(assignment => assignment.Squad.Type.Part() == SquadPart.Support).ToList();
        var assault = fighters.Except(support).ToList();
        if (support.Count == 0 && assault.Count > 1)
        {
            // Without a machine gun the squad furthest back keeps the enemy down.
            var rear = assault.MaxBy(assignment => Vector2.Distance(DrawnMission.CentreOf(assignment.Squad), objective))!;
            assault.Remove(rear);
            support.Add(rear);
        }

        var back = Formations.Facing(DrawnMission.Middle(fighters) - objective + new Vector2(0.01f, 0));
        _supportPlace = support.Count > 0 ? FindSupportPlace(support, back) : DrawnMission.Middle(fighters);
        float? supportBearing = support.Count > 0 ? Formations.Facing(_supportPlace - objective) : null;
        _fireAt = objective;
        _hasLifted = false;
        Order(support, MissionRole.Support, _supportPlace);

        // A march to a place on the flank pays only if it is hidden. Across open ground in front of
        // the enemy the squads rather close in straight away, from where they are.
        var hidden = FindAssaultPlace(assault, Spots(known), back, supportBearing);
        _goesStraight = hidden is null;
        _assaultPlace = hidden ?? DrawnMission.Middle(assault);
        if (hidden is { } place)
        {
            _tried.Add(Formations.Facing(place - objective));
            Order(assault, MissionRole.Assault, place);
        }
        else
        {
            foreach (var assignment in assault) assignment.Role = MissionRole.Assault;
        }
        PlaceAid();
    }

    /// <summary>Sends squads to one place, side by side and looking at the objective.</summary>
    private void Order(List<Assignment> squads, MissionRole role, Vector2 place)
    {
        if (squads.Count == 0) return;
        var facing = Formations.Facing(objective - place + new Vector2(0.01f, 0));
        var right = Formations.Right(facing);
        // Those who fire lie side by side. Those who wait to storm keep apart: one burst must not catch two squads.
        var (formation, gap) = role == MissionRole.Assault ? (Formation.Wedge, AssaultGap) : (Formation.Line, 0f);
        var ordered = squads.OrderBy(assignment => Vector2.Dot(DrawnMission.CentreOf(assignment.Squad), right)).ThenBy(assignment => assignment.Squad.Id).ToList();
        var places = gap > 0
            ? [.. ordered.Select((_, i) => mission.OnMap(place + right * ((i - (ordered.Count - 1) / 2f) * gap)))]
            : Formations.Spread(Formation.Line, ordered.Select(assignment =>
                new SquadPlace(assignment.Squad.Id, DrawnMission.CentreOf(assignment.Squad), assignment.Squad.Fit.Count())), place, facing)
                .Select(spot => spot.Centre).ToList();
        for (var i = 0; i < ordered.Count; i++)
        {
            ordered[i].Role = role;
            mission.Send(ordered[i], places[i], facing, formation);
        }
    }

    /// <summary>The medics and crews wait behind those who fire, where the objective does not see them.</summary>
    private void PlaceAid()
    {
        var away = Vector2.Normalize(_supportPlace - objective + new Vector2(0.01f, 0));
        var place = mission.OnMap(_supportPlace + away * AidDepth);
        foreach (var assignment in mission.Assignments)
        {
            if (assignment.Squad.Type.IsFighting()) continue;
            assignment.Role = assignment.Squad.Type.Part() == SquadPart.Aid ? MissionRole.Aid : MissionRole.Reserve;
            mission.Send(assignment, place, Formations.Facing(-away), Formation.Wedge, tolerance: 15);
        }
    }

    /// <summary>A place that overlooks the objective, with cover if there is any, and not far to go.</summary>
    private Vector2 FindSupportPlace(List<Assignment> support, float back)
    {
        var from = DrawnMission.Middle(support);
        var here = World.Map.CellOf(support[0].Squad.Leader!.Position);
        var best = Vector2.Distance(from, objective) >= ClosestSupport ? from : mission.OnMap(objective + Formations.Direction(back) * 70);
        var most = float.MinValue;
        // Staying put is worth something: every move takes time and may be seen.
        Rate(from, 0.4f);
        foreach (var distance in (ReadOnlySpan<int>)[60, 80, 100, 120, 140])
            foreach (var degrees in (ReadOnlySpan<int>)[0, -20, 20, -40, 40, -60, 60])
                Rate(objective + Formations.Direction(back + float.DegreesToRadians(degrees)) * distance, 0);
        return best;

        void Rate(Vector2 place, float bonus)
        {
            var distance = Vector2.Distance(place, objective);
            if (distance < ClosestSupport || !IsUsable(place, here)) return;
            var view = World.Exposure.At(place, [objective]);
            if (view < 0.3f) return;
            var cover = World.Cover.Protection(World.Map.CellOf(place), objective - place, Stance.Kneeling) / 100f;
            var points = 2 * view + 0.6f * cover - Vector2.Distance(place, from) / 150 - MathF.Abs(distance - 90) / 300 + bonus;
            if (points <= most) return;
            (best, most) = (place, points);
        }
    }

    /// <summary>
    /// The last place under cover before the objective: hidden from the enemy, to the side of the
    /// line of fire of the support, and not where an earlier attempt came from.
    /// </summary>
    private Vector2? FindAssaultPlace(List<Assignment> assault, List<Vector2> spots, float back, float? supportBearing)
    {
        var from = DrawnMission.Middle(assault);
        var here = World.Map.CellOf(assault[0].Squad.Leader!.Position);
        Vector2? best = null;
        var most = float.MinValue;
        foreach (var distance in (ReadOnlySpan<int>)[35, 45, 55])
        {
            foreach (var degrees in (ReadOnlySpan<int>)[0, -25, 25, -50, 50, -75, 75, -100, 100])
            {
                var bearing = back + float.DegreesToRadians(degrees);
                var place = objective + Formations.Direction(bearing) * distance;
                if (!IsUsable(place, here)) continue;
                var exposure = World.Exposure.At(place, spots);
                var onTheWay = (World.Exposure.At(Vector2.Lerp(from, place, 0.4f), spots) + World.Exposure.At(Vector2.Lerp(from, place, 0.75f), spots)) / 2;
                if (exposure > HiddenEnough || onTheWay > HiddenWay) continue;
                var points = -2.5f * exposure - onTheWay - Vector2.Distance(place, from) / 120 - distance / 200f;
                if (supportBearing is { } support)
                {
                    var apart = MathF.Abs(DrawnMission.Turn(support, bearing));
                    points += apart < float.DegreesToRadians(30) ? -1 : apart <= float.DegreesToRadians(110) ? 0.4f : 0;
                }
                if (_tried.Any(tried => MathF.Abs(DrawnMission.Turn(tried, bearing)) < float.DegreesToRadians(35))) points -= 1.5f;
                if (points <= most) continue;
                (best, most) = (place, points);
            }
        }
        return best;
    }

    private bool IsUsable(Vector2 place, int reachableFrom)
    {
        var map = World.Map;
        if (place.X < 3 || place.Y < 3 || place.X > map.Width - 3 || place.Y > map.Depth - 3) return false;
        return World.Places.CanStandAt((int)place.X, (int)place.Y) && map.AreConnected(reachableFrom, map.CellOf(place));
    }

    /// <summary>The known enemies at the objective, the nearest to it first.</summary>
    private List<Vector2> Targets(List<Contact> known) => [.. known
        .Where(contact => Vector2.Distance(contact.Position, objective) <= radius + TargetMargin)
        .OrderBy(contact => Vector2.Distance(contact.Position, objective)).ThenBy(contact => contact.EnemyId)
        .Take(MostSpots).Select(contact => contact.Position)];

    /// <summary>Where the enemy looks from: where he is known to be, and the objective itself.</summary>
    private List<Vector2> Spots(List<Contact> known) => [.. Targets(known).Take(MostSpots - 1), objective];

    /// <summary>
    /// Fire on places where the enemy is known to be but cannot be seen. Whoever sees his enemy
    /// is left to aim at him, which does more than fire at a place.
    /// </summary>
    private void Suppress(List<Assignment> support, List<Contact> known)
    {
        var targets = Targets(known);
        if (targets.Count == 0) return;
        _lastSuppress = World.Tick;
        _fireAt = targets[0];
        for (var i = 0; i < support.Count; i++)
        {
            var squad = support[i].Squad;
            var seesEnemy = squad.Fit.Any(man => man.Knowledge.Contacts.Any(contact => contact.IsVisible));
            if (seesEnemy) squad.Tactics.CeaseFire();
            else squad.Tactics.Suppress(targets[i % targets.Count]);
        }
    }

    private void BeginStorm(List<Assignment> assault, List<Contact> known)
    {
        Enter(AttackStage.Storm);
        _hasSmoked = false;
        // The direction is fixed once, so that nobody is given a new place with every step he takes.
        _stormFrom = DrawnMission.Middle(assault);
        PressOn(assault, known);
    }

    /// <summary>
    /// Closes in on the objective. While the enemy there is still strong the squads go forward as
    /// they see fit, by bounds, round the side, or not at all. Only when they clearly have the upper
    /// hand are they told to storm, which leaves them no choice.
    /// </summary>
    private bool PressOn(List<Assignment> assault, List<Contact> known)
    {
        var from = _stormFrom;
        var way = objective - from;
        var distance = MathF.Max(way.Length(), 0.01f);
        var ahead = way / distance;
        var aside = new Vector2(-ahead.Y, ahead.X);
        var facing = Formations.Facing(ahead);

        var enemy = known.Where(contact => mission.IsFresh(contact) && Vector2.Distance(contact.Position, objective) <= radius + StrengthMargin)
            .Sum(contact => contact.Danger);
        var own = assault.Sum(assignment => assignment.Squad.Fit.Count(man => man.Condition is { Wound: < Wound.Severe, Spirit: not Spirit.Broken }));
        var isStrongEnough = own >= enemy * StormOdds;
        var isStorming = false;
        for (var i = 0; i < assault.Count; i++)
        {
            var assignment = assault[i];
            var target = objective + aside * ((i - (assault.Count - 1) / 2f) * StormSpacing);
            if (assignment.IsStorming) isStorming = true;
            else if (isStrongEnough && Vector2.Distance(DrawnMission.CentreOf(assignment.Squad), objective) <= StormFrom)
            {
                mission.Storm(assignment, target);
                isStorming = true;
            }
            else mission.Send(assignment, target, facing);
        }

        // Smoke hides the first bounds of a storm where the way lies open before a known enemy.
        var targets = Targets(known);
        if (isStorming && !_hasSmoked && targets.Count > 0 && distance > 30 && World.Exposure.At(from + ahead * (distance * 0.4f), targets) > 0.5f)
        {
            _hasSmoked = true;
            assault[0].Squad.Tactics.LaySmoke(from + ahead * SmokeMetres);
        }
        return isStorming;
    }

    /// <summary>The support fires on until the storm is nearly there, then holds its fire.</summary>
    private void CoverTheStorm(List<Assignment> support, List<Assignment> assault, List<Contact> known)
    {
        if (_hasLifted || support.Count == 0) return;
        var nearest = assault.SelectMany(assignment => assignment.Squad.Fit)
            .Select(man => Vector2.Distance(man.Position, _fireAt)).DefaultIfEmpty(float.MaxValue).Min();
        if (nearest < LiftMetres)
        {
            _hasLifted = true;
            foreach (var assignment in support) assignment.Squad.Tactics.CeaseFire();
            if (support[0].Squad.Leader is { } leader) World.Say(leader, "Feuer einstellen!");
        }
        else if (World.Tick - _lastSuppress >= World.Ticks(SuppressAgainSeconds))
        {
            Suppress(support, known);
        }
    }

    /// <summary>Calls the attack off. Whoever can still fight goes back to where the storm began.</summary>
    private string GiveUp(List<Assignment> fighters)
    {
        _attempts++;
        foreach (var assignment in fighters.Where(assignment => assignment.Role == MissionRole.Support)) assignment.Squad.Tactics.CeaseFire();
        if (Stage == AttackStage.Storm)
            Order([.. fighters.Where(assignment => assignment.Role == MissionRole.Assault)], MissionRole.Assault, _assaultPlace);
        Enter(_attempts >= MostAttempts ? AttackStage.Failed : AttackStage.Regroup);
        return Stage == AttackStage.Failed ? "Angriff gescheitert, die Trupps halten ihre Stellung" : "Angriff abgebrochen, die Trupps sammeln sich";
    }
}
