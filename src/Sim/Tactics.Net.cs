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
    private const float LongestJoinSeconds = 300;
    private const float BesideMetres = 20;
    private const float DetourMetres = 120;
    private const float HandOverMetres = 25;
    private const float SecondsBetweenAmmunitionCalls = 180;
    private const int LeastMagazinesToShare = 4;
    private const int LeastToSend = 3;
    private const float SecondsBetweenRuns = 5;
    private const int MagazinesToFillUpTo = 3;
    private const int LeastToJoin = 4;
    private const int LeastShooters = 2;

    private Request? _helping;
    private int _helpingFrom;
    private Vector2 _cameFrom;
    private Vector2 _goingTo;
    private int _nextAmmunitionCall;
    private int _nextRun;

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
        {
            // Already at work for the very squad that calls, there is nothing to explain.
            if (_helping?.Asker == request.Asker) return (0, "");
            return (0, _helping?.Need switch
            {
                Need.Medic => "Versorgen noch Verwundete.",
                Need.Reinforcement => "Sind schon als Verstärkung unterwegs.",
                Need.Ammunition => "Bringen schon Munition.",
                _ => "Geben schon Feuerschutz.",
            });
        }
        if (Drill is Drill.Flank or Drill.Assault or Drill.Clear) return (0, "Greifen selbst an.");
        // Told to dig in, the squad stays at its work. It would not take it up again afterwards.
        if (Drill == Drill.Build) return (0, "Eigener Auftrag geht vor.");
        if (Drill is Drill.BreakAway or Drill.Regroup) return (0, "");
        var isPinned = fit.Count(m => m.Condition.Pressure >= Pressure.Pinned) * 2 >= fit.Count;
        if (isPinned || squad.Leader!.Condition.Pressure >= Pressure.Pinned) return (0, "Liegen selbst fest.");

        // An order of the player comes first: on its way a squad does not stop for others. Only squads
        // that share an order settle between them who goes round and who covers.
        var isOnTheWay = squad.HasDestination && !IsOffOrder && fit.Any(HasWayToGo);
        var shares = SharesOrderWith(request.Asker);
        // Medics take the detour to the wounded and go on to their goal afterwards, unless they were
        // told to hurry or to do exactly as ordered.
        var mayDetour = request.Need == Need.Medic && Freedom != Freedom.Tight
            && (squad.Order?.Approach ?? squad.Conduct.Approach) != Approach.Fast
            && Vector2.Distance(squad.Centre, request.Place) < DetourMetres;
        if (isOnTheWay && !mayDetour && !(shares && request.Occasion == Occasion.Flank)) return (0, shares ? "" : "Eigener Auftrag geht vor.");
        // A mission drawn on the map has given every squad its part. Nobody leaves it for somebody else.
        if (squad.Mission is not null && !(shares && request.Occasion == Occasion.Flank)) return (0, shares ? "" : "Eigener Auftrag geht vor.");

        return request.Need switch
        {
            Need.Medic => ConsiderTending(request, isSameMatter),
            Need.Smoke => _casualties.CanLay(request.Place, request.Enemy ?? request.Place) ? (1000 - Vector2.Distance(squad.Centre, request.Place), null)
                : (0, _casualties.HasSmoke ? "" : "Kein Rauch mehr."),
            Need.Reinforcement => ConsiderJoining(request, fit, isOnTheWay),
            Need.Ammunition => ConsiderSupplying(request, fit, isOnTheWay),
            _ => ConsiderCovering(request, fit, isSameMatter),
        };
    }

    private (float Worth, string? Refusal) ConsiderJoining(Request request, List<Soldier> fit, bool isOnTheWay)
    {
        if (squad.IsInCombat) return (0, "Stehen unter Feuer.");
        // Whoever was told to go somewhere or to do exactly as ordered stays with that.
        if (isOnTheWay || Freedom == Freedom.Tight) return (0, "Eigener Auftrag geht vor.");
        var map = world.Map;
        var isReachable = map.AreConnected(map.CellOf(squad.Leader!.WayOut), map.CellOf(request.Asker.Centre));
        if (Strength(fit) < LeastToJoin || !isReachable) return (0, "");
        return (1000 - Vector2.Distance(squad.Centre, request.Asker.Centre), null);
    }

    private (float Worth, string? Refusal) ConsiderSupplying(Request request, List<Soldier> fit, bool isOnTheWay)
    {
        if (squad.IsInCombat) return (0, "Stehen unter Feuer.");
        if (isOnTheWay || Freedom == Freedom.Tight) return (0, "Eigener Auftrag geht vor.");
        // Only what both carry can change hands, and the squad keeps enough for itself.
        var kinds = request.Asker.Fit.Select(m => m.Weapon.Type).ToHashSet();
        var men = fit.Where(m => kinds.Contains(m.Weapon.Type)).ToList();
        if (men.Count == 0) return (0, "");
        if (men.Sum(m => m.Weapon.SpareMagazines) < men.Count * LeastMagazinesToShare) return (0, "Munition knapp.");
        var map = world.Map;
        if (!map.AreConnected(map.CellOf(squad.Leader!.WayOut), map.CellOf(request.Asker.Centre))) return (0, "");
        return (1000 - Vector2.Distance(squad.Centre, request.Asker.Centre), null);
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
        if (!map.AreConnected(map.CellOf(squad.Leader!.WayOut), map.CellOf(request.Place))) return (0, "");
        return (1000 - Vector2.Distance(squad.Centre, request.Place), null);
    }

    private bool CanFireAt(Soldier man, Vector2 place) =>
        man.Weapon.Total > 0
        && Vector2.Distance(man.Position, place) < man.Weapon.Values.Range
        && world.Combat.FiringHeight(man, place, 1) is not null;

    private bool SharesOrderWith(Squad other) => (squad.Mission is not null && other.Mission == squad.Mission)
        || (squad.Order is { } own && other.Order is { } theirs && Vector2.Distance(own.Target, theirs.Target) < MissionRadius);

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
        if (request.Need == Need.Smoke)
        {
            _casualties.LaySmoke(request.Place, request.Enemy ?? request.Place, isDirect: true);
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
            _goingTo = request.Need switch { Need.Medic => request.Place, Need.Ammunition => Behind(request), _ => Beside(request) };
            GoTo(_goingTo, request.Need == Need.Reinforcement ? request.Place : null);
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
            if (squad.HasDestination && !IsOffOrder) squad.Assign([.. squad.Fit], squad.OrderCentre, squad.OrderFacing, squad.Formation);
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
            Occasion.Outnumbered => seconds < LongestJoinSeconds && squad.IsInCombat,
            Occasion.Low => seconds < LongestJoinSeconds && !request.IsSettled && IsLowOnAmmunition(squad.Fit.ToList()),
            _ => seconds < LongestMedicHelpSeconds
                && squad.Members.Any(NeedsMedic),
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
        HandOver();
        // Such a man is reason enough to call again, also when nobody reported him.
        if (squad.Members.Any(NeedsMedic)) AskForMedic("Erbitten Sanitäter.");
        AskForReinforcement();
    }

    /// <summary>
    /// Holding a place under fire against more than the squad can deal with, or with half of it
    /// down, the leader calls for another squad to come up beside him.
    /// </summary>
    private void AskForReinforcement()
    {
        if (squad.Type == SquadType.Medic || !squad.IsUnderFire(10) || Drill is Drill.Flank or Drill.Assault or Drill.BreakAway or Drill.Regroup) return;
        var fit = squad.Fit.ToList();
        if (squad.HasDestination && !IsOffOrder && fit.Any(HasWayToGo)) return;
        var threats = Certain(squad.Leader);
        if (Mind.MostUrgent(threats, squad.Centre) is not { } enemy) return;
        var strength = threats.Sum(c => c.Kind == ContactKind.MachineGun ? 4 : 1);
        if (strength <= Strength(fit) && fit.Count * 2 > squad.Members.Count) return;
        world.Net.Ask(squad, Need.Reinforcement, Occasion.Outnumbered, enemy.Position, "Erbitten Verstärkung.");
    }

    /// <summary>The place a little behind the squad that asked, away from its enemy.</summary>
    private Vector2 Behind(Request request)
    {
        var centre = request.Asker.Centre;
        var back = request.Enemy is { } enemy ? Vector2.Normalize(centre - enemy + new Vector2(0.01f, 0)) : Vector2.Normalize(squad.Centre - centre + new Vector2(0.01f, 0));
        return Vector2.Clamp(centre + back * (HandOverMetres / 2), new Vector2(2, 2), new Vector2(world.Map.Width - 2, world.Map.Depth - 2));
    }

    private static bool IsLowOnAmmunition(List<Soldier> fit) => fit.Sum(m => m.Weapon.SpareMagazines) < fit.Count;

    /// <summary>Says that ammunition runs low, and asks for some when there is somebody to ask. Asks again after a while.</summary>
    private void ReportAmmunition(List<Soldier> fit)
    {
        var isLow = IsLowOnAmmunition(fit);
        if (isLow && (!_isLowOnAmmunition || world.Tick >= _nextAmmunitionCall))
        {
            _nextAmmunitionCall = world.Tick + World.Ticks(SecondsBetweenAmmunitionCalls);
            var enemy = Mind.MostUrgent(Certain(squad.Leader!), squad.Centre)?.Position;
            var isAsked = squad.Type != SquadType.Medic
                && world.Net.Ask(squad, Need.Ammunition, Occasion.Low, squad.Centre, "Munition knapp. Erbitten Munition.", towards: enemy) is not null;
            if (!isAsked && !_isLowOnAmmunition) world.Report(squad, "Munition knapp.");
        }
        _isLowOnAmmunition = isLow;
    }

    /// <summary>In a quiet moment one man goes for ammunition for all, if there is a place for it near enough.</summary>
    private void SendForAmmunition(List<Soldier> fit)
    {
        if (world.Tick < _nextRun) return;
        _nextRun = world.Tick + World.Ticks(SecondsBetweenRuns);
        var rules = Balance.Default.Ammunition;
        if (Freedom == Freedom.Tight || Drill != Drill.March || fit.Count < LeastToSend || squad.IsInCombat || squad.IsUnderFire(rules.QuietSeconds)) return;
        if (fit.Exists(man => man.Duty is not null || HasWayToGo(man) || man.Knowledge.Contacts.Any(contact => contact.IsVisible))) return;
        if (!Ammunition.IsNeeded(fit) || world.Ammunition.IsSupplied(squad.Player, squad.Centre)) return;
        if (world.Ammunition.Nearest(squad.Player, squad.Centre, squad.Leader!.Knowledge.Contacts) is not { } depot) return;
        var runner = fit.Where(man => man != squad.Leader && man.Gear is null && man.Weapon.Type != WeaponType.MachineGun
                && man.Condition is { Wound: Wound.None, Spirit: Spirit.Steady, Pressure: Pressure.Calm })
            .MinBy(man => Vector2.Distance(man.Position, depot));
        if (runner is null) return;
        runner.Duty = new FetchAmmunitionDuty(world, depot, runner.Position);
        world.Report(squad, "Munition kommt.");
    }

    /// <summary>Arrived with the ammunition: every weapon both squads carry is filled up from what this squad can spare.</summary>
    private void HandOver()
    {
        if (_helping is not { Need: Need.Ammunition, IsSettled: false } request || !request.Standing.Contains(squad)) return;
        if (Vector2.Distance(squad.Centre, request.Asker.Centre) > HandOverMetres) return;
        foreach (var kind in squad.Fit.Select(m => m.Weapon.Type).Distinct().ToList())
        {
            var givers = squad.Fit.Where(m => m.Weapon.Type == kind).ToList();
            var takers = request.Asker.Fit.Where(m => m.Weapon.Type == kind).ToList();
            if (takers.Count == 0) continue;
            // Half of what the squad has stays with it.
            var spare = givers.Sum(m => m.Weapon.SpareMagazines) / 2;
            while (spare > 0 && takers.MinBy(m => m.Weapon.SpareMagazines) is { Weapon.SpareMagazines: < MagazinesToFillUpTo } taker)
            {
                givers.MaxBy(m => m.Weapon.SpareMagazines)!.Weapon.SpareMagazines--;
                taker.Weapon.SpareMagazines++;
                spare--;
            }
        }
        request.IsSettled = true;
        world.Report(squad, "Munition übergeben.", request.Asker);
    }

    /// <summary>The place next to the squad that asked, on the side this squad comes from.</summary>
    private Vector2 Beside(Request request)
    {
        var centre = request.Asker.Centre;
        var ahead = Vector2.Normalize(request.Place - centre + new Vector2(0.01f, 0));
        var aside = new Vector2(-ahead.Y, ahead.X) * BesideMetres;
        var place = Vector2.Distance(centre + aside, squad.Centre) < Vector2.Distance(centre - aside, squad.Centre) ? centre + aside : centre - aside;
        return Vector2.Clamp(place, new Vector2(2, 2), new Vector2(world.Map.Width - 2, world.Map.Depth - 2));
    }

    /// <summary>Says on the radio that the help stands, once the call has been heard and taken in.</summary>
    private void ConfirmSupport()
    {
        if (_helping is not { } request || !Helps(request)) return;
        // Whatever the squad got into on its way, it goes on to where it is needed.
        if (request.Need != Need.CoveringFire && Drill == Drill.March && Vector2.Distance(squad.WayEnd, _goingTo) > BackAtPlaceMetres
            && Vector2.Distance(squad.Centre, _goingTo) > BackAtPlaceMetres) GoTo(_goingTo, request.Need == Need.Reinforcement ? request.Place : null);
        if (request.Standing.Contains(squad) || world.Tick - _helpingFrom < World.Ticks(Balance.Default.Perception.RadioSeconds)) return;
        request.Standing.Add(squad);
        _hasConfirmed = true;
        world.ReportOnce(squad, request.Need switch
        {
            Need.Medic => "Sanitäter kommt.",
            Need.Reinforcement => "Verstärkung kommt.",
            Need.Ammunition => "Munition kommt.",
            _ => "Feuerschutz steht.",
        }, request.Asker);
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

    /// <summary>He bleeds to death without help, or can only fight again once a medic has treated him.</summary>
    private static bool NeedsMedic(Soldier man) =>
        Medical.NeedsCare(man) && (man.Condition.Wound == Wound.Severe || man.Condition is { IsConscious: false, IsBleeding: true });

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
    /// <param name="front">What the men are to face there, or null for the way they came.</param>
    private void GoTo(Vector2 place, Vector2? front = null)
    {
        var fit = squad.Fit.ToList();
        if (fit.Count == 0) return;
        var facing = Formations.Facing((front ?? place) - (front is null ? squad.Centre : place) + new Vector2(0.01f, 0));
        squad.Assign(fit, place, facing, front is null ? squad.Formation : Formation.Line);
    }
}
