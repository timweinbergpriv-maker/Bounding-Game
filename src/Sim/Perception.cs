using System.Numerics;

namespace Bounding.Sim;

/// <summary>Fills the knowledge of the soldiers: seeing, hearing and calling out contacts.</summary>
internal sealed class Perception(World world)
{
    /// <summary>Everyone looks around four times a second, a fifth of all soldiers per tick.</summary>
    private const int LookInterval = 5;
    private const float LookSeconds = LookInterval * Simulation.TickSeconds;

    /// <summary>Seconds after which a half noticed or lost enemy has to be noticed anew.</summary>
    private const float AttentionSeconds = 5;

    private const float FarAway = 80;
    private const int FarGlances = 4;
    private const float SecondsBetweenCalls = 5;
    internal const float FaintestSight = 0.05f;
    private const float SecondsBetweenShouts = 6;
    private const float SecondsBetweenReports = 45;
    private const float SecondsBetweenDirections = 15;

    private static readonly PerceptionValues Rules = Balance.Default.Perception;
    private static readonly TrackingValues Tracking = Balance.Default.Tracking;

    private readonly Dictionary<(int Observer, int Target), float> _attention = [];
    private readonly Dictionary<(int Caller, int Target), int> _lastCall = [];
    private readonly Queue<(int Tick, Soldier Caller, Contact Contact)> _calls = new();
    private readonly Queue<(int Tick, Soldier Caller, Contact Contact)> _radio = new();
    private readonly HashSet<(int Squad, int Target)> _shouted = [];
    private readonly Dictionary<int, int> _lastShout = [];
    private readonly Dictionary<int, (int Tick, string Text)> _lastReport = [];

    public void Update()
    {
        DeliverCalls();
        foreach (var soldier in world.Soldiers)
        {
            // Of the men in a vehicle the commander looks out for all of them.
            if (!soldier.Condition.IsConscious) continue;
            var isLooking = (world.Tick + soldier.Id) % LookInterval == 0;
            if (IsHidden(soldier))
            {
                if (isLooking) LookAway(soldier);
                continue;
            }
            Follow(soldier);
            if (isLooking) LookAround(soldier);
        }
    }

    /// <summary>
    /// Everyone on the other side hears a shot and gets a rough idea of where it came from. Whoever
    /// remembers an enemy at that very place takes it that he is still there.
    /// </summary>
    public void HearShot(Soldier shooter)
    {
        foreach (var listener in world.Soldiers)
        {
            if (listener.Squad.Player == shooter.Squad.Player || !listener.Condition.IsConscious) continue;
            var known = listener.Knowledge.About(shooter.Id);
            if (known is { IsVisible: true }) continue;
            if (known is not null && Vector2.Distance(known.Position, shooter.Position) <= Tracking.ShotConfirmsWithin)
            {
                known.Uncertainty = MathF.Min(known.Uncertainty, Tracking.ShotConfirmsWithin);
                known.Tick = world.Tick;
                continue;
            }

            var offset = shooter.Position - listener.Position;
            var error = offset.Length() * Rules.ShotDistanceError * world.ShotError;
            if (known is not null && known.Uncertainty <= error) continue;

            var bearing = Formations.Facing(offset)
                + float.DegreesToRadians(Rules.ShotBearingDegrees) * world.ShotError * (2 * listener.Random.Next() - 1);
            var distance = offset.Length() + error * (2 * listener.Random.Next() - 1);
            var place = listener.Position + Formations.Direction(bearing) * distance;
            listener.Knowledge.Learn(shooter.Id, ContactKind.Unknown, place, error, world.Tick, LiftAt(shooter, place));
        }
    }

    /// <summary>Keeps the eyes on enemies already in view.</summary>
    private void Follow(Soldier soldier)
    {
        foreach (var contact in soldier.Knowledge.All)
        {
            if (!contact.IsVisible) continue;
            var enemy = world.Soldiers[contact.EnemyId];
            contact.Position = enemy.Position;
            contact.Lift = enemy.Lift;
            contact.Height = enemy.TopHeight;
            contact.Velocity = enemy.Vehicle?.Velocity ?? enemy.Velocity;
            contact.Tick = world.Tick;
        }
    }

    /// <summary>From inside a vehicle he no longer sees whom he had in view, and only remembers where they were.</summary>
    private void LookAway(Soldier soldier)
    {
        soldier.Knowledge.Age(world.Tick, LookSeconds);
        foreach (var contact in soldier.Knowledge.All) contact.IsVisible = false;
    }

