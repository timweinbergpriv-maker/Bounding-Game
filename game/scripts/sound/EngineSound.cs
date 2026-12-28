using Godot;

namespace Bounding.Game;

/// <summary>The diesel of a lorry and its tyres on the road. It idles when the lorry stands and works harder the faster it goes.</summary>
public partial class EngineSound : Node3D
{
    private const float FullSpeed = 8;
    private const float Reach = 9;
    private const float Range = 170;
    private const float SecondsToSpeed = 1.2f;
    private const float FadeSeconds = 1.5f;

    private readonly AudioStreamPlayer3D _engine = Loop("res://audio/truck_engine.ogg");
    private readonly AudioStreamPlayer3D _tyres = Loop("res://audio/truck_tyres.ogg");
    private float _effort;

    /// <summary>In metres a second.</summary>
    public float Speed { get; set; }

    public override void _Ready()
    {
        AddChild(_engine);
        AddChild(_tyres);
        _effort = Speed / FullSpeed;
        // Two lorries must not run in step.
        _engine.Play((float)GD.RandRange(0, _engine.Stream.GetLength()));
        _tyres.Play((float)GD.RandRange(0, _tyres.Stream.GetLength()));
        Tune();
    }

    public override void _Process(double delta)
    {
        _effort = Mathf.MoveToward(_effort, Mathf.Clamp(Speed / FullSpeed, 0, 1), (float)delta / SecondsToSpeed);
        Tune();
    }

    /// <summary>The lorry is gone from the picture, but a sound must not break off.</summary>
    public void FadeOut(Node parent)
    {
        Reparent(parent);
        SetProcess(false);
        var fade = CreateTween().SetParallel();
        fade.TweenProperty(_engine, "volume_db", -60, FadeSeconds);
        fade.TweenProperty(_tyres, "volume_db", -60, FadeSeconds);
        fade.Chain().TweenCallback(Callable.From(QueueFree));
    }

    private void Tune()
    {
        _engine.PitchScale = Mathf.Lerp(0.95f, 1.6f, _effort);
        _engine.VolumeDb = Mathf.Lerp(-6, 0, _effort);
        _tyres.PitchScale = Mathf.Lerp(0.6f, 0.95f, _effort);
        _tyres.VolumeDb = Mathf.LinearToDb(Mathf.Max(_effort, 0.001f)) - 4;
    }

    private static AudioStreamPlayer3D Loop(string path)
    {
        var stream = GD.Load<AudioStreamOggVorbis>(path);
        stream.Loop = true;
        return new AudioStreamPlayer3D
        {
            Stream = stream,
            Bus = "Men",
            UnitSize = Reach,
            MaxDistance = Range,
            AttenuationFilterCutoffHz = 6000,
            AttenuationFilterDb = -18,
        };
    }
}
