using System.Numerics;

namespace Bounding.Sim;

/// <summary>What the leader settles with other squads over the radio: asking for help, answering, and helping.</summary>
internal sealed partial class Tactics
{
    private const float MedicAlreadyNear = 50;
    private const float AimsHimselfWithin = 40;
    private const float OwnMenClearance = 15;
    private const float BackAtPlaceMetres = 20;
    private const float LongestPinnedHelpSeconds = 60;
    private const float LongestStalledHelpSeconds = 120;
    private const float LongestMedicHelpSeconds = 240;
    private const int LeastShooters = 2;

    private Request? _helping;
    private int _helpingFrom;
    private Vector2 _cameFrom;

    /// <summary>
    /// What this squad says to a request: how much it could do, or why it cannot. An empty reason
    /// means it does not answer at all. An order of the player always comes first.
    /// </summary>
    public (float Worth, string? Refusal) Consider(Request request)
    {
        if (!HasLeader) return (0, "");
        var fit = squad.Fit.ToList();
        var isSameMatter = _helping is { } current && current.Asker == request.Asker && current.Need == request.Need;
        if (!isSameMatter && (_helping is not null || _supported is not null))
            return (0, _helping?.Need == Need.Medic ? "Versorgen noch Verwundete." : "Geben schon Feuerschutz.");
        if (Drill is Drill.Flank or Drill.Assault) return (0, "Greifen selbst an.");
        if (Drill is Drill.BreakAway or Drill.Regroup) return (0, "");
        var isPinned = fit.Count(m => m.Condition.Pressure >= Pressure.Pinned) * 2 >= fit.Count;
        if (isPinned || squad.Leader!.Condition.Pressure >= Pressure.Pinned) return (0, "Liegen selbst fest.");

        // On its way by order a squad stops for others only if it may decide for itself, or if they share the order.
        var isOnTheWay = squad.HasDestination && !_hasGivenUp && fit.Any(HasWayToGo);
        var isBound = Freedom == Freedom.Tight || squad.Order?.Approach == Approach.Fast;
        if (isOnTheWay && isBound && !SharesOrderWith(request.Asker)) return (0, "Eigener Auftrag geht vor.");
        // Whoever attacks alongside does not stop because the other one is stuck. His own advance helps more.
        if (isOnTheWay && request.Occasion == Occasion.Stalled) return (0, SharesOrderWith(request.Asker) ? "" : "Eigener Auftrag geht vor.");

        return request.Need == Need.Medic ? ConsiderTending(request, isSameMatter) : ConsiderCovering(request, fit, isSameMatter);
    }

    private (float Worth, string? Refusal) ConsiderCovering(Request request, List<Soldier> fit, bool isSameMatter)
    {
        var fireRule = squad.Order?.FireRule ?? FireRule.Free;
        if (fireRule == FireRule.Hold || (fireRule == FireRule.ReturnFire && !squad.IsUnderFire(10))) return (0, "Haben Feuerverbot.");
        if (fit.Sum(m => m.Weapon.SpareMagazines) < fit.Count) return (0, "Munition knapp.");
        var shooters = fit.Where(m => CanFireAt(m, request.Place)).Sum(m => m.Weapon.Type == WeaponType.MachineGun ? 4 : 1);
        if (shooters < LeastShooters) return (0, "Kein Schussfeld.");
        return (shooters + (isSameMatter ? 100 : 0) - Vector2.Distance(squad.Centre, request.Place) / 100, null);
    }

    private (float Worth, string? Refusal) ConsiderTending(Request request, bool isSameMatter)
    {
        if (squad.IsUnderFire(5)) return (0, "Liegen selbst fest.");
        if (_casualties.IsBusy && !isSameMatter) return (0, "Versorgen noch Verwundete.");
        var map = world.Map;
        if (!map.AreConnected(map.CellOf(squad.Leader!.Position), map.CellOf(request.Place))) return (0, "");
        return (1000 - Vector2.Distance(squad.Centre, request.Place), null);
    }

    private bool CanFireAt(Soldier man, Vector2 place) =>
        man.Weapon.Rounds + man.Weapon.SpareMagazines > 0
        && Vector2.Distance(man.Position, place) < man.Weapon.Values.Range
        && world.Combat.FiringHeight(man, place, 1) is not null;

    private bool SharesOrderWith(Squad other) => squad.Order is { } own && other.Order is { } theirs
        && Vector2.Distance(own.Target, theirs.Target) < MissionRadius;

    /// <summary>Takes the request on. The answer on the radio follows a moment later.</summary>
    public void Help(Request request)
    {
        if (_helping is { } old && old.Asker == request.Asker && old.Need == request.Need)
        {
            // The same help for the same squad goes on, and the new call gets its answer.
            _helpingFrom = world.Tick;
            _helping = request;
            return;
        }
        _helpingFrom = world.Tick;
        if (request.Need == Need.CoveringFire)
        {
            // Covering someone else, the squad no longer waits for cover itself.
            world.Net.Withdraw(squad, Need.CoveringFire);
            Enter(Drill.Support);
            Report = null;
            _supported = request.Asker;
        }
        else
        {
            _cameFrom = squad.Centre;
            GoTo(request.Place);
        }
        _helping = request;
    }

    /// <summary>True as long as the squad is still at it. A new order of the player or trouble of its own ends it.</summary>
    public bool Helps(Request request) => _helping == request && squad.Fit.Any()
        && (request.Need != Need.CoveringFire || (Drill == Drill.Support && _supported == request.Asker));

