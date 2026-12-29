using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// A stretcher of an aid station. Medics have one with them, the others stand ready at the tent
/// for whoever needs one. Left behind in the field it lies there until somebody uses it again.
/// </summary>
internal sealed class Stretcher(int id, int player, Vector2 position)
{
    public int Id { get; } = id;
    public int Player { get; } = player;
    public Vector2 Position { get; set; } = position;
    public float Facing { get; set; }

    /// <summary>The aid station where it stands ready, or null when it is in use or lies in the field.</summary>
    public Structure? Home { get; set; }

    /// <summary>The medics who have it with them.</summary>
    public Squad? Keeper { get; set; }

    public Soldier? Patient { get; set; }

    /// <summary>The run it is meant for or used in.</summary>
    public StretcherRun? Run { get; set; }

    /// <summary>For how many seconds it has been lying in the field with nobody on it.</summary>
    public float LostSeconds { get; set; }

    public bool IsCarried => Run is { IsLoaded: true, IsMoving: true };
}

/// <summary>
/// Two men bring a wounded man to the aid station: one fetches a stretcher if they have none, they
/// meet at the wounded man, and then carry him together. Both work on this one plan, so that it
/// goes on where it was when one of them had to keep his head down for a while.
/// </summary>
internal sealed class StretcherRun
{
    /// <summary>How far the two bearers walk from each other.</summary>
    public const float Length = 2.2f;

    private const float AtHand = 1.3f;
    private const float Torn = 3.5f;

    private readonly World _world;
    private readonly Medical _medical;
    private Structure _station;
    private Walk? _frontWalk;
    private Walk? _rearWalk;
    private bool _hasStretcher;
    private int _loadTicks;
    private int _lastMoved = -100;
    [IfMissing(0)] private readonly int _frontStorey;
    [IfMissing(0)] private readonly int _rearStorey;

    public StretcherRun(World world, Medical medical, Soldier patient, Stretcher stretcher, Structure station, Soldier front, Soldier rear)
    {
        (_world, _medical, Patient, Stretcher, _station, Front, Rear) = (world, medical, patient, stretcher, station, front, rear);
        (FrontCameFrom, RearCameFrom) = (front.Position, rear.Position);
        (_frontStorey, _rearStorey) = (front.Storey, rear.Storey);
        _hasStretcher = stretcher.Keeper is not null || stretcher.Patient == patient;
        stretcher.Run = this;
        patient.Rescuer = front;
    }

    public Soldier Patient { get; }
    public Stretcher Stretcher { get; }

    /// <summary>He walks ahead, and fetches the stretcher.</summary>
    public Soldier Front { get; }
    public Soldier Rear { get; }
    public Vector2 FrontCameFrom { get; }
    public Vector2 RearCameFrom { get; }

    /// <summary>True from the moment the wounded man lies on it.</summary>
    public bool IsLoaded { get; private set; }

    /// <summary>Both kneel beside him and lift him onto it.</summary>
    public bool IsLoading => !IsLoaded && _loadTicks > 0;

    public bool IsMoving => _world.Tick - _lastMoved <= 2;
    public bool IsOver { get; private set; }

    /// <summary>One step of one of the two bearers.</summary>
    public ActionStatus Step(Soldier soldier)
    {
        soldier.WantedVelocity = Vector2.Zero;
        if (IsOver) return ActionStatus.Done;
        if (!Patient.Condition.IsAlive) return End(ActionStatus.Failed);
        var isFront = soldier == Front;
        if (soldier.Condition.Pressure >= Pressure.Pinned)
        {
            // Nobody carries a stretcher through this. They put it down and lie flat until it lets up.
            soldier.Stance = Stance.Prone;
            return ActionStatus.Running;
        }
        return IsLoaded ? Carry(soldier, isFront) : Gather(soldier, isFront);
    }

    /// <summary>Called when a bearer has let go of the task for good, or the patient needs it no more.</summary>
    public ActionStatus End(ActionStatus status)
    {
        if (IsOver) return status;
        IsOver = true;
        Stretcher.Run = null;
        if (Patient.Rescuer == Front) Patient.Rescuer = null;
        // Put down on the stairs he would be in everybody's way.
        Patient.LeaveStairs();
        if (IsLoaded) Stretcher.Position = Patient.Position;
        return status;
    }

