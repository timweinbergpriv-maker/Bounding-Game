using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Shows one soldier: his body in the posture that the simulation reports, his ring and his sign.</summary>
public partial class SoldierView : Node3D
{
    private const float StandingHeight = 1.67f;
    private const float KneelingHeight = 1.07f;

    /// <summary>With his head down behind something. The eyes are the headroom lower than the top of the head, and count as above an edge with a little slack.</summary>
    private const float SquattingHeight = 0.88f;
    private static readonly float Headroom = Balance.Default.Postures.Headroom;
    private const float Slack = 0.06f;

    /// <summary>The simulation lets go of a grenade after so many seconds, and the arm swings on.</summary>
    private const float GrenadeSeconds = 1.2f;
    private const float SmokeSeconds = 1.5f;
    private const float ReleaseShare = 0.68f;

    private const float FlinchSeconds = 0.5f;
    private const float StruckSeconds = 0.95f;

    /// <summary>How quickly the shoulder pushes the weapon back after a shot, and how long a fall takes compared with the ready-made one.</summary>
    private const float KickStiffness = 24;
    private const float FallHaste = 1.5f;

    private const float Gravity = 9.81f;

    /// <summary>How long a thrown man still moves after he has struck the ground, and how long it takes to get up or lie down.</summary>
    private const float SettleSeconds = 0.45f;
    private const float RiseSeconds = 0.95f;

    private static float FlightSeconds(float rise) => 2 * rise / Gravity;

    /// <summary>Seconds between two changes of a man who hardly moves.</summary>
    private const float CalmPause = 0.06f;

    /// <summary>So far from the middle of a man the slope under him is felt.</summary>
    private const float SlopeReach = 0.6f;

    /// <summary>His helper walks this close in front of him, so his body is shown a little behind.</summary>
    private const float DragGap = 0.35f;

    /// <summary>A man at rest looks one way for so long before he may look another.</summary>
    private const float GlanceSeconds = 9;

    /// <summary>So long he keeps the weapon in the shoulder after a shot.</summary>
    private const float ReadySeconds = 5;

    /// <summary>What he does with a rocket launcher: take it from his back or put it there, stay in the aim after the shot, lower it, load it.</summary>
    private const float SwingSeconds = 1.2f;
    private const float FollowSeconds = 0.5f;
    private const float LowerSeconds = 0.8f;
    private const float LoadSeconds = 4;

    /// <summary>How long he stays at the mortar after the last bomb, and how long he then takes to fold it up. Before the first one he lifts it over the tube.</summary>
    private const float WatchSeconds = 0.9f;
    private const float FoldSeconds = 1.6f;
    private const float FirstBombSeconds = 2;

    /// <summary>He sets the box of ammunition down and puts it away again in so many seconds, and waits so long for the next magazine. If he has his hands full, he does it later, but not after this time.</summary>
    private const float BoxSeconds = 0.8f;
    private const float RefillPause = 0.6f;
    private const float StowsWithin = 25;
    /// <summary>Longer than from one step of the simulation to the next, so that the box stays down in between.</summary>
    private const float UntilNextStep = 0.2f;

    private static readonly float MagazineSeconds = Balance.Default.Operation.MagazineSeconds;
    private static readonly float StowSeconds = MagazineSeconds + RefillPause + BoxSeconds;
    private static readonly LauncherValues LauncherRules = Balance.Default.Launcher;
    private static readonly MortarValues MortarRules = Balance.Default.Mortar;

    private static readonly Mesh MedicBag = CreateMedicBag();
    private static readonly Mesh DroneCase = CreateDroneCase();
    private static readonly Mesh JammerPack = CreateJammerPack();

    /// <summary>One for all men, so that the graphics card draws all rings of a colour at once.</summary>
    private static readonly Mesh Ring = new TorusMesh { InnerRadius = 0.62f, OuterRadius = 0.68f, Rings = 40, RingSegments = 4 };

    private readonly SoldierRig _rig;
    private readonly int _number;
    private readonly float _gearDepth;
    private MeshInstance3D? _folded;
    private readonly MeshInstance3D _ring;
    private Material _ringMaterial;
    private bool _isSelected;
    private readonly Material _selectedMaterial;
    private readonly Label3D _alert = WorldSpace.Sign(30);

    private readonly MeshInstance3D? _slung;
    private readonly MeshInstance3D? _slungRocket;

    private BodyTurn _turn = new();
    private float _glance;
    private Posture? _posture;
    private BodyPose _from;
    private float _change = 1;
    private float _height;
    private float _moving;
    private float _travelled;
    private float _covered;
    private float _lift;
    private float _clock;
    private float _sinceShot = 1000;
    private float _sinceRocket = 1000;
    private float _sinceBomb = 1000;
    // Since he last got a magazine, and how long he still needs to put it away.
    private float _sinceRound;
    private float _toStow;
    private float _laid;
    // So far he moves up to the mine that he lays, which is a little out of reach from where he stands.
    private Vector3 _closer;

    /// <summary>Since he last worked at his mortar, and how far it was set up then.</summary>
    private float _sinceServed = 1000;
    private float _setUp;
    private bool _hadLauncherInHand;
    private float _waiting;
    private float _turnOfHis;
    private float _since;
    private float _vault;
    private (float Share, float Height) _wall = (0, 1);
    private float _aimsAt;
    private float _aim;
    private Vector2 _kick;
    private Vector2 _kickSpeed;
    private bool? _fallsBack;
    private Vector3 _blastWay;
    private float _blastForce;
    private float _sinceBlast = 1000;

    /// <summary>Set for a man whom a blast has thrown through the air: how fast he went up, where that was, and how often he turns over.</summary>
    private (float Rise, Vector3 From, float Turns)? _thrown;
    private Vector3 _blastedAt;
    private bool _fellStanding;
    private float _yaw;
    private float _speed;
    private float _lean;
    private Quaternion _slope = Quaternion.Identity;
    private float _sinceHit = 1000;
    private bool _isProne;
    private bool _isDiving;
    private bool _rises, _sinks;

    /// <summary>Which way he goes, seen from himself: X to his left, Y ahead.</summary>
    private Vector2 _heading = Vector2.Down;
    private bool _wasUpright;
    // How far he is being pulled along, and which way he has lain since then.
    private float _drag;
    private float _back;
    private bool _isSettled;
    private float? _lie;
    private Vector2 _way;
    private Wound _wound;
    private Gesture _gesture;
    private bool _isSmoke;
    private Bearing _bearing;

    /// <summary>What he has to do with a stretcher just now.</summary>
    public enum Bearing
    {
        None,
        Carries,
        LiesOn,
    }

    private enum Posture
    {
        Relaxed,
        Aiming,
        Treating,
        Throwing,
        Digging,
        Stacking,
        Reloading,
        Resting,
        PickingUp,
        Building,
        AtDoor,
        Launching,
        Steering,
        Rocketing,
        ServingMortar,
        Jamming,
        Wiring,
        LayingMine,
        Refilling,
        GivenUp,
        Prone,
        Hugging,
        SelfAid,
        LoadingRocket,
        ThrowingProne,
        RefillingProne,
        Fallen,
        OnStretcher,
    }

    /// <summary>The weapon this figure was built with.</summary>
    public WeaponType Weapon { get; }

    /// <summary>What it carries on its back.</summary>
    public GearType Gear { get; }

