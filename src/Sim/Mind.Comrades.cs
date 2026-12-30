using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// What one man does for the man next to him without the leader telling him to, whichever squad
/// that man belongs to.
/// </summary>
internal sealed partial class Mind
{
    /// <summary>So far a man goes on his own for a comrade who lies bleeding, and so far when he is to hold his place exactly.</summary>
    private const float TendMetres = 20;
    private const float TendMetresTight = 8;

    /// <summary>What he knew of an enemy this long ago still tells him whether the place is in view.</summary>
    private const float TendThreatSeconds = 30;
    private const float SecondsBetweenLooksForWounded = 1;

    private int _nextLookForWounded;

    /// <summary>
    /// A man of another squad lies there unconscious and bleeds, and nobody is on his way to him:
    /// whoever is nearest and has his hands free goes over and stops the bleeding, as long as no
    /// enemy he knows of looks at the place. The leader sends men only to those of his own squad.
    /// </summary>
    private void ConsiderWounded()
    {
        if (self.Duty is not null || world.Tick < _nextLookForWounded) return;
        _nextLookForWounded = world.Tick + World.Ticks(SecondsBetweenLooksForWounded);
        if (Condition is not { Spirit: Spirit.Steady, Wound: < Wound.Severe, Pressure: < Pressure.Pinned } || self.Rescuer is not null) return;
        // The gun keeps firing, and the leader leads, unless there is hardly anybody left to lead.
        var fit = self.Squad.Fit.Count();
        if (IsGunner || (self == self.Squad.Leader && fit > 2)) return;
        // Never more than a third of a squad is away with the wounded. Medics have no other task.
        if (self.Squad.Type != SquadType.Medic && fit > 2
            && (self.Squad.Members.Count(m => m.Duty?.Kind is ActionKind.Rescue or ActionKind.CarryStretcher) + 1) * 3 > fit) return;
        foreach (var contact in self.Knowledge.All)
            if (contact.IsVisible && IsAtHand(contact)) return;

        var reach = Freedom == Freedom.Tight ? TendMetresTight : TendMetres;
        Soldier? found = null;
        foreach (var other in world.Soldiers)
        {
            // The men of his own squad are the leader's to send for: he has smoke laid first and counts who is away.
            if (other.Squad == self.Squad || other.Squad.Player != self.Squad.Player || other.Vehicle is not null || other.IsCarried) continue;
            if (other.Condition is not { IsConscious: false, IsAlive: true, IsBleeding: true, IsEvacuated: false, IsCaptive: false }) continue;
            var distance = Vector2.Distance(other.Position, self.Position);
            if (distance > reach || Medical.IsSeenTo(other, world)) continue;
            if (!world.Map.AreConnected(world.Map.CellOf(self.WayOut), world.Map.CellOf(other.WayOut))) continue;
            (found, reach) = (other, distance);
        }
        if (found is not { } victim || IsInView(victim)) return;
        // Like a man the leader sends, he first drags him out of the line of fire if the enemy is known.
        var threats = self.Knowledge.Contacts.Where(contact => contact.Uncertainty <= UncertainContactLimit).ToList();
        self.Duty = new RescueDuty(world, victim, self.Squad.Tactics.SafePlaceFor(victim, self, threats), RescueKind.Bandage, isDirect: false);
        world.Say(self, "Ich hole ihn!");
    }

    /// <summary>So close a man hears what the one next to him says in a fight, and so often that one says it.</summary>
    private const float SteadyMetres = 12;
    private const float SecondsBetweenSteadying = 20;

    /// <summary>One voice at a time: so long nobody else talks to a man who has just been spoken to.</summary>
    private const float SteadiedSeconds = 10;

    /// <summary>A word from the man next to him is worth this share of what the leader's is.</summary>
    private const float ComradeShare = 0.6f;

    private int _nextSteadying;

    /// <summary>
    /// A steady man talks to the comrade next to him who has lost his nerve, whichever squad
    /// that one is from. It costs him nothing but breath, so he does it besides whatever else he does.
    /// </summary>
    private void SteadyComrade()
    {
        if (world.Tick < _nextSteadying) return;
        if (Condition is not { Spirit: Spirit.Steady, Wound: < Wound.Severe, Pressure: < Pressure.Pinned }) return;
        Soldier? shaken = null;
        var nearest = SteadyMetres;
        foreach (var other in world.Soldiers)
        {
            if (other == self || other.Squad.Player != self.Squad.Player || other.Vehicle is not null || other.IsAway) continue;
            if (other.Condition is not { IsConscious: true, Spirit: Spirit.Broken } || other.Storey != self.Storey || world.Tick < other.SteadiedUntil) continue;
            var distance = Vector2.Distance(other.Position, self.Position);
            if (distance > nearest) continue;
            (shaken, nearest) = (other, distance);
        }
        if (shaken is null) return;
        _nextSteadying = world.Tick + World.Ticks(SecondsBetweenSteadying);
        shaken.SteadiedUntil = world.Tick + World.Ticks(SteadiedSeconds);
        world.Say(self, "Bleib bei mir!");
        shaken.Condition.ChangeMorale(Balance.Default.Morale.Rallied * ComradeShare);
    }

