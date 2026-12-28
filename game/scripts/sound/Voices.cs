using Godot;

namespace Bounding.Game;

/// <summary>
/// A fixed number of players for one group of sounds, so that a big fight cannot use up all
/// voices. When all are busy, the one that started first gives way.
/// </summary>
/// <param name="direction">How clearly the direction is heard: 1 is normal, 0 comes from everywhere.</param>
public partial class Voices(int count, string bus, float direction = 1) : Node3D
{
    private readonly AudioStreamPlayer3D[] _players = new AudioStreamPlayer3D[count];
    private int _next;

    public override void _Ready()
    {
        for (var i = 0; i < count; i++)
        {
            _players[i] = new AudioStreamPlayer3D
            {
                Bus = bus,
                PanningStrength = direction,
                // Air swallows the high notes on the way.
                AttenuationFilterCutoffHz = 6000,
                AttenuationFilterDb = -18,
            };
            AddChild(_players[i]);
        }
    }

    public void Play(Sound sound, Vector3 place, float volume, float pitch = 1)
    {
        var player = _players[_next];
        _next = (_next + 1) % count;
        player.Position = place;
        player.Stream = sound.Stream;
        player.UnitSize = sound.Reach;
        player.MaxDistance = sound.Range;
        player.VolumeDb = sound.Volume + volume;
        player.PitchScale = pitch;
        player.Play();
    }
}