    public SoldierView(int number, SquadType type, WeaponType weapon, GearType gear, Material uniform, Material ring, Material selected)
    {
        (_number, _ringMaterial, _selectedMaterial) = (number, ring, selected);
        (Weapon, Gear) = (weapon, gear);
        _gearDepth = type is SquadType.Drone or SquadType.Jammer or SquadType.Medic || gear != GearType.None ? 0.11f : 0;
        _clock = number * 1.7f;
        // Not all men in the same picture.
        _turnOfHis = Mathf.PosMod(number * 0.618f, 1);
        _rig = new SoldierRig(weapon switch { WeaponType.MachineGun => WeaponModel.MachineGun, WeaponType.Marksman => WeaponModel.Marksman, _ => WeaponModel.Rifle }, uniform);
        if (type == SquadType.Medic) _rig.Wear(MedicBag);
        if (type == SquadType.Drone) _rig.Wear(DroneCase);
        if (type == SquadType.Jammer) _rig.Wear(JammerPack);
        if (gear == GearType.Launcher)
        {
            _slung = _rig.Wear(WeaponModel.Launcher);
            _slung.Transform = BodyPose.SlungLauncher;
            _slung.AddChild(_slungRocket = new MeshInstance3D { Mesh = WeaponModel.Rocket, Position = WeaponModel.RocketAt });
        }
        if (gear == GearType.Mortar)
        {
            _slung = _rig.Wear(WeaponModel.Mortar);
            _slung.Transform = BodyPose.SlungMortar;
            _slung.AddChild(new MeshInstance3D { Mesh = WeaponModel.MortarLegs, Transform = WeaponModel.LegsAt(0) });
        }
        AddChild(_rig);
        _rig.Wear(Mathf.PosMod(number * 0.618f, 1) * 2 - 1);
        _ring = new MeshInstance3D
        {
            Mesh = Ring,
            Position = Vector3.Up * 0.06f,
            Scale = new Vector3(1, 0.3f, 1),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = ring,
        };
        AddChild(_ring);
        AddChild(_alert);
    }

    /// <summary>The ring he wears while he is not selected. It tells whose man he is.</summary>
    public Material RingLook
    {
        set
        {
            if (ReferenceEquals(_ringMaterial, value)) return;
            _ringMaterial = value;
            if (!_isSelected) _ring.MaterialOverride = value;
        }
    }

    public bool Selected
    {
        set
        {
            _isSelected = value;
            _ring.MaterialOverride = value ? _selectedMaterial : _ringMaterial;
            _ring.Scale = value ? new Vector3(1.12f, 0.5f, 1.12f) : new Vector3(1, 0.3f, 1);
        }
    }

    /// <summary>He has fired at this place. The weapon points there, and he feels the kick.</summary>
    public void Fired(Vector3 target)
    {
        _sinceShot = 0;
        var way = target - Muzzle;
        if (way.Length() > 2) _aimsAt = Mathf.Clamp(-Mathf.RadToDeg(Mathf.Asin(way.Normalized().Y)), -40, 40);
        var (back, aside) = Weapon switch { WeaponType.MachineGun => (0.011f, 0.012f), WeaponType.Marksman => (0.034f, 0.006f), _ => (0.02f, 0.009f) };
        // As fast as it takes to come back that far against the spring.
        _kickSpeed += new Vector2(back, aside * (GD.Randf() * 2 - 1)) * KickStiffness * Mathf.E;
    }

    /// <summary>A bullet has hit him, on its way in this direction.</summary>
    public void Struck(Vector3 way)
    {
        var ahead = new Basis(Vector3.Up, _yaw) * Vector3.Back;
        _fallsBack = way.Dot(ahead) < 0;
    }

    /// <summary>Something has gone off near him. Force runs from 0, where it can hardly be felt, to 3 right beside a heavy shell.</summary>
    public void Blasted(Vector3 blast, float force)
    {
        var way = (Position - blast) with { Y = 0 };
        way = way.Length() < 0.1f ? new Basis(Vector3.Up, _yaw) * Vector3.Forward : way.Normalized();
        (_blastWay, _blastForce, _sinceBlast, _blastedAt) = (way, force, 0, Position);
        Struck(way);
    }

    /// <summary>A blast has thrown him off his feet. The simulation has him at once where he comes down.</summary>
    public void Flung(Vector3 blast, float force, Vector3 landing)
    {
        Blasted(blast, force);
        _landing = landing;
        _sinceFlung = 0;
    }

    /// <summary>What he falls with, for a man near enough. Null for all others, who fall in a ready-made way.</summary>
    public Ragdolls? Dolls { get; set; }

    /// <summary>Nobody sees him any more, so he lies where he has got to.</summary>
    public void Settle()
    {
        if (_doll is not null) ComeToRest();
    }

    /// <summary>He is the same man as this one was.</summary>
    public void LiesLike(SoldierView other)
    {
        other.Settle();
        if (other._lain is null) return;
        (_lain, _lainYaw, _lainOnBack) = (other._lain, other._lainYaw, other._lainOnBack);
    }

    /// <summary>How far he is over the wall that he climbs, from 0 to 1, and how high that is. Null while there is none.</summary>
    public (float Share, float Height)? OnWall { get; set; }

    /// <summary>The camera is so close to him that every breath can be seen.</summary>
    public bool IsClose { get; set; }

    /// <summary>He stays as he is and does nothing with his hands. From a little farther away nobody sees whether he moves in every picture.</summary>
    private bool IsCalm(in SoldierState state) => _change >= 1 && _moving == 0 && state.Activity == Activity.Idle && state.Gesture is Gesture.None or Gesture.Resting or Gesture.GivenUp && _sinceShot > 0.6f && _sinceHit > StruckSeconds;

    /// <summary>The height of the ground at a place, for a man near enough that his feet can be seen. Null for all others.</summary>
    public System.Func<Vector3, float>? Ground { get; set; }

    /// <summary>What an actor of a film does beyond what the simulation knows.</summary>
    public System.Func<BodyPose, BodyPose>? Acting { get; set; }

    /// <summary>False leaves out the ring and the marks above him, for a film.</summary>
    public bool ShowsSigns { get; init; } = true;

    public void FiredRocket() => _sinceRocket = 0;

    public void FiredMortar() => _sinceBomb = 0;

    /// <summary>Where the bullets leave his weapon.</summary>
    public Vector3 Muzzle => _rig.Muzzle;

    /// <summary>He is inside a house, where the enemy may stand behind the next door.</summary>
    public bool IsIndoors { get; set; }

    /// <summary>So far he keeps away from the walls beside him.</summary>
    public Vector3 Aside { get; set; }

    /// <summary>What is right in front of him and could be in the way of his weapon: how high it is above his feet, and how far away. Null for nothing.</summary>
    public (float Top, float Distance)? Edge { get; set; }

    /// <summary>He is up at an edge that is so high above his feet, and has his weapon on it. Null for everybody else.</summary>
    public float? RestsOn { get; set; }

    /// <summary>He is at work on a building of the base.</summary>
    public bool Builds { get; set; }

    /// <summary>He waits outside right beside the door of a house.</summary>
    public bool IsAtDoor { get; set; }

    /// <summary>So many metres he lies farther back than he stands, because of a wall in front of him.</summary>
    public float Crowded { get; set; }

    /// <summary>A drone of his side has just taken off beside him.</summary>
    public bool HasLaunched { get; set; }

    /// <summary>On his way through the back of a vehicle, whose walls the ring around him would cut.</summary>
    public bool IsOnRamp { get; set; }

    /// <summary>He has a folded stretcher on his back.</summary>
    public bool HasStretcher
    {
        set
        {
            if (value) _folded ??= _rig.Wear(StretcherModel.OnBack);
            if (_folded is not null) _folded.Visible = value;
        }
    }

    /// <summary>He carries the jammer of his squad, and it is switched on.</summary>
    public bool Jams { get; set; }

    /// <summary>What he is building, or null when he takes an obstacle away or nobody knows.</summary>
    public WorkKind? Work { get; set; }

    /// <summary>How far that is, or null while he takes something away.</summary>
    public float? WorkDone { get; set; }

    /// <summary>Where that is.</summary>
    public Vector3 WorkPlace { get; set; }