    /// <summary>A magazine can be thrown this far.</summary>
    internal const float ThrowMetres = 8;

    /// <summary>So long a call for ammunition counts for those who heard it, and so long he waits before he calls again.</summary>
    internal const float AmmunitionCallSeconds = 15;
    private const float SecondsBetweenAmmunitionCalls = 30;

    /// <summary>For the magazines of a man who is down nobody goes further than this, and only when it is quiet.</summary>
    private const float FetchMetres = 20;
    private const float FetchQuietSeconds = 10;
    private const float SecondsBetweenFetches = 5;

    private int _nextAmmunitionCall;
    private int _nextFetch;

    /// <summary>
    /// Down to his last magazine he calls for one, and the man next to him who has two to spare
    /// throws one over. When it is quiet, whoever is short takes what a man who is down no longer needs.
    /// </summary>
    private void ConsiderAmmunition()
    {
        var weapon = self.Weapon;
        var isOnLast = weapon.SpareMagazines == 0 && !weapon.CanFillMagazine;
        if (isOnLast && world.Tick >= _nextAmmunitionCall && Condition.Spirit != Spirit.Broken
            && world.Soldiers.Exists(other => CanSpare(other) && Vector2.Distance(other.Position, self.Position) <= ThrowMetres))
        {
            _nextAmmunitionCall = world.Tick + World.Ticks(SecondsBetweenAmmunitionCalls);
            self.CalledForAmmunition = world.Tick;
            world.Say(self, "Munition!");
        }

        if (self.Duty is not null || Condition is not { Spirit: not Spirit.Broken, Wound: < Wound.Severe, Pressure: < Pressure.Pinned }) return;
        if (self.Action is GiveMagazineAction or TakeMagazinesAction)
        {
            var running = self.Action;
            Offer(ActionKind.FetchAmmunition, 1, () => running, Rules.RoleBonus);
            return;
        }
        if (weapon.SpareMagazines >= 2 && FindManInNeed() is { } taker)
        {
            Offer(ActionKind.FetchAmmunition, 1, () => new GiveMagazineAction(world, taker), Rules.RoleBonus);
            return;
        }

        if (weapon.SpareMagazines > 1 || weapon.SpareMagazines >= weapon.Values.SpareMagazines || world.Tick < _nextFetch) return;
        if (self.OrderedPlace is not null || Condition.Pressure > Pressure.Calm || self.Squad.IsUnderFire(FetchQuietSeconds) || self.Squad.IsInCombat) return;
        _nextFetch = world.Tick + World.Ticks(SecondsBetweenFetches);
        if (FindMagazines() is not { } source) return;
        Offer(ActionKind.FetchAmmunition, 1, () => new TakeMagazinesAction(world, source));
    }

    /// <summary>Whoever has two magazines to spare for this weapon can give one away and keep one.</summary>
    private bool CanSpare(Soldier other) =>
        other != self && other.Squad.Player == self.Squad.Player && other.Vehicle is null && other.Condition.IsConscious && !other.IsAway
        && other.Weapon.Type == self.Weapon.Type && other.Weapon.SpareMagazines >= 2 && other.Storey == self.Storey;

    /// <summary>The nearest man within a throw who has called for a magazine for a weapon like his own.</summary>
    private Soldier? FindManInNeed()
    {
        Soldier? found = null;
        var nearest = ThrowMetres;
        var since = world.Tick - World.Ticks(AmmunitionCallSeconds);
        foreach (var other in world.Soldiers)
        {
            if (other == self || other.CalledForAmmunition <= 0 || other.CalledForAmmunition < since) continue;
            if (other.Squad.Player != self.Squad.Player || !other.Condition.IsConscious || other.Vehicle is not null) continue;
            if (other.Weapon.Type != self.Weapon.Type || other.Weapon.SpareMagazines > 0 || other.Storey != self.Storey) continue;
            var distance = Vector2.Distance(other.Position, self.Position);
            if (distance > nearest) continue;
            (found, nearest) = (other, distance);
        }
        return found;
    }