    /// <summary>True for men in a vehicle, except for the one it is known by.</summary>
    internal static bool IsHidden(Soldier soldier) => soldier.Vehicle is { } vehicle && vehicle.Commander != soldier;

    private static ContactKind KindOf(Soldier enemy) => enemy.Vehicle is not null ? ContactKind.Vehicle
        : enemy.Weapon.Type == WeaponType.MachineGun ? ContactKind.MachineGun : ContactKind.Infantry;

    private void LookAround(Soldier soldier)
    {
        soldier.Knowledge.Age(world.Tick, LookSeconds);
        foreach (var enemy in world.Soldiers)
        {
            if (enemy.Squad.Player == soldier.Squad.Player) continue;
            var known = soldier.Knowledge.About(enemy.Id);
            if (IsHidden(enemy))
            {
                // Whoever saw him get in knows that he is gone. From now on there is only the vehicle to be seen.
                if (known is { IsVisible: true }) soldier.Knowledge.Forget(enemy.Id);
                continue;
            }
            if (!enemy.Condition.IsConscious && known is null) continue;

            var distance = Vector2.Distance(soldier.Position, enemy.Position);
            Listen(soldier, enemy, distance);
            // Far away nothing is noticed within a moment. Whoever is not in view there is looked
            // for only every few glances, each of which then counts for all of them.
            var glances = distance > FarAway && known is not { IsVisible: true } ? FarGlances : 1;
            if (((world.Tick + soldier.Id) / LookInterval + enemy.Id) % glances != 0) continue;

            var rate = distance / Sight(soldier) > Rules.Range * (enemy.Vehicle is null ? 1 : Rules.VehicleRange) ? 0 : NoticeRate(soldier, enemy, distance);
            // Whoever knows where to look finds a man again much sooner than a new one.
            if (known is { IsVisible: false } && Vector2.Distance(known.Position, enemy.Position) <= known.Uncertainty + 2)
                rate *= Tracking.LookingAtHisPlace;
            var key = (soldier.Id, enemy.Id);
            var had = _attention.GetValueOrDefault(key);
            var attention = rate > 0
                ? MathF.Min(1, had + rate * LookSeconds * glances)
                : MathF.Max(0, had - LookSeconds * glances / AttentionSeconds);
            if (attention > 0) _attention[key] = attention;
            else if (had > 0) _attention.Remove(key);

            if (rate > 0 && attention >= 1) See(soldier, enemy);
            else if (known is not null) known.IsVisible = false;
        }
    }

    private void Listen(Soldier soldier, Soldier enemy, float distance)
    {
        var (range, error) = enemy.Vehicle is { } vehicle ? (vehicle.Values.HeardFrom * (enemy.Activity == Activity.Idle ? 0.5f : 1), 10f) : enemy.Activity switch
        {
            Activity.Running or Activity.Climbing => (Rules.HearRunning, 5f),
            Activity.Walking when enemy.Stance == Stance.Standing => (Rules.HearWalking, 3f),
            _ => (0f, 0f),
        };
        range *= world.Hearing;
        if (soldier.Squad.IsInCombat) range /= 2;
        if (distance >= range) return;
        var angle = soldier.Random.Next() * MathF.Tau;
        var place = enemy.Position + Formations.Direction(angle) * error * soldier.Random.Next();
        soldier.Knowledge.Learn(enemy.Id, ContactKind.Unknown, place, error, world.Tick, LiftAt(enemy, place));
    }

    /// <summary>That something comes from upstairs is heard. It only means anything where he places it in that house.</summary>
    private float LiftAt(Soldier enemy, Vector2 place) =>
        enemy.Lift > 0 && world.Map.HouseAt(place) is { } house && house == world.Map.HouseAt(enemy.Position) ? enemy.Lift : 0;

    private void See(Soldier soldier, Soldier enemy)
    {
        if (!enemy.Condition.IsConscious)
        {
            soldier.Knowledge.SeeDown(enemy.Id);
            return;
        }
        var kind = KindOf(enemy);
        soldier.Knowledge.Learn(enemy.Id, kind, enemy.Position, 0, world.Tick);
        var contact = soldier.Knowledge.About(enemy.Id)!;
        contact.IsVisible = true;
        contact.Kind = kind;
        contact.Position = enemy.Position;
        contact.Lift = enemy.Lift;
        contact.Height = enemy.TopHeight;
        contact.Uncertainty = 0;
        contact.Tick = world.Tick;
        contact.Drift = IsSettled(enemy) ? Tracking.SettledGrowth : Rules.UncertaintyGrowth;
        Call(soldier, contact);
    }