    /// <summary>He has just been given a magazine or, with this shape, a round for what he carries.</summary>
    public void GotRound(Mesh? round)
    {
        (_sinceRound, _toStow) = (0, StowSeconds);
        _rig.Round = round;
    }

    /// <summary>He is seen putting ammunition away. Once that is over, he still takes the time to put the box away.</summary>
    public void KeepRefilling() => (_sinceRound, _toStow) = (0, Mathf.Max(_toStow, BoxSeconds + UntilNextStep));

    /// <summary>
    /// Lift is how high he stands above the ground, on a wall that he climbs, or below it in a trench. The body only follows
    /// after the given pause, which saves time for men far away.
    /// </summary>
    public void Show(Vector3 position, float facing, in SoldierState state, float lift, float seconds, float pause, Bearing bearing = Bearing.None)
    {
        if ((bearing == Bearing.LiesOn) != (_bearing == Bearing.LiesOn)) _rig.HasPack = bearing != Bearing.LiesOn;
        _bearing = bearing;
        var way = new Vector2(position.X - Position.X, position.Z - Position.Z);
        var moved = way.Length();
        // Nobody jumps farther than this within a picture.
        if (_posture is not null && moved < 1) _way += way;
        // He was out of sight for a while.
        else _turn = new BodyTurn();
        if (moved is > 0.0005f and < 1)
        {
            var ahead = new Basis(Vector3.Up, -_yaw) * new Vector3(way.X, 0, way.Y) / moved;
            _heading = _heading.Lerp(new Vector2(ahead.X, ahead.Z), 1 - Mathf.Exp(-8 * seconds));
        }
        _travelled += Mathf.Min(moved, 0.5f);
        _covered += Mathf.Min(moved, 0.5f);
        // Whoever stands still costs nothing: all that he wears would be placed anew with him.
        if (_posture is null || moved > 0 || position.Y != Position.Y) Position = position;
        _ring.Visible = ShowsSigns && state.IsFit && !IsOnRamp && _doll is null;
        if (ShowsSigns) ShowAlert(state);

        _waiting += seconds;
        if (!IsHisTurn(_posture is null || _doll is not null ? 0 : Mathf.Max(pause, IsClose || !IsCalm(state) ? 0 : CalmPause), seconds)) return;
        var step = _waiting;
        _waiting = 0;
        var isHasty = state.Activity != Activity.Idle || _sinceShot < 1 || state.Gesture is Gesture.ThrowingGrenade or Gesture.ThrowingSmoke or Gesture.Launching or Gesture.ServingMortar
            || state.Details?.Action is ActionKind.AimedFire or ActionKind.SuppressiveFire or ActionKind.ShootDrone;
        _turn.Follow(WorldSpace.ToYaw(facing) + Mathf.Pi, isHasty, step);
        BeDragged(state, _turn.Yaw, step);
        _yaw = _lie ?? _turn.Yaw;
        // As he has come to lie, until he is moved or gets up.
        if (_doll is not null || _lain is not null) _yaw = Mathf.LerpAngle(_lainYaw, _yaw, _posture == Posture.Fallen ? Mathf.SmoothStep(0, 1, _drag) : Mathf.SmoothStep(0.3f, 1, _change));
        Lean(step);
        Pose(state, lift, step);
        _rig.Basis = new Basis(_slope) * new Basis(Vector3.Up, _yaw);
        BeBlasted();
        if (_untilLimp > 0) GoLimpSoon(step);
    }

    /// <summary>
    /// The men take turns, so that no picture has to change the bodies of all of them. After a slow picture they would all be due at
    /// once and make the next one slow as well, therefore a picture never counts for more than half a pause.
    /// </summary>
    private bool IsHisTurn(float pause, float seconds)
    {
        _turnOfHis += pause > 0 ? Mathf.Min(seconds, pause / 2) : seconds;
        if (_turnOfHis < pause) return false;
        _turnOfHis %= pause > 0 ? pause : 1;
        return true;
    }

    /// <summary>Whoever is pulled along while he is down comes to lie on his back with his head towards his helper.</summary>
    private void BeDragged(in SoldierState state, float yaw, float seconds)
    {
        var speed = seconds > 0 ? _way.Length() / seconds : 0;
        var isFlying = _thrown is not null && _change < 1;
        var isDragged = !isFlying && _posture == Posture.Fallen && state.Wound >= Wound.Critical && speed > 0.15f;
        // On a stretcher he lies as it does.
        if (state.IsFit || _bearing == Bearing.LiesOn) _lie = null;
        if (isDragged) _lie = Mathf.LerpAngle(_lie ?? yaw, Mathf.Atan2(-_way.X, -_way.Y), 1 - Mathf.Exp(-5 * seconds));
        _drag = Mathf.MoveToward(_drag, isDragged ? 1 : 0, seconds * 2.5f);
        _way = Vector2.Zero;
    }

