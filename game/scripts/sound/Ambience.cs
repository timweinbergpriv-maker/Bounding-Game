using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// Wind, rain and the animals: birds by day, crickets from dusk on. They fall silent when shots are fired
/// and return only slowly. In rain, snow and storms there are none.
/// </summary>
public partial class Ambience(IGameSession session) : Node
{
    private const float WindVolume = -8;
    private const float BirdVolume = -10;
    private const float CricketVolume = -9;
    private const float RainVolume = -5;
    private const float StormVolume = -1;
    private const float StormPitch = 0.72f;
    private const float SilentSeconds = 25;
    private const float ReturnSeconds = 30;

    private readonly AudioStreamPlayer _wind = Loop("res://audio/wind.ogg", WindVolume);
    private readonly AudioStreamPlayer _rain = Loop("res://audio/rain.ogg", RainVolume);
    private readonly AudioStreamPlayer _storm = Loop("res://audio/wind.ogg", StormVolume);
    private AudioStreamPlayer _animals = null!;
    private float _animalVolume;
    private float _secondsSinceShot = SilentSeconds + ReturnSeconds;
    private float _song = 1;

    public override void _Ready()
    {
        AddChild(_wind);
        (var path, _animalVolume) = session.Map.Conditions.Daylight == Daylight.Day ? ("res://audio/birds.ogg", BirdVolume) : ("res://audio/crickets.ogg", CricketVolume);
        _animals = Loop(path, _animalVolume);
        _storm.PitchScale = StormPitch;
        AddChild(_animals);
        AddChild(_rain);
        AddChild(_storm);
        session.Ticked += Listen;
    }

    public override void _ExitTree() => session.Ticked -= Listen;

    public override void _Process(double delta)
    {
        _secondsSinceShot += (float)delta;
        var wanted = Mathf.Clamp((_secondsSinceShot - SilentSeconds) / ReturnSeconds, 0, 1);
        _song = Mathf.MoveToward(_song, wanted, (float)delta / 1.5f);
        var weather = session.Map.Weather;
        var (rain, snow, storm) = (weather.Of(Weather.Rain), weather.Of(Weather.Snow), weather.Of(Weather.Sandstorm));
        Set(_animals, _animalVolume, _song * Mathf.Max(0, 1 - 2 * (rain + snow + storm)));
        Set(_rain, RainVolume, rain);
        Set(_storm, StormVolume, storm);
    }

    /// <summary>What is not to be heard at all rests, so that it costs nothing.</summary>
    private static void Set(AudioStreamPlayer player, float volume, float share)
    {
        player.StreamPaused = share < 0.001f;
        player.VolumeDb = volume + Mathf.LinearToDb(Mathf.Max(share, 0.001f));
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