    /// <summary>A man who is down in a position and not going anywhere is likely to be there a while.</summary>
    private static bool IsSettled(Soldier enemy) => enemy.Activity == Activity.Idle && enemy.Stance != Stance.Standing;

    /// <summary>A scope and binoculars bring the enemy closer, but nobody looks through them on the move or under heavy fire.</summary>
    private static float Sight(Soldier observer) =>
        LooksThroughGlass(observer) ? Balance.Default.Squads[observer.Squad.Type].Sight : 1;

    private static bool LooksThroughGlass(Soldier observer) => observer.Activity == Activity.Idle && observer.Condition.Pressure < Pressure.Pinned;

    /// <summary>A vehicle has its thermal sight always at hand. A man on foot has to hold still to look through his.</summary>
    private static bool HasThermalSight(Soldier observer) =>
        observer.Vehicle is not null || Balance.Default.Squads[observer.Squad.Type] is { Thermal: true, Vehicle: null } && LooksThroughGlass(observer);

    /// <summary>Share of the noticing done per second. 0 when he cannot be seen at all.</summary>
    internal float NoticeRate(Soldier observer, Soldier target, float distance)
    {
        var offset = target.Position - observer.Position;
        var angle = MathF.Abs(MathF.IEEERemainder(Formations.Facing(offset) - observer.Facing, MathF.Tau));
        // Behind his back he notices only who is close enough to be heard and felt.
        var isBehind = angle > MathF.PI / 2;
        if (isBehind && distance > Rules.AllRoundRange) return 0;
        // Out of a dugout and into one nobody sees, except from its entrance.
        if (world.Works.Hides(observer.Position, target.Position)) return 0;
        var isFlashing = world.Tick - target.LastShotTick <= World.Ticks(Rules.MuzzleFlashSeconds);
        // Within a few steps a man is made out even in the thickest smoke.
        var visibility = distance <= Rules.SmokeSight
            ? Trace.Visibility(world.Map, observer.Eyes, target.Top)
            : world.Visibility(observer.Eyes, target.Top, isFlashing ? Light.Own : HasThermalSight(observer) ? Light.Thermal : Light.Natural);
        // A shadow behind leaves or in thick smoke is not something to aim at.
        if (visibility < FaintestSight) return 0;

        var factor = visibility
            * (isBehind ? Rules.Behind : angle <= float.DegreesToRadians(Rules.SectorDegrees / 2) ? 1 : Rules.OutsideSector)
            // Of a man in a hole no more shows than of one who lies flat.
            * (target.Vehicle is not null ? Rules.VehicleSize
                : Rules.Stance[world.Map.DugAt((int)target.Position.X, (int)target.Position.Y) >= 0.5f ? Stance.Prone : target.Stance])
            * Rules.Pressure[observer.Condition.Pressure]
            * Balance.Default.Experience[observer.Experience].Attention
            * target.Activity switch
            {
                Activity.Running or Activity.Climbing => Rules.Running,
                Activity.Walking => Rules.Walking,
                _ => Rules.Still,
            };
        // Behind a window or deeper in a room a man stands in the shadow for everyone outside.
        if (world.Map.HouseAt(target.Position) is { } house && world.Map.HouseAt(observer.Position) != house) factor *= Rules.InShadow;
        if (isFlashing) factor *= Rules.MuzzleFlash;
        var seconds = Rules.SecondsAt100Metres * MathF.Pow(MathF.Max(distance / Sight(observer), 1) / 100, Rules.DistanceExponent);
        return factor / seconds;
    }

    /// <summary>The first to see something new says so aloud, but a squad does not shout all at once.</summary>
    private void Shout(Soldier caller, Contact contact)
    {
        if (!contact.IsVisible || !_shouted.Add((caller.Squad.Id, contact.EnemyId))) return;
        var last = _lastShout.GetValueOrDefault(caller.Squad.Id, -100000);
        if (world.Tick - last < World.Ticks(SecondsBetweenShouts)) return;
        _lastShout[caller.Squad.Id] = world.Tick;
        world.Say(caller, contact.Kind switch { ContactKind.Vehicle => "Panzer!", ContactKind.MachineGun => "Kontakt, MG!", _ => "Kontakt!" });
        ReportContact(caller, contact);
    }

