using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Shows one soldier: his body in the posture that the simulation reports, his ring and his sign.</summary>
public partial class SoldierView : Node3D
{
    private const float StandingHeight = 1.67f;
    private const float KneelingHeight = 1.07f;

    /// <summary>So long the simulation takes to throw a grenade.</summary>
    private const float ThrowSeconds = 1.5f;

    /// <summary>So long he keeps the weapon in the shoulder after a shot.</summary>
    private const float ReadySeconds = 5;

    private static readonly Mesh MedicBag = CreateMedicBag();
    private static readonly Mesh Launcher = CreateLauncher(new Vector3(0.26f, -0.3f, -0.27f), new Vector3(-0.24f, 0.55f, -0.27f));
    private static readonly Mesh ShoulderedLauncher = CreateLauncher(new Vector3(-0.2f, 0.22f, -0.55f), new Vector3(-0.2f, 0.22f, 0.45f));

    private readonly SoldierRig _rig;
    private readonly int _number;
    private readonly MeshInstance3D _ring;
    private readonly Material _ringMaterial;
    private readonly Material _selectedMaterial;
    private readonly Label3D _alert = WorldSpace.Sign(30);

    private readonly MeshInstance3D? _slung;
    private readonly MeshInstance3D? _shouldered;

    private Posture? _posture;
    private BodyPose _from;
    private float _change = 1;
    private float _height;
    private float _moving;
    private float _travelled;
    private float _lift;
    private float _clock;
    private float _sinceShot = 1000;
    private float _waiting;
    private float _throwing;

    private enum Posture
    {
        Relaxed,
        Aiming,
        Treating,
        Throwing,
        Digging,
        Prone,
        Hugging,
        Fallen,
    }

    /// <summary>The weapon this figure was built with.</summary>
    public WeaponType Weapon { get; }

    /// <summary>What it carries on its back.</summary>
    public GearType Gear { get; }