    private void Pose(in SoldierState state, float lift, float seconds)
    {
        var isFirst = _posture is null;
        var posture = PostureOf(state);
        // Nothing moves any more.
        if (_posture == Posture.Fallen && posture == Posture.Fallen && _change >= 1 && _drag == 0 && _isSettled && _doll is null) return;
        _isSettled = _drag == 0;

        _clock += seconds;
        _sinceShot += seconds;
        _sinceBlast += seconds;
        _sinceFlung += seconds;
        _sinceRocket += seconds;
        _sinceBomb += seconds;
        _sinceRound += seconds;
        if (_posture is Posture.Refilling or Posture.RefillingProne) _toStow -= seconds;
        else if (_sinceRound > StowsWithin) _toStow = 0;
        _laid = WorkDone is { } done && done >= _laid ? Mathf.Lerp(_laid, done, 1 - Mathf.Exp(-6 * seconds)) : WorkDone ?? 0;
        _sinceServed = state.Gesture == Gesture.ServingMortar ? 0 : _sinceServed + seconds;
        _height = isFirst ? state.Height : Mathf.Lerp(_height, state.Height, 1 - Mathf.Exp(-9 * seconds));
        if (posture != _posture)
        {
            if (!isFirst)
            {
                Settle();
                // Whoever is hit while running falls the way he ran.
                _from = Still(_posture!.Value);
                // It is in the air already.
                if (posture == Posture.Steering && HasLaunched) _from = _from with { Tool = Tool.None };
                if (_moving > 0.5f && !_isProne) _from = BodyPose.Blend(_from, Moving(state with { Stance = Stance.Standing, Activity = Activity.Running }), _moving);
            }
            _rises = !isFirst && _isProne && (_posture is Posture.Prone or Posture.Hugging || _posture == Posture.Fallen && _lain is not null) && posture is Posture.Relaxed or Posture.Aiming;
            _sinks = !isFirst && !_isProne && _moving <= 0.5f && _posture is Posture.Relaxed or Posture.Aiming && posture is Posture.Prone or Posture.Hugging;
            _isDiving = !isFirst && !_isProne && _moving > 0.5f && posture is Posture.Prone or Posture.Hugging;
            _wasUpright = !isFirst && !_isProne;
            _thrown = posture == Posture.Fallen && _sinceFlung < 0.4f && !isFirst
                ? (Mathf.Min(6.6f, 2.1f + 1.9f * _blastForce), _blastedAt, _blastForce > 1.5f ? 1 : 0) : null;
            _untilLimp = 0;
            if (posture == Posture.Fallen && !isFirst && Dolls is not null && state.Lift == 0 && _bearing == Bearing.None)
            {
                if (_thrown is { } thrown && BeThrown(thrown.Rise)) _thrown = null;
                else if (_thrown is null) _untilLimp = LimpAfter;
            }
            if (posture == Posture.Fallen) _fellStanding = _height > (KneelingHeight + StandingHeight) / 2 || _moving > 0.5f;
            _change = isFirst ? 1 : 0;
            // Whoever comes into view at his mortar has set it up long ago.
            _since = isFirst && posture == Posture.ServingMortar ? MortarRules.SetUpSeconds : 0;
            _hadLauncherInHand = _posture is Posture.LoadingRocket or Posture.Rocketing;
            _posture = posture;
        }
        else _since += seconds;
        _isProne = state.Stance == Stance.Prone || posture >= Posture.Fallen;
        _gesture = state.Gesture;
        if (_gesture is Gesture.ThrowingSmoke or Gesture.ThrowingGrenade) _isSmoke = _gesture == Gesture.ThrowingSmoke;
        if (!isFirst && state.Wound > _wound) _sinceHit = 0;
        else _sinceHit += seconds;
        _wound = state.Wound;
        if (OnWall is { } wall) _wall = wall;
        _vault = Mathf.MoveToward(_vault, OnWall is not null ? 1 : 0, seconds * 9);
        FeelKick(seconds);
        _aim = Mathf.Lerp(_aim, _sinceShot < ReadySeconds ? _aimsAt : 0, 1 - Mathf.Exp(-9 * seconds));
        _change = Mathf.Min(1, _change + seconds / (posture == Posture.Fallen ? _thrown is { } flight ? FlightSeconds(flight.Rise) + SettleSeconds : _wasUpright && _fellStanding ? FallSeconds : 0.95f : _rises || _sinks ? RiseSeconds : posture >= Posture.Prone ? 0.7f : 0.45f));
        var isMoving = state.Activity != Activity.Idle && posture < Posture.Fallen;
        _moving = isFirst ? isMoving ? 1 : 0 : Mathf.MoveToward(_moving, isMoving ? 1 : 0, seconds * 4);
        _back = isFirst ? Crowded : Mathf.Lerp(_back, Crowded, 1 - Mathf.Exp(-5 * seconds));
        _lift = Mathf.Lerp(_lift, lift, 1 - Mathf.Exp(-5 * seconds));
        if (posture != Posture.Fallen && _change >= 1) _lain = null;
        if (posture == Posture.Fallen && (_doll is not null || _lain is not null))
        {
            LieLimp();
            return;
        }
        _stands = Vector3.Up * _lift + new Basis(Vector3.Up, _yaw) * new Vector3(0, 0, DragGap * Mathf.SmoothStep(0, 1, _drag) - _back) + (_closer = Closer(posture, seconds));
        // The ring of a man in a hole lies on the earth around it.
        _ring.Position = new Basis(Vector3.Up, _yaw) * new Vector3(0, 0, -_back) + (posture == Posture.LayingMine ? Vector3.Zero : _closer) + Vector3.Up * (_lift < -0.1f ? 0.3f : 0.06f + Mathf.Min(_lift, 0.3f));

        UseEdge(posture, seconds, isFirst);
        var pose = Still(posture);
        if (_moving > 0) pose = BodyPose.Blend(pose, Moving(state), Mathf.SmoothStep(0, 1, _moving));
        if (_drag > 0) pose = BodyPose.Blend(pose, BodyPose.Dragged(_travelled / BodyPose.Stride(isRunning: false)), Mathf.SmoothStep(0, 1, _drag));
        if (posture is Posture.Aiming or Posture.Prone && _moving < 1) pose = pose.AimedAt(_aim * (1 - _moving));
        if (posture != Posture.Fallen) pose = Shaken(LookingAround(pose, posture, seconds));
        if (Mathf.Abs(_lean) > 0.2f && !_isProne) pose = pose with { Hips = BodyPose.Turned(_lean * 0.6f) * pose.Hips, Chest = BodyPose.Turned(_lean) * pose.Chest };
        if (Acting is not null) pose = Acting(pose);
        pose = OnGround(pose, state, posture);
        _rig.Take(pose);
        if (_slung is null) return;
        _slung.Visible = pose.Tool is not (Tool.Launcher or Tool.Mortar);
        if (_slungRocket is null) return;
        // Nobody can see how many rockets an enemy has left.
        _slungRocket.Visible = _sinceRocket >= LauncherRules.ReloadSeconds && state.Details is null or { GearLeft: > 0 };
    }

    /// <summary>His head turns before his body does, and while nothing happens he now and then looks to the side.</summary>
    private BodyPose LookingAround(in BodyPose pose, Posture posture, float seconds)
    {
        var watches = posture is Posture.Relaxed or Posture.Aiming or Posture.Prone or Posture.Resting;
        var aside = 0f;
        if (watches && _moving == 0 && _sinceShot > ReadySeconds)
        {
            // Every second time or so he just looks ahead.
            var chance = Mathf.PosMod(Mathf.Sin(Mathf.Floor(_clock / GlanceSeconds) * 12.9898f + _number * 78.233f) * 43758.547f, 1);
            aside = chance < 0.5f ? 0 : (chance - 0.75f) * (posture == Posture.Prone ? 60 : 110);
        }
        _glance = Mathf.Lerp(_glance, aside, 1 - Mathf.Exp(-2.2f * seconds));
        var turned = _glance + (watches ? Mathf.RadToDeg(_turn.Head) : 0);
        return Mathf.Abs(turned) < 0.1f ? pose : pose with { Head = BodyPose.Turned(0, turned) * pose.Head };
    }

    /// <summary>
    /// Behind an edge he lays his weapon on it as long as the simulation lets him look over it. Else he squats behind it with
    /// the weapon at his body. Before a wall he takes the muzzle up.
    /// </summary>
    private void UseEdge(Posture posture, float seconds, bool isFirst)
    {
        var edge = !_isProne && posture is Posture.Relaxed or Posture.Aiming ? Edge : null;
        if (RestsOn is { } rest && !_isProne && posture is Posture.Relaxed or Posture.Aiming) edge = (rest, edge?.Distance ?? 0);
        var isLow = edge is { } low && low.Top <= BodyPose.HighestRest;
        var seesOver = RestsOn is not null || edge is { } seen && _height - Headroom >= seen.Top - Slack;
        if (edge is { } now) _edgeTop = isFirst || _rests + _hides == 0 ? now.Top : Mathf.Lerp(_edgeTop, now.Top, 1 - Mathf.Exp(-8 * seconds));
        var step = isFirst ? 1 : seconds * 3.5f;
        _rests = Mathf.MoveToward(_rests, isLow && seesOver ? 1 : 0, step);
        _hides = Mathf.MoveToward(_hides, isLow && !seesOver ? 1 : 0, step);
        _tucks = Mathf.MoveToward(_tucks, edge is not null && !isLow ? 1 : 0, step);
    }

    private BodyPose AtEdge(BodyPose pose)
    {
        if (_tucks > 0) pose = pose.Tucked(Mathf.SmoothStep(0, 1, _tucks), isHigh: true);
        if (_hides > 0)
        {
            var hidden = BodyPose.Blend(BodyPose.Squatting, BodyPose.KneelingAim.Tucked(1, isHigh: false), Mathf.Clamp((_edgeTop - SquattingHeight) / (KneelingHeight - SquattingHeight), 0, 1));
            pose = BodyPose.Blend(pose, hidden, Mathf.SmoothStep(0, 1, _hides));
        }
        return _rests > 0 ? BodyPose.Blend(pose, BodyPose.Rested(_edgeTop), Mathf.SmoothStep(0, 1, _rests)) : pose;
    }