    /// <summary>The help is no longer needed, or no longer given: back to what the squad was at.</summary>
    public void EndHelp(Request request)
    {
        if (_helping != request) return;
        _helping = null;
        if (request.Need == Need.CoveringFire)
        {
            if (Drill != Drill.Support || _supported != request.Asker) return;
            foreach (var man in squad.Fit.Where(IsFiringAtThePlace)) man.Duty = null;
            Resume();
        }
        else if (squad.Fit.Any())
        {
            if (squad.HasDestination && !_hasGivenUp) squad.Assign([.. squad.Fit], squad.OrderCentre, squad.OrderFacing, squad.Formation);
            else GoTo(_cameFrom);
        }
    }

    /// <summary>Whether this squad, having asked, still needs what it asked for.</summary>
    public bool StillNeeds(Request request)
    {
        if (squad.Leader is null) return false;
        var seconds = (world.Tick - request.Tick) * Simulation.TickSeconds;
        return request.Occasion switch
        {
            Occasion.Flank => Drill is Drill.Flank or Drill.Assault,
            Occasion.Pinned => seconds < LongestPinnedHelpSeconds && squad.IsUnderFire(10),
            Occasion.Stalled => seconds < LongestStalledHelpSeconds && _supported is null && Drill is Drill.Support or Drill.Bounding,
            Occasion.BreakAway => Drill == Drill.BreakAway,
            _ => seconds < LongestMedicHelpSeconds
                && squad.Members.Any(m => m.Condition is { IsConscious: false, IsAlive: true, IsBleeding: true }),
        };
    }

    /// <summary>The supported squad goes in: nobody fires blindly at the place any more.</summary>
    public void ShiftFire()
    {
        foreach (var man in squad.Fit.Where(IsFiringAtThePlace))
        {
            man.Duty = null;
            man.Reconsider();
        }
    }

    private static bool IsFiringAtThePlace(Soldier man) => man.Duty is { Kind: ActionKind.SuppressiveFire, IsDirect: false };

    /// <summary>What the leader has to settle with other squads at this moment.</summary>
    private void Liaise()
    {
        ConfirmSupport();
        // A man who lies bleeding is reason enough to call again, also when nobody reported him.
        if (squad.Members.Any(m => m.Condition is { IsConscious: false, IsAlive: true, IsBleeding: true })) AskForMedic("Erbitten Sanitäter.");
    }

    /// <summary>Says on the radio that the help stands, once the call has been heard and taken in.</summary>
    private void ConfirmSupport()
    {
        if (_helping is not { } request || !Helps(request)) return;
        if (request.Need == Need.Medic && Drill == Drill.March && Vector2.Distance(squad.WayEnd, request.Place) > BackAtPlaceMetres
            && Vector2.Distance(squad.Centre, request.Place) > BackAtPlaceMetres) GoTo(request.Place);
        if (request.Standing.Contains(squad) || world.Tick - _helpingFrom < World.Ticks(Balance.Default.Perception.RadioSeconds)) return;
        request.Standing.Add(squad);
        _hasConfirmed = true;
        world.ReportOnce(squad, request.Need == Need.Medic ? "Sanitäter kommt." : "Feuerschutz steht.", request.Asker);
    }

    /// <summary>
    /// While covering: whoever knows of an enemy there aims at him on his own. The others fire at
    /// the place they were told, unless own men are close to it.
    /// </summary>
    private void KeepCovering()
    {
        if (_helping is not { Need: Need.CoveringFire, IsFireShifted: false } request || !_hasConfirmed) return;
        var place = request.Place;
        foreach (var other in world.Soldiers)
        {
            if (other.Squad.Player == squad.Player && other.Squad != squad && other.Condition.IsAlive
                && Vector2.Distance(other.Position, place) < OwnMenClearance) return;
        }
        foreach (var man in squad.Fit)
        {
            if (man.Duty is not null || man.Weapon.SpareMagazines < 2 || man.Condition.Spirit == Spirit.Broken) continue;
            if (man.Knowledge.Contacts.Any(c => c.Uncertainty <= Rules.CertainContact && Vector2.Distance(c.Position, place) < AimsHimselfWithin)) continue;
            if (!CanFireAt(man, place)) continue;
            man.Duty = new SuppressDuty(world, man, place, isDirect: false);
            man.Reconsider();
        }
    }

    /// <summary>Asks the others to keep the enemy down, in the given words. False when the squad says nothing.</summary>
    private bool AskForCover(Occasion occasion, string words)
    {
        if (squad.Type == SquadType.Medic || Mind.MostUrgent(Certain(squad.Leader), squad.Centre) is not { } enemy) return false;
        return world.Net.Ask(squad, Need.CoveringFire, occasion, enemy.Position, words) is not null;
    }

    /// <summary>Calls for the medics unless they are with the squad anyway. False when the squad says nothing.</summary>
    private bool AskForMedic(string words)
    {
        if (squad.Type == SquadType.Medic || squad.Leader is not { } leader) return false;
        var centre = squad.Centre;
        var isNear = world.Squads.Any(other => other.Player == squad.Player && other.Type == SquadType.Medic
            && other.Leader is not null && Vector2.Distance(other.Centre, centre) < MedicAlreadyNear);
        return !isNear && world.Net.Ask(squad, Need.Medic, Occasion.Wounded, leader.Position, words) is not null;
    }

    /// <summary>Walks the squad to a place without changing what the player ordered.</summary>
    private void GoTo(Vector2 place)
    {
        var fit = squad.Fit.ToList();
        if (fit.Count > 0) squad.Assign(fit, place, Formations.Facing(place - squad.Centre + new Vector2(0.01f, 0)), squad.Formation);
    }
}