    /// <summary>
    /// Over the radio only what is new counts: the first contact in a while, one from another
    /// direction or a machine gun, and not what a neighbour has just said.
    /// </summary>
    private void ReportContact(Soldier caller, Contact contact)
    {
        var text = (contact.Kind switch { ContactKind.Vehicle => "Feindlicher Panzer. ", ContactKind.MachineGun => "Feindliches MG. ", _ => "Feindkontakt. " })
            + Compass.NameOf(contact.Position - caller.Position) + ".";
        var squad = caller.Squad.Id;
        if (_lastReport.TryGetValue(squad, out var last) && world.Tick - last.Tick < World.Ticks(SecondsBetweenReports)
            && (last.Text == text || contact.Kind is not (ContactKind.MachineGun or ContactKind.Vehicle) && world.Tick - last.Tick < World.Ticks(SecondsBetweenDirections))) return;
        if (world.ReportOnce(caller.Squad, text)) _lastReport[squad] = (world.Tick, text);
    }

    /// <summary>Passes a contact on: by voice, by hand signal and, for leaders, by radio.</summary>
    private void Call(Soldier caller, Contact contact)
    {
        var key = (caller.Id, contact.EnemyId);
        if (_lastCall.TryGetValue(key, out var last) && world.Tick - last < World.Ticks(SecondsBetweenCalls)) return;
        _lastCall[key] = world.Tick;
        Shout(caller, contact);
        _calls.Enqueue((world.Tick + World.Ticks(Rules.CallSeconds), caller, contact));
        if (caller == caller.Squad.Leader) _radio.Enqueue((world.Tick + World.Ticks(Rules.RadioSeconds), caller, contact));
    }

    /// <summary>
    /// A pilot tells what he has in his picture: to the men around him by voice, and to the
    /// leaders of all own squads over the radio.
    /// </summary>
    internal void Relay(Soldier pilot, Soldier enemy, float error)
    {
        var kind = KindOf(enemy);
        pilot.Knowledge.Learn(enemy.Id, kind, enemy.Position, error, world.Tick);
        if (pilot.Knowledge.About(enemy.Id) is not { IsVisible: false } contact) return;
        contact.Drift = IsSettled(enemy) ? Tracking.SettledGrowth : Rules.UncertaintyGrowth;
        PassOn(pilot, contact);
    }

    /// <summary>A sender gives its place away, though only roughly.</summary>
    internal void TakeBearing(Soldier listener, Soldier sender, float error)
    {
        var place = sender.Position + Formations.Direction(listener.Random.Next() * MathF.Tau) * error * listener.Random.Next();
        if (listener.Knowledge.Learn(sender.Id, ContactKind.Unknown, place, error, world.Tick))
            PassOn(listener, listener.Knowledge.About(sender.Id)!);
    }

    private void PassOn(Soldier caller, Contact contact)
    {
        var key = (caller.Id, contact.EnemyId);
        if (_lastCall.TryGetValue(key, out var last) && world.Tick - last < World.Ticks(SecondsBetweenCalls)) return;
        _lastCall[key] = world.Tick;
        _calls.Enqueue((world.Tick + World.Ticks(Rules.CallSeconds), caller, contact));
        _radio.Enqueue((world.Tick + World.Ticks(Rules.RadioSeconds), caller, contact));
    }

    private void DeliverCalls()
    {
        while (_calls.TryPeek(out var call) && call.Tick <= world.Tick)
        {
            _calls.Dequeue();
            if (!call.Caller.Condition.IsConscious) continue;
            foreach (var member in call.Caller.Squad.Members)
                if (member != call.Caller && member.Condition.IsConscious && Reaches(call.Caller, member)) Tell(member, call.Contact, 3);
        }
        while (_radio.TryPeek(out var call) && call.Tick <= world.Tick)
        {
            _radio.Dequeue();
            if (call.Caller.Condition is not { IsConscious: true, Pressure: < Pressure.Paralysed }) continue;
            foreach (var squad in world.Squads)
                if (squad != call.Caller.Squad && squad.Player == call.Caller.Squad.Player && squad.Leader is { } leader) Tell(leader, call.Contact, 5);
        }
    }

    private bool Reaches(Soldier caller, Soldier listener)
    {
        var distance = Vector2.Distance(listener.Position, caller.Position);
        if (distance <= (caller.Squad.IsInCombat ? Rules.CallRangeInCombat : Rules.CallRange)) return true;
        return distance <= Rules.SignalRange && listener.Condition.Pressure < Pressure.Pinned
            && world.Visibility(caller.Top, listener.Eyes) > 0.3f;
    }

    /// <summary>A told place is less exact than a seen one. Whoever learns something new passes it on.</summary>
    private void Tell(Soldier listener, Contact contact, float error)
    {
        if (!listener.Knowledge.Learn(contact.EnemyId, contact.Kind, contact.Position, contact.Uncertainty + error, contact.Tick, contact.Lift)) return;
        var told = listener.Knowledge.About(contact.EnemyId)!;
        told.Drift = contact.Drift;
        Call(listener, told);
    }
}