    /// <summary>The kick of his own weapon, and how he winces when he is hit.</summary>
    private BodyPose Shaken(in BodyPose pose)
    {
        var isKicked = _kick.LengthSquared() > 1e-8f;
        if (!_isProne && _sinceHit < StruckSeconds) return (isKicked ? pose.Kicked(_kick.X, _kick.Y, false) : pose).Struck(_sinceHit / StruckSeconds);
        var wince = _isProne && _sinceHit < FlinchSeconds ? Mathf.Sin(_sinceHit / FlinchSeconds * Mathf.Pi) : 0;
        if (isKicked && wince == 0) return pose.Kicked(_kick.X, _kick.Y, _isProne);
        if (wince == 0) return pose;
        var side = _number % 2 == 0 ? 1 : -1;
        return pose with
        {
            WeaponAt = pose.WeaponAt + new Vector3(0, -0.08f, -0.06f) * wince,
            Weapon = pose.Weapon * BodyPose.Turned(14 * wince),
            Chest = pose.Chest * BodyPose.Turned(12 * wince, 16 * side * wince),
            Head = pose.Head * BodyPose.Turned(16 * wince, -10 * side * wince),
        };
    }

    private Posture PostureOf(in SoldierState state)
    {
        if (_bearing == Bearing.LiesOn) return Posture.OnStretcher;
        // Whoever has been knocked down gets up again after a while.
        if (state.Wound >= Wound.Critical || state.KnockedDown) return Posture.Fallen;
        // Badly wounded he lies where he was hit, his face down.
        if (state.Gesture == Gesture.GivenUp) return state.Stance == Stance.Prone ? Posture.Hugging : Posture.GivenUp;
        var isIdle = state.Activity == Activity.Idle;
        if (state.Gesture == Gesture.Reloading && isIdle) return Posture.Reloading;
        // The simulation lets him kneel for the moment of the throw, but whoever has begun it lying down ends it so.
        if (_posture == Posture.ThrowingProne && isIdle && _since < ThrowSeconds / ReleaseShare) return Posture.ThrowingProne;
        var isRefilling = isIdle && state.Gesture is Gesture.None or Gesture.Resting or Gesture.Refilling && _sinceShot > ReadySeconds && _toStow > 0
            && state.Details is null or { Pressure: < Pressure.Pinned } && !Builds;
        if (Jams && isIdle && state.Stance != Stance.Standing && _sinceShot > ReadySeconds) return Posture.Jamming;
        if (state.Stance == Stance.Prone)
        {
            if (state.Gesture == Gesture.Bandaging) return Posture.SelfAid;
            if (state.Gesture is Gesture.ThrowingSmoke or Gesture.ThrowingGrenade) return Posture.ThrowingProne;
            if (isRefilling) return Posture.RefillingProne;
            if (state.Gesture == Gesture.Launching && isIdle && Gear == GearType.Launcher) return Posture.LoadingRocket;
            var hidesHead = state.Details is { Pressure: Pressure.Paralysed } or { Action: ActionKind.Dodge };
            return hidesHead && _sinceShot > 1 ? Posture.Hugging : Posture.Prone;
        }
        switch (state.Gesture)
        {
            case Gesture.ThrowingSmoke or Gesture.ThrowingGrenade: return Posture.Throwing;
            case Gesture.Digging when isIdle: return Work switch
            {
                WorkKind.Sandbags => Posture.Stacking,
                WorkKind.Wire => Posture.Wiring,
                WorkKind.Mine or WorkKind.TankMine => Posture.LayingMine,
                WorkKind.TankTrap or WorkKind.DroneNet => Posture.Building,
                _ => Posture.Digging,
            };
            case Gesture.Resting when isIdle && state.Stance == Stance.Kneeling: return Posture.Resting;
            case Gesture.Treating or Gesture.Dragging: return Posture.Treating;
            case Gesture.PickingUp: return Posture.PickingUp;
        }
        if (isIdle && Gear == GearType.Launcher && (state.Gesture == Gesture.Launching || _sinceRocket < FollowSeconds + SwingSeconds)) return Posture.Rocketing;
        if (isIdle && Gear == GearType.Mortar && (state.Gesture == Gesture.ServingMortar || _posture == Posture.ServingMortar && _sinceServed < (_sinceBomb < _since ? WatchSeconds : 0) + FoldSeconds)) return Posture.ServingMortar;
        if (isIdle && state.Gesture == Gesture.Flying)
        {
            // Whoever comes into view while he does it has started it long ago.
            var hasStarted = _posture is null or Posture.Steering || _posture == Posture.Launching && (HasLaunched || _since >= Balance.Default.Drones.LaunchSeconds + 1);
            return hasStarted ? Posture.Steering : Posture.Launching;
        }
        if (isRefilling) return Posture.Refilling;
        if (isIdle && _sinceShot > ReadySeconds)
        {
            if (Builds) return Posture.Building;
            if (IsAtDoor) return Posture.AtDoor;
        }
        return state.Stance == Stance.Standing && _sinceShot > ReadySeconds ? Posture.Relaxed : Posture.Aiming;
    }

    private float WireRound => _clock * 0.19f;
    private float DisarmRound => _clock * 0.17f;
    private float HammerRound => _clock * 0.9f + _number * 0.37f;

    /// <summary>The work of his hands and how far, from 0 to 1, he is with it, so that it can be heard at the right moment. Null while they do anything else.</summary>
    public (Handwork Kind, float Share)? Handwork => _posture switch
    {
        Posture.Wiring => (Game.Handwork.Wiring, Mathf.PosMod(WireRound, 1)),
        Posture.Building => (Game.Handwork.Hammering, Mathf.PosMod(HammerRound, 1)),
        Posture.LayingMine when WorkDone is null => (Game.Handwork.Disarming, Mathf.PosMod(DisarmRound, 1)),
        Posture.LayingMine => (Game.Handwork.LayingMine, _laid),
        _ => null,
    };

