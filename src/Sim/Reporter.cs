using System.Numerics;

namespace Bounding.Sim;

/// <summary>Writes the snapshot for one player and leaves out what his men do not know.</summary>
internal static class Reporter
{
    /// <summary>Of a shot by an unseen enemy, only this last stretch of the way is shown.</summary>
    private const float VisibleFlight = 30;

    private const float VaguestSuspicion = 15;

    /// <param name="seesAll">Shows every enemy as if he were in view, for somebody who watches both sides.</param>
    public static Snapshot Report(World world, int player, bool seesAll = false)
    {
        var seen = seesAll ? [.. world.Soldiers.Where(soldier => soldier.Squad.Player != player).Select(soldier => soldier.Id)] : new HashSet<int>();
        var suspected = new Dictionary<int, Contact>();
        foreach (var soldier in world.Soldiers)
        {
            if (seesAll) break;
            if (soldier.Squad.Player != player || !soldier.Condition.IsConscious) continue;
            foreach (var contact in soldier.Knowledge.All)
            {
                if (contact.IsVisible) seen.Add(contact.EnemyId);
                else if (contact.Uncertainty <= VaguestSuspicion
                    && (!suspected.TryGetValue(contact.EnemyId, out var other) || contact.Uncertainty < other.Uncertainty))
                    suspected[contact.EnemyId] = contact;
            }
        }

        // What a drone has in its picture the player sees as well.
        foreach (var soldier in world.Soldiers)
            if (soldier.Squad.Player != player && world.Drones.Sees(player, soldier.Id)) seen.Add(soldier.Id);

        var soldiers = world.Soldiers
            .Where(s => !s.Condition.IsEvacuated)
            .Where(s => s.Squad.Player == player || seen.Contains(s.Id) || (s.WasSeenFalling && !s.Condition.IsConscious && s.Vehicle is null))
            .Select(s => Describe(s, isOwn: s.Squad.Player == player)).ToArray();
        var shown = soldiers.Select(s => s.SquadId).ToHashSet();
        var squads = world.Squads.Where(s => shown.Contains(s.Id))
            .Select(s => new SquadState(s.Id, s.Player, s.Type, s.Formation,
                s.Player == player ? s.Tactics.Drill : Drill.March, s.Player == player ? Trouble(world, s) : null,
                s.Player == player ? s.Tactics.Plan : null, s.Player == player ? s.Conduct : null, s.Player == player ? s.Queue.Steps : null)).ToArray();
        var suspicions = suspected.Where(pair => !seen.Contains(pair.Key))
            .Select(pair => new Suspicion(pair.Value.Kind, pair.Value.Position, pair.Value.Uncertainty)).ToArray();
        var events = world.Events.Select(e => Filter(world, e, player, seen)).OfType<SimEvent>().ToArray();
        var missions = world.Missions.All.Where(mission => mission.Player == player).Select(mission => mission.Report()).ToArray();
        return new Snapshot(world.Tick, soldiers, squads, suspicions, [.. world.Smoke.Clouds], world.Works.KnownTo(player, seesAll),
            world.Destruction.KnownTo(player, seesAll), missions, events)
        {
            Operation = world.Operation?.Report(player),
            Air = world.Drones.Report(player, seesAll),
            Vehicles = world.Vehicles.Report(player, seen, seesAll),
            Sandbox = world.Sandbox?.Report(),
            Flares = world.Flares.States,
            Weather = world.Map.Weather,
            Planned = world.Works.PlannedBy(player, seesAll),
            Bridges = world.Crossings.Report(player, seesAll),
            Dumps = [.. world.Ammunition.Dumps.Where(dump => seesAll || dump.Player == player)],
        };
    }

    private static SoldierState Describe(Soldier soldier, bool isOwn)
    {
        var condition = soldier.Condition;
        var details = isOwn
            ? new SoldierDetails(soldier.Destination, condition.Pressure, condition.Spirit, condition.Stamina,
                condition.IsBleeding, soldier.Weapon.Rounds, soldier.Weapon.SpareMagazines, soldier.Action?.Reason, soldier.Action?.Kind,
                soldier.Gear?.Left ?? 0, condition.IsTended, soldier.DestinationStorey > 0, Experience: soldier.Experience)
            : null;
        return new SoldierState(soldier.Id, soldier.Squad.Id, soldier.Squad.Player, soldier.Weapon.Type, soldier.Position,
            soldier.Facing, soldier.Stance, soldier.TopHeight, soldier.Activity, condition.Wound, details,
            soldier.Lift - soldier.World.Map.DugAt((int)soldier.Position.X, (int)soldier.Position.Y), GestureOf(soldier),
            soldier.Gear?.Type ?? GearType.None, soldier.Vehicle is not null, soldier.IsKnockedDown,
            soldier.Rest?.Kind ?? Rest.None, soldier.Rest?.Height ?? 0);
    }

