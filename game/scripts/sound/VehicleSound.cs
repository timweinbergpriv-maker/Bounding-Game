using System.Linq;
using Godot;

namespace Bounding.Game;

/// <summary>
/// An armoured vehicle: its engine, which idles or works, its wheels or tracks on the ground and
/// the drive of its turret. Once it is a wreck only the fire is heard.
/// </summary>
public partial class VehicleSound(VehicleKind kind) : Node3D
{
    private const float Silence = -60;
    private const float FadeSeconds = 1.5f;

    /// <summary>An engine speeds up faster than it comes down again.</summary>
    private const float SecondsToSpeed = 1.1f;
    private const float SecondsToIdle = 2.2f;

    /// <summary>In radians a second. Below the first the gunner only corrects his aim, which is not heard.</summary>
    private const float TurretStarts = 0.06f;
    private const float TurretFull = 0.8f;

    private readonly Kit _kit = kind switch { VehicleKind.Tank => Tank, VehicleKind.FightingVehicle => FightingVehicle, _ => Carrier };
    private AudioStreamPlayer3D[] _all = [];
    private AudioStreamPlayer3D _idle = null!, _drive = null!, _ground = null!, _turret = null!, _fire = null!;
    private float _effort, _pace, _traverse, _burning, _running = 1;
    private bool _isWreck;

    /// <summary>How a kind of vehicle sounds. Full speed is in metres a second, the volume in decibels counts while it drives, the pitches are those at rest and at full speed.</summary>
    private sealed record Kit(string Idle, string Drive, string Ground, float FullSpeed, float Reach, float Volume, (float From, float To) IdlePitch, (float From, float To) DrivePitch, (float From, float To) GroundPitch);

    private static readonly Kit Carrier = new("carrier_idle", "carrier_drive", "carrier_wheels", 11, 11, 0, (0.95f, 1.35f), (0.8f, 1.25f), (0.65f, 1.05f));
    private static readonly Kit Tank = new("tank_idle", "tank_drive", "tank_tracks", 12, 17, -3, (0.95f, 1.25f), (0.85f, 1.2f), (0.6f, 1.15f));

    /// <summary>The sounds of the tank, but its engine is smaller and turns faster.</summary>
    private static readonly Kit FightingVehicle = new("tank_idle", "tank_drive", "tank_tracks", 12, 14, -5, (1.15f, 1.5f), (1.05f, 1.45f), (0.75f, 1.35f));

    /// <summary>In metres a second.</summary>
    public float Speed { get; set; }

    /// <summary>How fast the turret turns on the hull, in radians a second.</summary>
    public float TurretSpeed { get; set; }

    public override void _Ready()
    {
        _all =
        [
            _idle = Loop(_kit.Idle, _kit.Reach), _drive = Loop(_kit.Drive, _kit.Reach), _ground = Loop(_kit.Ground, _kit.Reach),
            _turret = Loop("turret", 6), _fire = Loop("vehicle_fire", 11),
        ];
        _effort = _pace = Mathf.Clamp(Speed / _kit.FullSpeed, 0, 1);
        foreach (var player in _all)
        {
            AddChild(player);
            // Two vehicles must not run in step.
            player.Play((float)GD.RandRange(0, player.Stream.GetLength()));
        }
        Tune();
    }

    public override void _Process(double delta)
    {
        var seconds = (float)delta;
        var pace = Mathf.Clamp(Speed / _kit.FullSpeed, 0, 1);
        // Getting that weight to move takes more than keeping it moving.
        var effort = _isWreck || pace < 0.02f ? 0 : Mathf.Clamp(0.3f + 0.7f * pace + 1.5f * Mathf.Max(0, pace - _pace), 0, 1);
        _effort = Mathf.MoveToward(_effort, effort, seconds / (effort > _effort ? SecondsToSpeed : SecondsToIdle));
        _pace = Mathf.MoveToward(_pace, pace, seconds / SecondsToSpeed);
        var traverse = _isWreck ? 0 : Mathf.Clamp(Mathf.InverseLerp(TurretStarts, TurretFull, TurretSpeed), 0, 1);
        _traverse = Mathf.MoveToward(_traverse, traverse, seconds / 0.15f);
        _burning = Mathf.Max(0, _burning - seconds);
        if (_isWreck) _running = Mathf.MoveToward(_running, 0, seconds / 0.6f);
        Tune();
    }

    /// <summary>The engine dies, and it burns for so many seconds.</summary>
    public void BurnOut(float seconds) => (_isWreck, _burning) = (true, seconds);

    /// <summary>The vehicle is gone from the picture, but a sound must not break off.</summary>
    public void FadeOut(Node parent)
    {
        Reparent(parent);
        SetProcess(false);
        var fade = CreateTween().SetParallel();
        foreach (var player in _all.Where(player => !player.StreamPaused)) fade.TweenProperty(player, "volume_db", Silence, FadeSeconds);
        fade.Chain().TweenCallback(Callable.From(QueueFree));
    }

    private void Tune()
    {
        Set(_idle, _running * Mathf.Sqrt(1 - _effort), -5, _kit.IdlePitch, _effort);
        Set(_drive, _running * Mathf.Sqrt(_effort), _kit.Volume - 2, _kit.DrivePitch, _pace);
        Set(_ground, _running * Mathf.Sqrt(_pace), _kit.Volume - 1, _kit.GroundPitch, _pace);
        Set(_turret, _traverse, -3, (0.7f, 1.1f), _traverse);
        // It flares up at once and dies down over the last ten seconds.
        Set(_fire, Mathf.Min(1, _burning / 10), 0, (1, 1), 0);
    }

    private static void Set(AudioStreamPlayer3D player, float share, float volume, (float From, float To) pitch, float raise)
    {
        player.StreamPaused = share < 0.001f;
        // Never endlessly quiet: a fade cannot start from there, and one that has only just begun to play does not count as paused.
        player.VolumeDb = Mathf.LinearToDb(Mathf.Max(share, 0.001f)) + volume;
        if (share < 0.001f) return;
        player.PitchScale = Mathf.Lerp(pitch.From, pitch.To, raise);
    }

    private static AudioStreamPlayer3D Loop(string name, float reach)
    {
        var stream = GD.Load<AudioStreamOggVorbis>($"res://audio/{name}.ogg");
        stream.Loop = true;
        return new AudioStreamPlayer3D
        {
            Stream = stream,
            Bus = "Men",
            UnitSize = reach,
            MaxDistance = reach * 18,
            AttenuationFilterCutoffHz = 6000,
            AttenuationFilterDb = -18,
        };
    }
}
