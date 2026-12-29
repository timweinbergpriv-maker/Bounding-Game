using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// Wind, rain and the animals: birds by day, crickets from dusk on. They fall silent when shots are fired
/// and return only slowly. In rain and snow there are none.
/// </summary>
public partial class Ambience(IGameSession session) : Node
{
    private const float WindVolume = -8;
    private const float BirdVolume = -10;
    private const float CricketVolume = -9;
    private const float RainVolume = -5;
    private const float SilentSeconds = 25;
    private const float ReturnSeconds = 30;

    private readonly AudioStreamPlayer _wind = Loop("res://audio/wind.ogg", WindVolume);
    private AudioStreamPlayer? _animals;
    private float _animalVolume;
    private float _secondsSinceShot = SilentSeconds + ReturnSeconds;
    private float _song = 1;

    public override void _Ready()
    {
        AddChild(_wind);
        var (daylight, weather) = (session.Map.Conditions.Daylight, session.Map.Conditions.Weather);
        if (weather == Weather.Rain) AddChild(Loop("res://audio/rain.ogg", RainVolume));
        if (weather is not (Weather.Rain or Weather.Snow))
        {
            (var path, _animalVolume) = daylight == Daylight.Day ? ("res://audio/birds.ogg", BirdVolume) : ("res://audio/crickets.ogg", CricketVolume);
            _animals = Loop(path, _animalVolume);
            AddChild(_animals);
        }
        session.Ticked += Listen;
    }

    public override void _ExitTree() => session.Ticked -= Listen;

    public override void _Process(double delta)
    {
        _secondsSinceShot += (float)delta;
        var wanted = Mathf.Clamp((_secondsSinceShot - SilentSeconds) / ReturnSeconds, 0, 1);
        _song = Mathf.MoveToward(_song, wanted, (float)delta / 1.5f);
        if (_animals is not null) _animals.VolumeDb = _animalVolume + Mathf.LinearToDb(Mathf.Max(_song, 0.001f));
    }

    private void Listen(Snapshot snapshot)
    {
        foreach (var simEvent in snapshot.Events)
            if (simEvent is ShotEvent or BlastEvent) _secondsSinceShot = 0;
    }

    private static AudioStreamPlayer Loop(string path, float volume)
    {
        var stream = GD.Load<AudioStreamOggVorbis>(path);
        stream.Loop = true;
        return new AudioStreamPlayer { Stream = stream, VolumeDb = volume, Bus = "Ambience", Autoplay = true };
    }
}