    /// <summary>The nearest man of his own side who is down with magazines for his weapon on him, and to whom nobody else is on his way for them.</summary>
    private Soldier? FindMagazines()
    {
        Soldier? found = null;
        var nearest = FetchMetres;
        var here = world.Map.CellOf(self.WayOut);
        foreach (var other in world.Soldiers)
        {
            if (other.Squad.Player != self.Squad.Player || other.Condition.IsConscious || other.Condition.IsEvacuated || other.Condition.IsCaptive) continue;
            if (other.Weapon.Type != self.Weapon.Type || other.Weapon.SpareMagazines == 0 || other.IsCarried || other.Vehicle is not null) continue;
            var distance = Vector2.Distance(other.Position, self.Position);
            if (distance >= nearest || other.Storey != self.Storey) continue;
            if (!world.Map.AreConnected(here, world.Map.CellOf(other.WayOut))) continue;
            if (world.Soldiers.Exists(third => third != self && third.Action is TakeMagazinesAction taking && taking.Source == other)) continue;
            (found, nearest) = (other, distance);
        }
        return found;
    }

    /// <summary>Whether an enemy he has known of lately looks at where the man lies.</summary>
    private bool IsInView(Soldier victim)
    {
        var since = world.Tick - World.Ticks(TendThreatSeconds);
        foreach (var contact in self.Knowledge.All)
            if (contact.Tick >= since && world.IsSeenByAny(victim.Position, [contact], lift: victim.Lift)) return true;
        return false;
    }

    /// <summary>So long a man has to be the last of his squad before he looks for another one.</summary>
    private const float AloneSeconds = 15;

    /// <summary>So far he goes to another squad out of a fight, and so far when nothing is going on around him.</summary>
    private const float JoinMetresInFight = 100;
    private const float JoinMetresAtRest = 40;

    /// <summary>So long after the last shot from or at his squad he still counts as in a fight for this.</summary>
    private const float JoinFightSeconds = 60;

    private int _aloneSince;
    private int _nextLookForSquad;
    private bool _hasSaidGoodbye;

    /// <summary>
    /// A squad of one man is none. When everybody else of his squad is out of the fight, the last
    /// man goes over to the nearest squad of his side that has lost men itself, and belongs to
    /// it from then on. He stays where he is told to hold his place exactly, where new men come
    /// for his squad, while a comrade next to him still bleeds, and, with no fight around him, on
    /// his way to where the player has sent him.
    /// </summary>
    private void ConsiderJoining()
    {
        if (world.Tick < _nextLookForSquad) return;
        _nextLookForSquad = world.Tick + World.Ticks(1);
        var squad = self.Squad;
        if (!IsLastOfSquad())
        {
            (_aloneSince, _hasSaidGoodbye) = (0, false);
            return;
        }
        if (_aloneSince == 0) _aloneSince = world.Tick;
        if (world.Tick - _aloneSince < World.Ticks(AloneSeconds)) return;
        if (squad.StaysTogether || Freedom == Freedom.Tight) return;
        if (self.Duty is not null || self.Rescuer is not null || self.IsLeftBehind) return;
        // Who has lost his nerve or lies pinned down decides nothing. Sent off like that, more of them fell on the way.
        if (Condition is not { Spirit: not Spirit.Broken, Wound: < Wound.Severe, Pressure: < Pressure.Pinned }) return;
        foreach (var comrade in squad.Members)
            if (comrade.Condition is { IsAlive: true, IsConscious: false, IsBleeding: true, IsEvacuated: false, IsCaptive: false }
                && Vector2.Distance(comrade.Position, self.Position) <= TendMetres) return;
        if (world.Operation?.TakesInMenAt(squad.Player, self.Position) == true) return;
        var isInFight = squad.IsUnderFire(JoinFightSeconds) || squad.HasFired(JoinFightSeconds);
        if (!isInFight && self.OrderedPlace is not null) return;

        var reach = isInFight ? JoinMetresInFight : JoinMetresAtRest;
        Squad? found = null;
        foreach (var other in world.Squads)
        {
            if (other == squad || other.Player != squad.Player || other.Vehicle is not null || other.Ride is not null) continue;
            if (!other.Type.IsFighting() || other.StaysTogether || other.Room <= 0) continue;
            var distance = float.MaxValue;
            foreach (var man in other.Fit)
                if (man.Vehicle is null) distance = MathF.Min(distance, Vector2.Distance(man.Position, self.Position));
            if (distance > reach || !world.Map.AreConnected(world.Map.CellOf(self.WayOut), world.Map.CellOf(other.Gathering))) continue;
            (found, reach) = (other, distance);
        }
        if (found is null) return;
        // He says it under the name of his old squad, and goes the moment after.
        if (!_hasSaidGoodbye)
        {
            _hasSaidGoodbye = true;
            world.Report(squad, "Trupp aufgerieben. Schließe mich an.");
            return;
        }
        found.TakeIn(self);
        (_aloneSince, _hasSaidGoodbye) = (0, false);
    }