    public SoldierView(int number, bool isMedic, WeaponType weapon, GearType gear, Material uniform, Material ring, Material selected)
    {
        (_number, _ringMaterial, _selectedMaterial) = (number, ring, selected);
        (Weapon, Gear) = (weapon, gear);
        _clock = number * 1.7f;
        _rig = new SoldierRig(weapon == WeaponType.MachineGun ? WeaponModel.MachineGun : WeaponModel.Rifle, uniform);
        if (isMedic) _rig.Wear(MedicBag);
        if (gear == GearType.Launcher) 
        {
            _slung = _rig.Wear(Launcher);
            _shouldered = _rig.Wear(ShoulderedLauncher);
            _shouldered.Visible = false;
        }
        AddChild(_rig);
        _ring = new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.62f, OuterRadius = 0.68f, Rings = 40, RingSegments = 4 },
            Position = Vector3.Up * 0.06f,
            Scale = new Vector3(1, 0.3f, 1),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = ring,
        };
        AddChild(_ring);
        AddChild(_alert);
    }

    public bool Selected
    {
        set
        {
            _ring.MaterialOverride = value ? _selectedMaterial : _ringMaterial;
            _ring.Scale = value ? new Vector3(1.12f, 0.5f, 1.12f) : new Vector3(1, 0.3f, 1);
        }
    }

    public void Fired() => _sinceShot = 0;

    /// <summary>
    /// Lift is how high he stands above the ground, on a wall that he climbs, or below it in a trench. The body only follows
    /// after the given pause, which saves time for men far away.
    /// </summary>
    public void Show(Vector3 position, float facing, in SoldierState state, float lift, float seconds, float pause)
    {
        var moved = new Vector2(position.X - Position.X, position.Z - Position.Z).Length();
        _travelled += Mathf.Min(moved, 0.5f);
        Position = position;
        _ring.Visible = state.Wound < Wound.Critical;
        ShowAlert(state);
        if (_slung is not null) (_slung.Visible, _shouldered!.Visible) = (state.Gesture != Gesture.Launching, state.Gesture == Gesture.Launching);

        _waiting += seconds;
        if (_posture is not null && _waiting < pause) return;
        var step = _waiting;
        _waiting = 0;
        _rig.Rotation = new Vector3(0, WorldSpace.ToYaw(facing) + Mathf.Pi, 0);
        Pose(state, lift, step);
    }

    private void Pose(in SoldierState state, float lift, float seconds)
    {
        var isFirst = _posture is null;
        var posture = PostureOf(state);
        // Nothing moves any more.
        if (_posture == Posture.Fallen && posture == Posture.Fallen && _change >= 1) return;

        _clock += seconds;
        _sinceShot += seconds;
        _height = isFirst ? state.Height : Mathf.Lerp(_height, state.Height, 1 - Mathf.Exp(-9 * seconds));
        if (posture != _posture)
        {
            if (!isFirst) _from = Still(_posture!.Value);
            _change = isFirst ? 1 : 0;
            _posture = posture;
        }
        _throwing = posture == Posture.Throwing ? _throwing + seconds : 0;
        _change = Mathf.Min(1, _change + seconds / (posture >= Posture.Prone ? 0.7f : 0.45f));
        var isMoving = state.Activity != Activity.Idle && posture != Posture.Fallen;
        _moving = isFirst ? isMoving ? 1 : 0 : Mathf.MoveToward(_moving, isMoving ? 1 : 0, seconds * 4);
        _lift = Mathf.Lerp(_lift, lift, 1 - Mathf.Exp(-5 * seconds));
        _rig.Position = Vector3.Up * _lift;
        // The ring of a man in a hole lies on the earth around it.
        _ring.Position = Vector3.Up * (_lift < -0.1f ? 0.3f : 0.06f + Mathf.Min(_lift, 0.3f));

        var pose = Still(posture);
        if (_moving > 0) pose = BodyPose.Blend(pose, Moving(state), Mathf.SmoothStep(0, 1, _moving));
        _rig.Take(pose);
    }

    private Posture PostureOf(in SoldierState state)
    {
        if (state.Wound >= Wound.Critical) return Posture.Fallen;
        if (state.Stance == Stance.Prone)
            return state.Details is { Pressure: Pressure.Paralysed } && _sinceShot > 1 ? Posture.Hugging : Posture.Prone;
        switch (state.Details?.Action)
        {
            case ActionKind.ThrowSmoke or ActionKind.ThrowGrenade: return Posture.Throwing;
            case ActionKind.Dig when state.Activity == Activity.Idle: return Posture.Digging;
            case ActionKind.Rescue or ActionKind.TakeWeapon when state.Stance == Stance.Kneeling: return Posture.Treating;
        }
        return state.Stance == Stance.Standing && _sinceShot > ReadySeconds ? Posture.Relaxed : Posture.Aiming;
    }

    /// <summary>How he stays in one place, on the way from his last posture.</summary>
    private BodyPose Still(Posture posture)
    {
        var pose = posture switch
        {
            Posture.Relaxed => BodyPose.Ready,
            Posture.Aiming => BodyPose.Blend(BodyPose.KneelingAim, BodyPose.Aim,
                Mathf.Clamp((_height - KneelingHeight) / (StandingHeight - KneelingHeight), 0, 1)),
            Posture.Treating => BodyPose.Treating,
            Posture.Throwing => BodyPose.Throwing(Mathf.Min(1, _throwing / ThrowSeconds)),
            Posture.Digging => BodyPose.Digging(_clock * 0.55f),
            Posture.Prone => BodyPose.ProneAim,
            Posture.Hugging => BodyPose.Hugging,
            _ => _number % 2 == 0 ? BodyPose.FallenOnBack : BodyPose.FallenOnFace,
        };
        if (posture < Posture.Prone)
        {
            var breath = Mathf.Sin(_clock * 1.7f);
            pose = pose with { Chest = pose.Chest * BodyPose.Turned(breath * 0.7f), HipsAt = pose.HipsAt + Vector3.Up * breath * 0.002f };
        }
        return _change < 1 ? BodyPose.Blend(_from, pose, Mathf.SmoothStep(0, 1, _change)) : pose;
    }

    private BodyPose Moving(in SoldierState state)
    {
        if (state.Stance == Stance.Prone) return BodyPose.Crawling(_travelled / BodyPose.CrawlStride);
        if (state is { Stance: Stance.Kneeling, Details.Action: ActionKind.Rescue }) return BodyPose.Dragging(_travelled / BodyPose.Stride(isRunning: false));
        var isRunning = state.Activity == Activity.Running;
        var crouch = state.Activity == Activity.Climbing ? 0.2f : Mathf.Clamp((StandingHeight - _height) * 0.5f, 0, 0.32f);
        return BodyPose.Moving(_travelled / BodyPose.Stride(isRunning), isRunning, crouch);
    }

    private void ShowAlert(in SoldierState state)
    {
        (_alert.Text, _alert.Modulate) = AlertOf(state);
        _alert.Position = Vector3.Up * (state.Height + 0.55f);
    }

    /// <summary>The mark above an own man in distress. It is empty while all is well.</summary>
    public static (string Text, Color Color) AlertOf(in SoldierState state) => state switch
    {
        { Details: null } or { Wound: Wound.Dead } => ("", Colors.White),
        { Wound: >= Wound.Severe } => ("+", new Color("c8402f")),
        { Details.Spirit: Spirit.Broken } => ("!!", new Color("c8402f")),
        { Details.Pressure: >= Pressure.Pinned } => ("!", new Color("d98a1f")),
        _ => ("", Colors.White),
    };

    /// <summary>A long tube with a rocket sticking out at the front, slung across the back or on the shoulder.</summary>
    private static ArrayMesh CreateLauncher(Vector3 low, Vector3 high)
    {
        var sketch = new MeshSketch { Paint = new Color("4b5236") };
        var way = (high - low).Normalized();
        sketch.Tube([low - way * 0.06f, low, low + way * 0.02f, high], [0.065f, 0.065f, 0.045f, 0.045f], 10);
        sketch.Paint = new Color("6d6a3f");
        sketch.Tube([high, high + way * 0.06f, high + way * 0.17f, high + way * 0.27f], [0.03f, 0.062f, 0.058f, 0.012f], 10);
        return sketch.Build(WorldMaterials.Surface(0.2f, 0.4f));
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