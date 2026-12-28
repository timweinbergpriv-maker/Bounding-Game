using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>The buzz of the rotors. The strike drone is smaller and faster and screams higher, the more so in its dive.</summary>
public partial class DroneSound(DroneKind kind) : Node3D
{
    private const float Reach = 7;
    private const float Range = 160;
    private const float FadeSeconds = 0.4f;

    private AudioStreamPlayer3D _rotors = null!;
    private float _speed;

    /// <summary>From 0 when it hovers to 1 at full speed.</summary>
    public float Speed { get; set; }
    public bool IsRunning { get; set; } = true;

    public override void _Ready()
    {
        var stream = GD.Load<AudioStreamOggVorbis>(kind == DroneKind.Strike ? "res://audio/drone_strike.ogg" : "res://audio/drone_scout.ogg");
        stream.Loop = true;
        _rotors = new AudioStreamPlayer3D
        {
            Stream = stream,
            Bus = "Men",
            UnitSize = Reach,
            MaxDistance = Range,
            VolumeDb = kind == DroneKind.Strike ? 2 : -3,
            // Far away only the deep part is left.
            AttenuationFilterCutoffHz = 5000,
            AttenuationFilterDb = -18,
        };
        AddChild(_rotors);
        Tune(1);
        _rotors.Play((float)GD.RandRange(0, stream.GetLength()));
    }

    public override void _Process(double delta) => Tune(Mathf.Min(1, 3 * (float)delta));

    /// <summary>It is gone from the picture, but a sound must not break off.</summary>
    public void FadeOut(Node parent)
    {
        Reparent(parent);
        SetProcess(false);
        var fade = CreateTween();
        fade.TweenProperty(_rotors, "volume_db", -60, FadeSeconds);
        fade.TweenCallback(Callable.From(QueueFree));
    }

    private void Tune(float share)
    {
        _speed = Mathf.Lerp(_speed, IsRunning ? Mathf.Clamp(Speed, 0, 1.4f) : -1.2f, share);
        _rotors.PitchScale = Mathf.Max(0.2f, 0.95f + 0.3f * _speed);
    }
}