    /// <summary>How he stays in one place, on the way from his last posture.</summary>
    private BodyPose Still(Posture posture)
    {
        if (posture == Posture.Fallen && _lain is { } lain) return lain;
        var pose = posture switch
        {
            Posture.Relaxed => AtEdge(BodyPose.Ready),
            Posture.Aiming => AtEdge(Upright()),
            Posture.Treating => BodyPose.Bandaging(_clock * 0.7f),
            Posture.Throwing => BodyPose.Throwing(Mathf.Min(1, _since / ThrowSeconds * ReleaseShare)),
            Posture.ThrowingProne => BodyPose.ThrowingProne(Mathf.Min(1, _since / ThrowSeconds * ReleaseShare)),
            Posture.Wiring => BodyPose.Wiring(WireRound),
            Posture.LayingMine => WorkDone is null ? BodyPose.Disarming(DisarmRound) : BodyPose.LayingMine(_laid, Work == WorkKind.TankMine),
            Posture.Refilling or Posture.RefillingProne => BodyPose.Refilling(Refilled, Mathf.SmoothStep(0, 1, Mathf.Min(_since, _toStow) / BoxSeconds), _isProne),
            Posture.Reloading when Weapon == WeaponType.MachineGun => BodyPose.ReloadingBelt(_isProne ? BodyPose.ProneAim : Upright(), Mathf.Min(1, _since / Balance.Default.Weapons[Weapon].ReloadSeconds), _isProne),
            Posture.Reloading => BodyPose.Reloading(_isProne ? BodyPose.ProneAim : Upright(), Mathf.Min(1, _since / Balance.Default.Weapons[Weapon].ReloadSeconds), _isProne),
            Posture.Stacking => BodyPose.Stacking(_clock * 0.3f),
            Posture.Resting => BodyPose.Resting,
            Posture.GivenUp => BodyPose.GivenUp,
            Posture.PickingUp => BodyPose.Treating,
            // Some work high on the wall and some low, each in his own time.
            Posture.Building => BodyPose.Hammering(HammerRound, isKneeling: _number % 3 == 0),
            Posture.AtDoor => BodyPose.AtDoor(_height < (KneelingHeight + StandingHeight) / 2),
            Posture.Launching => BodyPose.Launching(Mathf.Min(1, _since / Balance.Default.Drones.LaunchSeconds)),
            Posture.Steering => BodyPose.Steering(_clock * 0.16f),
            Posture.Rocketing => Rocketing(),
            Posture.ServingMortar => ServingMortar(),
            Posture.LoadingRocket => BodyPose.LoadingRocketProne(Loaded),
            Posture.Jamming => _isProne ? BodyPose.JammingProne(_clock * 0.07f) : BodyPose.Jamming(_clock * 0.07f),
            Posture.SelfAid => BodyPose.SelfAid(_clock * 0.6f),
            Posture.Digging => BodyPose.Digging(_clock * 0.55f),
            Posture.Prone => BodyPose.ProneAim,
            Posture.Hugging => BodyPose.Hugging,
            Posture.OnStretcher => BodyPose.OnStretcher,
            _ => FallsBackwards ? BodyPose.FallenOnBack : BodyPose.FallenOnFace,
        };
        if (posture is not (Posture.Rocketing or Posture.LoadingRocket or Posture.ServingMortar)) pose = pose.OverGear(_gearDepth);
        if (posture < Posture.Prone)
        {
            var breath = Mathf.Sin(_clock * 1.7f);
            pose = pose with { Chest = pose.Chest * BodyPose.Turned(breath * 0.7f), HipsAt = pose.HipsAt + Vector3.Up * breath * 0.002f };
        }
        if (_change >= 1) return pose;
        // Nobody sinks straight to the ground: he leaps, or his knees give way first.
        if (_isDiving) return Through(BodyPose.Diving, pose, 0.45f);
        if (posture == Posture.Fallen && _thrown is { } flight)
        {
            var landsAt = FlightSeconds(flight.Rise) / (FlightSeconds(flight.Rise) + SettleSeconds);
            var thrown = BodyPose.Thrown(FallsBackwards, Mathf.Min(1, _change / landsAt), Mathf.Max(0, (_change - landsAt) / (1 - landsAt)));
            return BodyPose.Blend(_from, thrown, Mathf.SmoothStep(0, 0.1f, _change));
        }
        if (_rises || _sinks)
        {
            var isKneeling = _height < (KneelingHeight + StandingHeight) / 2;
            var between = _rises && _lain is { } lay ? _lainOnBack ? BodyPose.RisingFromBack(_change, isKneeling, lay.HipsAt) : BodyPose.Rising(_change, isKneeling, lay.HipsAt)
                : BodyPose.Rising(_rises ? _change : 1 - _change, isKneeling);
            return BodyPose.Blend(BodyPose.Blend(_from, between, Mathf.SmoothStep(0, 0.22f, _change)), pose, Mathf.SmoothStep(0.62f, 1, _change));
        }
        if (posture == Posture.Fallen && _wasUpright && !_fellStanding) return Through(BodyPose.Buckling(FallsBackwards), pose, 0.42f);
        if (posture == Posture.Fallen && _wasUpright) return BodyPose.Blend(_from, BodyPose.Falling(FallsBackwards, _change), Mathf.SmoothStep(0, 0.14f, _change));
        return BodyPose.Blend(_from, pose, Mathf.SmoothStep(0, 1, _change));
    }

    private Vector3 Closer(Posture posture, float seconds)
    {
        var wanted = Aside;
        if (posture == Posture.LayingMine && _moving == 0)
        {
            wanted = WorkPlace - Position - new Basis(Vector3.Up, _yaw) * new Vector3(0, 0, BodyPose.MineReach);
            wanted = (wanted with { Y = 0 }).LimitLength(0.6f);
        }
        return _closer.IsEqualApprox(wanted) ? wanted : _closer.Lerp(wanted, 1 - Mathf.Exp(-5 * seconds));
    }

    private float ThrowSeconds => _isSmoke ? SmokeSeconds : GrenadeSeconds;

    /// <summary>Each magazine takes as long as the simulation needs for the next. Two of the small movements go into that.</summary>
    private float Refilled => Mathf.Max(0, _since - BoxSeconds) / MagazineSeconds * 2;

    private bool FallsBackwards => _lie is not null || (_fallsBack ?? _number % 2 == 0);

    private float FallSeconds => (FallsBackwards ? Moves.FallBack : Moves.FallForward).Seconds / FallHaste;

    /// <summary>The shoulder is a spring that a shot pushes back.</summary>
    private void FeelKick(float seconds)
    {
        // In small steps, or it would swing itself up on a slow computer.
        for (var left = Mathf.Min(seconds, 0.25f); left > 0; left -= 0.01f)
        {
            var step = Mathf.Min(left, 0.01f);
            _kickSpeed += (-KickStiffness * KickStiffness * _kick - 1.7f * KickStiffness * _kickSpeed) * step;
            _kick += _kickSpeed * step;
        }
        if (_kick.LengthSquared() < 1e-8f && _kickSpeed.LengthSquared() < 1e-5f) (_kick, _kickSpeed) = (Vector2.Zero, Vector2.Zero);
    }

    private Ragdoll? _doll;
    private BodyPose? _lain;
    private float _lainYaw;
    private bool _lainOnBack;
    private Vector3 _landing;
    private float _sinceFlung = 1000;
    private float _untilLimp;
    private Transform3D[]? _parts, _partsBefore;

    /// <summary>Whoever is shot still reels for so long before his body gives way.</summary>
    private const float LimpAfter = 0.24f;

    private Transform3D Rig => new(new Basis(Vector3.Up, _lainYaw), GlobalPosition + _rig.Position);

    /// <summary>Has the limp bodies made in his size. All men are of the same.</summary>
    public void Stock(Ragdolls dolls) => dolls.Stock(_rig);

    /// <summary>The blast takes him away as a limp body. False when too many are in the air already.</summary>
    private bool BeThrown(float rise)
    {
        // From where he was seen last.
        _rig.Position += _blastedAt - Position;
        var speed = ((_landing - _blastedAt) with { Y = 0 } / (FlightSeconds(rise) + 0.35f)).LimitLength(9);
        // When something keeps him where he is, he strikes against it.
        if (speed.Length() < 1.2f) speed = _blastWay * 1.2f;
        speed += Vector3.Up * rise;
        var spin = Vector3.Up.Cross(_blastWay) * (1.2f + 1.6f * _blastForce) * (0.5f + GD.Randf()) + Vector3.Up * (GD.Randf() - 0.5f) * 5;
        return GoLimp(null, 0, speed, spin, _landing);
    }

    private bool GoLimp(Transform3D[]? before, float seconds, Vector3 speed, Vector3 spin, Vector3 goal)
    {
        _doll = Dolls?.Begin(_rig, before, seconds, speed, spin, goal);
        if (_doll is null) return false;
        (_lainYaw, _lain) = (_yaw, null);
        return true;
    }

    /// <summary>He begins to fall in a ready-made way, and the limp body goes on just as fast.</summary>
    private void GoLimpSoon(float seconds)
    {
        _untilLimp -= seconds;
        if (_posture != Posture.Fallen || seconds <= 0) return;
        (_partsBefore, _parts) = (_parts, _partsBefore ?? new Transform3D[Ragdoll.Parts]);
        for (var i = 0; i < _parts.Length; i++) _parts[i] = _rig.PlaceOf((Ragdoll.Part)i);
        if (_untilLimp > 0) return;
        var way = new Basis(Vector3.Up, _yaw) * (FallsBackwards ? Vector3.Forward : Vector3.Back);
        GoLimp(_partsBefore, seconds, way * 0.5f, Vector3.Up.Cross(way) * 0.8f, GlobalPosition);
        (_parts, _partsBefore) = (null, null);
    }