    private static Gesture GestureOf(Soldier soldier)
    {
        if (soldier.Condition.IsCaptive) return Gesture.GivenUp;
        var gesture = soldier.Action?.Gesture ?? Gesture.None;
        // Ammunition is put away only by a man who has his hands free and his head up.
        var isFree = gesture is Gesture.None or Gesture.Resting && soldier is { Activity: Activity.Idle, Vehicle: null, IsCarried: false }
            && soldier.Condition is { IsConscious: true, Pressure: < Pressure.Pinned };
        return isFree && !soldier.IsDazed && soldier.World.Tick < soldier.RefillsUntil ? Gesture.Refilling : gesture;
    }

    /// <summary>What is said of a squad that has work to do and goes to it once a fight is over.</summary>
    internal const string WorkWaits = "Stellungsbau unterbrochen, geht nach dem Gefecht weiter";

    private const float OnTheWayMetres = 10;

    /// <summary>How long after the last shot at it a squad still counts as under fire for what is said about it.</summary>
    private const float QuietSeconds = 10;

    /// <summary>One of the squad is a prisoner and not yet led off: the player can still get him back.</summary>
    private const string ToFree = "Ein Mann ist gefangen: Eigene Leute bei ihm befreien ihn";

    private static string? Trouble(World world, Squad squad)
    {
        var fit = squad.Members.Where(m => m.Condition.IsConscious).ToList();
        if (fit.Count == 0)
            return squad.GoneTo >= 0 ? "Aufgelöst, der letzte Mann ist beim Nachbartrupp" : squad.Members.Any(Captives.IsStillThere) ? ToFree : "Alle ausgefallen";
        // The player has just asked for something that cannot be done: that is what he wants to know now.
        if (squad.Reasons.Refusal is { } refusal) return refusal;
        // Nobody is left who could walk: no order to go anywhere will do anything.
        if (fit.TrueForAll(m => m.Condition.Wound == Wound.Severe)) return "Nur noch Schwerverwundete, brauchen einen Sanitäter";
        // What is said of men who have lost their nerve is what the player sees them do: only those who run flee.
        if (fit.Count(m => m.Condition.Spirit == Spirit.Broken) * 2 > fit.Count)
        {
            if (fit.Count(m => m.Velocity.LengthSquared() > 0.05f) * 2 >= fit.Count) return "Flieht";
            return squad.IsUnderFire(QuietSeconds)
                ? squad.Tactics.Drill == Drill.BreakAway ? "In Panik, kommt nicht weg: Feuerschutz oder Rauch hilft"
                    : "In Panik, hört nur noch auf „Zurückziehen“: Feuerschutz oder Rauch hilft"
                : "In Panik, fängt sich in Ruhe wieder: ein Trupp daneben hilft";
        }
        // Ordered into a house and not in it: the player wants to know why before anything else.
        if (squad.HasDestination && world.Map.HouseAt(squad.OrderCentre) is { } house && fit.Exists(man => man.Shuns(house)))
            return "Weicht dem Panzer aus, geht danach zurück ins Haus";
        // Held down, the squad says what it is doing about it, or what would get it out.
        var down = fit.Where(m => m.Condition.Pressure >= Pressure.Pinned).ToList();
        if (down.Count * 2 >= fit.Count)
        {
            if (down.Exists(m => m.Action is MoveAction { Kind: ActionKind.FollowOrder })) return "Liegt unter Feuer, kriecht aus der Schusslinie";
            // At a wall or a window they kneel behind it: nobody lies there.
            var isLying = down.Count(m => m.Stance == Stance.Prone) * 2 >= down.Count;
            if (squad.Tactics.Drill == Drill.BreakAway)
                return isLying ? "Liegt unter Feuer fest: Feuerschutz oder Rauch hilft" : "Wird niedergehalten: Feuerschutz oder Rauch hilft";
            return isLying ? "Liegt unter Feuer fest: Feuerschutz, Rauch oder „Zurückziehen“ hilft" : "Wird niedergehalten: Feuerschutz, Rauch oder „Zurückziehen“ hilft";
        }
        if (fit.All(m => m.Weapon.Total == 0)) return "Keine Munition";
        if (squad.IsLeaderless) return "Truppführer ausgefallen";
        if (squad.Tactics.Report is { } report) return report;
        if (squad.Tactics.HasWorkWaiting) return WorkWaits;
        if (squad.Reasons.IsCutOff && squad.HasDestination) return "Findet keinen Weg zum Ziel";
        if (world.Drones.TeamOf(squad)?.Obstacle is { } obstacle) return obstacle;
        if (LeftBehind((squad.Vehicle?.Riders ?? squad).Members) is { } left) return left;
        if (squad.Vehicle is { Riding: Riding.GettingIn, Way: not null }) return "Wartet, bis alle eingestiegen sind";
        if (squad.Queue.WaitsForRiders) return "Wartet auf einen Trupp, der hier noch einsteigen soll";
        if (squad.Members.Any(Captives.IsStillThere)) return ToFree;
        if (squad.IsUnderFire(5)) return "Unter Beschuss";
        // Told to run and walking: the player shall see that it is breath they lack, not will.
        if (squad.Order?.Approach == Approach.Fast && squad.AverageRemaining > OnTheWayMetres && fit.Count(m => m.Condition.IsTired) * 2 >= fit.Count)
            return "Außer Atem, rennt gleich weiter";
        if (world.Crossings.WordOf(squad) is { } word) return word;
        return world.Operation?.Working.Contains(squad.Id) == true ? "Baut" : null;
    }