    private ActionStatus Gather(Soldier soldier, bool isFront)
    {
        soldier.Stance = Stance.Standing;
        var speed = Balance.Default.Movement.Speeds[Approach.Fast];
        if (soldier.Condition.IsTired) speed = Balance.Default.Movement.TiredSpeed;
        ref var walk = ref (isFront ? ref _frontWalk : ref _rearWalk);
        var goal = isFront && !_hasStretcher ? Stretcher.Position : Patient.Position;
        var storey = isFront && !_hasStretcher ? 0 : Patient.Storey;
        if (Vector2.Distance(soldier.Position, goal) > AtHand || soldier.Storey != storey || soldier.Climbed is not null)
        {
            walk ??= new Walk(_world, soldier, goal, storey);
            if (walk.IsImpossible) return End(ActionStatus.Failed);
            // Arrived, and still not there: he has been pushed aside on the way and looks again.
            if (walk.Step(speed)) walk = null;
            return ActionStatus.Running;
        }
        walk = null;
        if (isFront && !_hasStretcher)
        {
            _hasStretcher = true;
            Stretcher.Home = null;
            return ActionStatus.Running;
        }
        soldier.Stance = Stance.Kneeling;
        soldier.WantedFacing = Formations.Facing(Patient.Position - soldier.Position + new Vector2(0.001f, 0));
        var isReady = isFront && _hasStretcher && Rear.Action is StretcherAction && Rear.IsBeside(Patient, AtHand);
        if (!isReady || ++_loadTicks < World.Ticks(Balance.Default.Medical.LoadSeconds)) return ActionStatus.Running;

        if (_medical.StationFor(Patient) is not { } station) return End(ActionStatus.Failed);
        _station = station;
        IsLoaded = true;
        Stretcher.Patient = Patient;
        Stretcher.Position = Patient.Position;
        Patient.TakeAway();
        return ActionStatus.Running;
    }

    private ActionStatus Carry(Soldier soldier, bool isFront)
    {
        soldier.Stance = Stance.Standing;
        var speed = Balance.Default.Medical.StretcherSpeed;
        var apart = Front.Position - Rear.Position;
        if (!isFront)
        {
            // Behind the other one, wherever he goes. A wall between them is walked around.
            var gap = apart.Length();
            if (soldier.Lift > 0)
            {
                // Down the stairs in file: he comes after as soon as there is room behind the other one.
                _rearWalk ??= new Walk(_world, soldier, soldier.WayOut);
                if (_rearWalk.IsImpossible || ((gap > Length * 0.7f || Front.Storey < soldier.Storey) && _rearWalk.Step(speed))) _rearWalk = null;
                return ActionStatus.Running;
            }
            if (gap > Torn)
            {
                _rearWalk ??= new Walk(_world, soldier, Front.Position);
                if (_rearWalk.IsImpossible || _rearWalk.Step(speed)) _rearWalk = null;
                return ActionStatus.Running;
            }
            _rearWalk = null;
            soldier.WantedFacing = Formations.Facing(apart + new Vector2(0.001f, 0));
            if (gap > Length) soldier.WantedVelocity = apart / gap * MathF.Min(speed * 1.4f, (gap - Length) / Simulation.TickSeconds / 3);
            return ActionStatus.Running;
        }

        if (!_medical.IsServing(_station))
        {
            if (_medical.StationFor(Patient) is not { } other) return End(ActionStatus.Failed);
            (_station, _frontWalk) = (other, null);
        }
        if (_station.DistanceTo(Stretcher.Position) <= Balance.Default.Medical.TentRange - 1)
        {
            // Back to where they were needed before.
            Front.Receive(FrontCameFrom, Front.Facing, _frontStorey);
            Rear.Receive(RearCameFrom, Rear.Facing, _rearStorey);
            return End(ActionStatus.Done);
        }
        if (Rear.Action is not StretcherAction || Rear.Condition.Pressure >= Pressure.Pinned || apart.Length() > Torn) return ActionStatus.Running;
        _frontWalk ??= new Walk(_world, soldier, _medical.PlaceAt(_station, soldier.Position));
        if (_frontWalk.IsImpossible) return End(ActionStatus.Failed);
        if (_frontWalk.Step(speed)) _frontWalk = null;
        _lastMoved = _world.Tick;
        return ActionStatus.Running;
    }

    /// <summary>The wounded man is where his bearers are.</summary>
    public void Move()
    {
        if (!IsLoaded || !IsMoving) return;
        var way = Front.Position - Rear.Position;
        var middle = (Front.Position + Rear.Position) / 2;
        Stretcher.Position = Rear.Lift == 0 && Front.Lift == 0 && _world.Map.IsPassable(middle) ? middle : Rear.Position;
        Patient.Follow(Rear, Stretcher.Position);
        if (way.LengthSquared() > 0.01f) Stretcher.Facing = Formations.Facing(way);
    }
}

internal sealed class StretcherDuty(StretcherRun run, bool isDirect) : Duty(ActionKind.CarryStretcher, isDirect)
{
    public StretcherRun Run { get; } = run;

    public override (Deed Deed, Vector2 Place)? Purpose => (Deed.Recover, Run.Patient.Position);
    public override Soldier? Patient => Run.Patient;

    protected override SoldierAction Create() => new StretcherAction(Run);
}

/// <summary>One man's part in bringing somebody to the aid station on a stretcher.</summary>
internal sealed class StretcherAction(StretcherRun run) : SoldierAction(ActionKind.CarryStretcher, "")
{
    public override string Reason => run.IsLoaded ? "Trägt einen Verwundeten zum Sanitätszelt" : "Holt einen Verwundeten mit der Trage";

    /// <summary>The two men lift him onto it. Who carries it is seen from the stretcher between them.</summary>
    public override Gesture Gesture => run.IsLoading ? Gesture.Treating : Gesture.None;

    internal override ActionStatus Step(Soldier soldier) => run.Step(soldier);
}