    private void LieLimp()
    {
        _slope = Quaternion.Identity;
        _rig.Position = _stands = new Basis(Vector3.Up, _yaw) * new Vector3(0, 0, DragGap * Mathf.SmoothStep(0, 1, _drag));
        _ring.Position = Vector3.Up * 0.06f;
        if (_doll is not null)
        {
            _change = 1;
            _yaw = _lainYaw;
            if (_doll.IsAtRest) ComeToRest();
            else _rig.Take(_doll.PoseIn(Rig, (float)Engine.GetPhysicsInterpolationFraction()));
        }
        // Whoever has been pulled along lies on his back from then on.
        if (_drag >= 1) _lain = null;
        if (_lain is not { } lain) return;
        _rig.Take(_drag > 0 ? BodyPose.Blend(lain, BodyPose.Dragged(_travelled / BodyPose.Stride(isRunning: false)), Mathf.SmoothStep(0, 1, _drag)) : lain);
    }

    /// <summary>From now on he costs nothing and lies as he has fallen.</summary>
    private void ComeToRest()
    {
        (_lainYaw, _lainOnBack) = _doll!.Lie();
        _yaw = _lainYaw;
        _rig.Position = _stands = Vector3.Zero;
        _lain = _doll.PoseIn(Rig, 1);
        _doll.Release();
        _doll = null;
    }

    /// <summary>Throws him through the air, or only pushes him.</summary>
    private void BeBlasted()
    {
        _rig.Position = _stands;
        if (_thrown is { } flight)
        {
            var length = FlightSeconds(flight.Rise);
            var time = Mathf.Min(_change * (length + SettleSeconds), length);
            // The simulation has him at once where he comes down.
            _rig.Position += (flight.From - Position) * (1 - time / length) + Vector3.Up * Mathf.Max(0, flight.Rise * time - Gravity / 2 * time * time);
            if (flight.Turns > 0 && time < length && !FallsBackwards) Tilt(Mathf.Tau * flight.Turns * Mathf.SmoothStep(0, 1, time / length));
            return;
        }
        // Whoever keeps on his feet staggers.
        if (_sinceBlast > 1.2f || _posture == Posture.Fallen) return;
        var push = Mathf.Min(1, _blastForce) * Mathf.Exp(-3.5f * _sinceBlast) * Mathf.Sin(Mathf.Min(1, _sinceBlast * 7) * Mathf.Pi / 2);
        _rig.Position += _blastWay * 0.3f * push + Vector3.Up * (_isProne ? 0.08f * push : 0);
        if (!_isProne) Tilt(0.42f * push);

        // Over in the direction of the blast, around the middle of his body.
        void Tilt(float angle)
        {
            var turn = new Basis(Vector3.Up.Cross(_blastWay).Normalized(), angle);
            var middle = Vector3.Up * (_isProne ? 0.4f : 0.7f);
            _rig.Basis = turn * _rig.Basis;
            _rig.Position += middle - turn * middle;
        }
    }

    /// <summary>Where he is drawn as long as no blast moves him.</summary>
    private Vector3 _stands;

    // How far, from 0 to 1, he has laid his weapon on the edge before him, hides behind it, or holds the weapon up before a wall.
    private float _rests, _hides, _tucks;
    private float _edgeTop;

    /// <summary>He leans into it when he starts to run and leans back when he stops.</summary>
    private void Lean(float seconds)
    {
        if (seconds <= 0) return;
        var speed = Mathf.Min(6, _covered / seconds);
        _covered = 0;
        _speed = Mathf.Lerp(_speed, speed, 1 - Mathf.Exp(-3.5f * seconds));
        _lean = Mathf.Lerp(_lean, Mathf.Clamp((speed - _speed) * 7, -13, 15), 1 - Mathf.Exp(-10 * seconds));
    }

    /// <summary>Puts both feet on the ground as it is under them, and lays a man who lies down along the slope.</summary>
    private BodyPose OnGround(in BodyPose pose, in SoldierState state, Posture posture)
    {
        var isFlat = Ground is null || _bearing == Bearing.LiesOn || state.Lift != 0 || _vault > 0 || Mathf.Abs(_lift) > 0.05f;
        var yaw = new Basis(Vector3.Up, _yaw);
        if (isFlat || !_isProne)
        {
            _slope = Quaternion.Identity;
            if (isFlat || pose.ToolStands > 0) return pose;
            float left = Under(pose.LeftFoot), right = Under(pose.RightFoot);
            if (Mathf.Abs(left) < 0.015f && Mathf.Abs(right) < 0.015f) return pose;
            // The knees make up for the rest.
            var hips = 0.5f * (left + right) + 0.5f * Mathf.Min(0, Mathf.Min(left, right) - 0.5f * (left + right));
            return pose with
            {
                LeftFoot = pose.LeftFoot + Vector3.Up * left,
                RightFoot = pose.RightFoot + Vector3.Up * right,
                HipsAt = pose.HipsAt + Vector3.Up * hips,
            };
        }
        var ahead = Under(Vector3.Back * SlopeReach) - Under(Vector3.Forward * SlopeReach);
        var aside = Under(Vector3.Right * SlopeReach) - Under(Vector3.Left * SlopeReach);
        var up = (yaw * new Vector3(-aside, 2 * SlopeReach, -ahead)).Normalized();
        _slope = up.Y > 0.9999f ? Quaternion.Identity : new Quaternion(Vector3.Up, up);
        return pose;

        float Under(Vector3 at) => Mathf.Clamp(Ground!(Position + _stands + yaw * at) - Position.Y, -0.4f, 0.4f);
    }

    private BodyPose Through(in BodyPose middle, in BodyPose end, float at) => _change < at
        ? BodyPose.Blend(_from, middle, Mathf.Sin(_change / at * Mathf.Pi / 2))
        : BodyPose.Blend(middle, end, 1 - Mathf.Cos((_change - at) / (1 - at) * Mathf.Pi / 2));

    /// <summary>In the shoulder, as high on his legs as the simulation has him.</summary>
    private BodyPose Upright() => BodyPose.Blend(BodyPose.KneelingAim, BodyPose.Aim,
        Mathf.Clamp((_height - KneelingHeight) / (StandingHeight - KneelingHeight), 0, 1));

    /// <summary>Sets up the mortar and drops one bomb after the other into it. After the last he folds it up again.</summary>
    private BodyPose ServingMortar()
    {
        // Whoever is called away before the first bomb folds it up from where he has got to.
        var folding = _sinceServed - (_sinceBomb < _since ? WatchSeconds : 0);
        if (_gesture != Gesture.ServingMortar && folding > 0) return BodyPose.SettingUpMortar(Mathf.Min(_setUp, BodyPose.MortarStands) * (1 - Mathf.Min(1, folding / FoldSeconds)));
        _setUp = Mathf.Min(1, _since / (MortarRules.SetUpSeconds - FirstBombSeconds));
        if (_sinceBomb < _since) return BodyPose.DroppingBombs(Mathf.Min(1, _sinceBomb / MortarRules.SecondsBetweenBombs));
        var left = MortarRules.SetUpSeconds - _since;
        if (left > FirstBombSeconds) return BodyPose.SettingUpMortar(_since / (MortarRules.SetUpSeconds - FirstBombSeconds));
        var share = 1 - Mathf.Max(0, left) / FirstBombSeconds;
        return BodyPose.Blend(BodyPose.SettingUpMortar(1), BodyPose.DroppingBombs(Mathf.Lerp(0.3f, 1, share)), Mathf.SmoothStep(0, 0.2f, share));
    }

    /// <summary>He loads in the last seconds before he aims again, or as soon as he has got to it.</summary>
    private float Loaded
    {
        get
        {
            var end = LauncherRules.ReloadSeconds - LauncherRules.AimSeconds;
            var start = Mathf.Clamp(_sinceRocket - _since, end - LoadSeconds, end - 1);
            return Mathf.Clamp((_sinceRocket - start) / (end - start), 0, 1);
        }
    }