    /// <summary>True for the only man of a fighting squad on foot who is still on his feet, with nobody on his way back to it.</summary>
    private bool IsLastOfSquad()
    {
        var squad = self.Squad;
        if (self.Vehicle is not null || squad.Vehicle is not null || squad.Ride is not null || !squad.Type.IsFighting() || self.IsAway) return false;
        foreach (var member in squad.Members)
            if (member != self && member.Condition.IsConscious) return false;
        return squad.Members.Count > 1;
    }
}

/// <summary>Throws a magazine over to a comrade who called for one.</summary>
internal sealed class GiveMagazineAction(World world, Soldier taker)
    : TimedAction(ActionKind.FetchAmmunition, "Gibt einem Kameraden ein Magazin", Seconds, Stance.Kneeling)
{
    private const float Seconds = 2;
    private const float RefillSeconds = 2;

    public override Gesture Gesture => Gesture.PickingUp;

    internal override void Start(Soldier soldier)
    {
        base.Start(soldier);
        // One is enough: nobody else reaches for his pouch now.
        taker.CalledForAmmunition = 0;
        soldier.WantedVelocity = Vector2.Zero;
        soldier.WantedFacing = Formations.Facing(taker.Position - soldier.Position + new Vector2(0.001f, 0));
        world.Say(soldier, "Magazin kommt!");
    }

    protected override void Finish(Soldier soldier)
    {
        if (!taker.Condition.IsConscious || soldier.Weapon.SpareMagazines == 0 || taker.Weapon.Type != soldier.Weapon.Type) return;
        if (Vector2.Distance(taker.Position, soldier.Position) > Mind.ThrowMetres + 2) return;
        soldier.Weapon.SpareMagazines--;
        taker.Weapon.Receive();
        taker.RefillsUntil = world.Tick + World.Ticks(RefillSeconds);
    }
}

/// <summary>Goes to a man who is down and takes the magazines he no longer needs.</summary>
internal sealed class TakeMagazinesAction(World world, Soldier source) : SoldierAction(ActionKind.FetchAmmunition, "Holt die Magazine eines Ausgefallenen")
{
    private const float HandlingSeconds = 3;

    private Walk? _walk;
    private int _ticksLeft = World.Ticks(HandlingSeconds);

    public Soldier Source => source;

    /// <summary>Only once he kneels beside him.</summary>
    public override Gesture Gesture => _ticksLeft < World.Ticks(HandlingSeconds) ? Gesture.PickingUp : Gesture.None;

    internal override ActionStatus Step(Soldier soldier)
    {
        var weapon = soldier.Weapon;
        if (source.Condition.IsConscious || source.Weapon.Type != weapon.Type || source.Weapon.SpareMagazines == 0
            || weapon.SpareMagazines >= weapon.Values.SpareMagazines) return ActionStatus.Failed;
        _walk ??= new Walk(world, soldier, source.Position, source.Storey);
        if (_walk.IsImpossible) return ActionStatus.Failed;
        soldier.Stance = soldier.Condition.Pressure >= Pressure.Pinned ? Stance.Prone : _ticksLeft < World.Ticks(HandlingSeconds) ? Stance.Kneeling : Stance.Standing;
        if (!soldier.IsBeside(source, 1.5f) && !_walk.Step(Balance.Default.Movement.Speeds[Approach.Careful])) return ActionStatus.Running;
        soldier.WantedVelocity = Vector2.Zero;
        soldier.Stance = soldier.Condition.Pressure >= Pressure.Pinned ? Stance.Prone : Stance.Kneeling;
        if (--_ticksLeft > 0) return ActionStatus.Running;
        while (source.Weapon.SpareMagazines > 0 && weapon.SpareMagazines < weapon.Values.SpareMagazines)
        {
            source.Weapon.SpareMagazines--;
            weapon.Receive();
        }
        soldier.RefillsUntil = world.Tick + World.Ticks(1);
        return ActionStatus.Done;
    }
}