    private static string? LeftBehind(IReadOnlyList<Soldier> men)
    {
        var left = men.Where(man => man.IsLeftBehind).ToList();
        return left.Count == 0 ? null
            : left.Exists(man => man.Condition.Wound < Wound.Severe) ? "Männer zurückgeblieben, kommen zu Fuß nach"
            : "Schwerverletzter zurückgeblieben, braucht einen Sanitäter";
    }

    private static SimEvent? Filter(World world, SimEvent simEvent, int player, HashSet<int> seen)
    {
        switch (simEvent)
        {
            case ShotEvent shot when world.Soldiers[shot.SoldierId].Squad.Player != player && !seen.Contains(shot.SoldierId):
                var length = Vector3.Distance(shot.From, shot.To);
                var from = Vector3.Lerp(shot.To, shot.From, MathF.Min(1, VisibleFlight / length));
                return shot with { SoldierId = -1, From = from };
            // Its tail shines, so everybody sees the last of its flight.
            case RocketEvent rocket when world.Soldiers[rocket.SoldierId].Squad.Player != player && !seen.Contains(rocket.SoldierId):
                var share = MathF.Min(1, VisibleFlight / Vector3.Distance(rocket.From, rocket.To));
                return rocket with { SoldierId = -1, From = Vector3.Lerp(rocket.To, rocket.From, share), Seconds = rocket.Seconds * share };
            case CannonEvent shell when world.Soldiers[shell.SoldierId].Squad.Player != player && !seen.Contains(shell.SoldierId):
                var part = MathF.Min(1, VisibleFlight / Vector3.Distance(shell.From, shell.To));
                return shell with { SoldierId = -1, From = Vector3.Lerp(shell.To, shell.From, part), Seconds = shell.Seconds * part };
            // Nobody sees a bomb coming, and a tube out of sight only gives itself away by its thump.
            case MortarEvent bomb when world.Soldiers[bomb.SoldierId].Squad.Player != player && !seen.Contains(bomb.SoldierId):
                return null;
            case CallEvent call when world.Soldiers[call.SoldierId].Squad.Player != player:
                return null;
            // A grenade is seen coming by those it is meant for, and by whoever watches the thrower.
            case GrenadeEvent grenade when world.Soldiers[grenade.SoldierId].Squad.Player != player && !seen.Contains(grenade.SoldierId)
                && !world.Soldiers.Any(s => s.Squad.Player == player && s.Condition.IsConscious
                    && Vector2.Distance(s.Position, new Vector2(grenade.To.X, grenade.To.Z)) < 15):
                return null;
            case GrenadeEvent grenade when world.Soldiers[grenade.SoldierId].Squad.Player != player && !seen.Contains(grenade.SoldierId):
                return grenade with { SoldierId = -1 };
            case NewsEvent news when news.Player != player:
                return null;
            case RadioEvent report when world.Soldiers[report.SoldierId].Squad.Player != player:
                return null;
            case ThrownEvent thrown when world.Soldiers[thrown.SoldierId].Squad.Player != player && !seen.Contains(thrown.SoldierId):
                return null;
            case CasualtyEvent casualty when world.Soldiers[casualty.SoldierId].Squad.Player != player && !seen.Contains(casualty.SoldierId):
                return null;
            default:
                return simEvent;
        }
    }
}