    /// <summary>Takes the launcher from his back and aims. After a shot he puts it back, or loads it when he is to fire again.</summary>
    private BodyPose Rocketing()
    {
        var stance = Upright();
        var aimsFrom = LauncherRules.ReloadSeconds - LauncherRules.AimSeconds;
        var takenAt = _sinceRocket - _since;
        if (takenAt >= aimsFrom) return BodyPose.Shouldering(stance, _hadLauncherInHand ? 1 : Mathf.Min(1, _since / SwingSeconds));

        var aim = BodyPose.AimingRocket(stance);
        if (_sinceRocket >= aimsFrom) return _hadLauncherInHand ? aim : BodyPose.Blend(BodyPose.LoadingRocket(stance, 1), aim, Mathf.SmoothStep(0, LowerSeconds, _sinceRocket - aimsFrom));
        if (_sinceRocket < FollowSeconds)
        {
            // Such a tube has hardly any kick, but it suddenly weighs less.
            var jolt = Mathf.Exp(-_sinceRocket * 9);
            return aim with { Rocket = null, ToolAt = aim.ToolAt + new Vector3(0, 0.02f, -0.03f) * jolt, ToolTurn = aim.ToolTurn * BodyPose.Turned(-4 * jolt), Chest = aim.Chest * BodyPose.Turned(-3 * jolt) };
        }
        if (_gesture != Gesture.Launching) return BodyPose.Shouldering(stance, 1 - Mathf.Min(1, (_sinceRocket - FollowSeconds) / SwingSeconds)) with { Rocket = null };
        var lap = BodyPose.LoadingRocket(stance, Loaded);
        return BodyPose.Blend(aim with { Rocket = null }, lap, takenAt > 0 ? 1 : Mathf.SmoothStep(0, LowerSeconds, _sinceRocket - FollowSeconds));
    }

    private BodyPose Moving(in SoldierState state)
    {
        if (state.Stance == Stance.Prone) return BodyPose.Crawling(_travelled / BodyPose.CrawlStride);
        if (state.Gesture == Gesture.Dragging) return BodyPose.Dragging(_travelled / BodyPose.Stride(isRunning: false));
        if (state.Gesture == Gesture.GivenUp) return BodyPose.GivenUpWalking(_travelled / BodyPose.Stride(isRunning: false));
        if (_bearing == Bearing.Carries) return BodyPose.Carrying(_travelled / BodyPose.Stride(isRunning: false)).OverGear(_gearDepth);
        if (_vault <= 0) return Going(state);
        var vaulting = BodyPose.Vaulting(_wall.Share, _wall.Height);
        return _vault >= 1 ? vaulting : BodyPose.Blend(Going(state), vaulting, Mathf.SmoothStep(0, 1, _vault));
    }

    private BodyPose Going(in SoldierState state)
    {
        if (IsIndoors) return InHisDirection(BodyPose.Clearing(_travelled / BodyPose.Stride(isRunning: false), Mathf.Sin(_clock * 0.8f + _number)).Stepping(Moves.Creep, _travelled, 1));
        var isRunning = state.Activity == Activity.Running;
        var crouch = Mathf.Clamp((StandingHeight - _height) * 0.5f, 0, 0.32f);
        var going = isRunning ? BodyPose.Running(_travelled / BodyPose.Stride(isRunning), crouch) : BodyPose.Moving(_travelled / BodyPose.Stride(isRunning), isRunning, crouch);
        return InHisDirection(isRunning ? going : going.Stepping(Moves.Creep, _travelled, Mathf.SmoothStep(0.1f, 0.2f, crouch)));
    }

    /// <summary>Whoever keeps his eyes on the enemy while he goes back or aside sets his feet that way.</summary>
    private BodyPose InHisDirection(BodyPose going)
    {
        going = going.Stepping(Moves.CreepAside, _travelled, Mathf.SmoothStep(0.55f, 0.85f, Mathf.Abs(_heading.X)), isReversed: _heading.X < 0);
        return going.Stepping(Moves.BackAway, _travelled, Mathf.SmoothStep(0.35f, 0.7f, -_heading.Y));
    }

    private void ShowAlert(in SoldierState state)
    {
        var alert = AlertOf(state);
        // Most men have none, and even an empty one would cost something in every picture.
        _alert.Visible = alert.Text.Length > 0;
        if (!_alert.Visible) return;
        if (_alert.Text != alert.Text) _alert.Text = alert.Text;
        _alert.Modulate = alert.Color;
        _alert.Position = Vector3.Up * (state.Height + 0.55f);
    }

    /// <summary>The mark above an own man in distress. It is empty while all is well.</summary>
    public static (string Text, Color Color) AlertOf(in SoldierState state) => state switch
    {
        { Details: null } or { Wound: Wound.Dead } => ("", Colors.White),
        { Wound: >= Wound.Severe, Details.IsBleeding: true } => ("+", new Color("c8402f")),
        // He will live, but needs a medic or the tent to get up again.
        { Wound: >= Wound.Severe } => ("+", new Color("d98a1f")),
        { Details.Spirit: Spirit.Broken } => ("!!", new Color("c8402f")),
        { Details.Pressure: >= Pressure.Pinned } => ("!", new Color("d98a1f")),
        _ => ("", Colors.White),
    };

    /// <summary>A flat hard case for the drones.</summary>
    private static ArrayMesh CreateDroneCase()
    {
        var sketch = new MeshSketch { Paint = new Color("3b3e39") };
        sketch.Box(new Vector3(0, 0.02f, -0.41f), new Vector3(0.44f, 0.4f, 0.13f), 0.96f);
        sketch.Paint = new Color("26282a");
        sketch.Box(new Vector3(0, 0.02f, -0.41f), new Vector3(0.45f, 0.012f, 0.14f));
        sketch.Rod(new Vector3(-0.07f, 0.245f, -0.41f), new Vector3(0.07f, 0.245f, -0.41f), 0.012f);
        foreach (var side in new[] { -1, 1 }) sketch.Rod(new Vector3(side * 0.07f, 0.2f, -0.41f), new Vector3(side * 0.07f, 0.245f, -0.41f), 0.01f);
        return sketch.Build(WorldMaterials.Surface(0.2f, 0.4f, 0.7f));
    }

    /// <summary>A radio pack with cooling fins and three antennas of different length.</summary>
    private static ArrayMesh CreateJammerPack()
    {
        var sketch = new MeshSketch { Paint = new Color("444837") };
        sketch.Box(new Vector3(0, 0.04f, -0.41f), new Vector3(0.32f, 0.4f, 0.15f), 0.95f);
        sketch.Paint = new Color("2b2d2e");
        for (var i = 0; i < 6; i++) sketch.Box(new Vector3(0, -0.09f + i * 0.045f, -0.492f), new Vector3(0.26f, 0.012f, 0.02f));
        for (var i = 0; i < 3; i++)
        {
            var foot = new Vector3(-0.11f + i * 0.11f, 0.23f, -0.41f);
            sketch.Rod(foot, foot + Vector3.Up * 0.06f, 0.016f);
            sketch.Rod(foot + Vector3.Up * 0.05f, foot + new Vector3((i - 1) * 0.05f, 0.36f + 0.14f * i, -0.02f), 0.007f, 6);
        }
        return sketch.Build(WorldMaterials.Surface(0.2f, 0.4f, 0.7f));
    }

    /// <summary>A white bag on the back tells the medic from the others.</summary>
    private static ArrayMesh CreateMedicBag()
    {
        var sketch = new MeshSketch { Paint = new Color("e4dfd0") };
        sketch.Box(new Vector3(0, 0.02f, -0.4f), new Vector3(0.3f, 0.3f, 0.12f), 0.9f);
        sketch.Paint = new Color("8f8a78");
        sketch.Box(new Vector3(0, 0.06f, -0.465f), new Vector3(0.3f, 0.025f, 0.012f));
        return sketch.Build(WorldMaterials.Surface(0.2f, 0.4f));
    }
}