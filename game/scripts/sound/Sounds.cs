using System;
using System.Linq;
using Godot;

namespace Bounding.Game;

/// <summary>
/// One kind of sound with all its recordings. Reach is the distance in metres at which it is
/// as loud as its volume says; twice as far away it is half as loud.
/// </summary>
public sealed class Sound(string name, float volume, float reach = 10, float pitchSpread = 0.05f, float pitch = 1)
{
    private readonly Lazy<AudioStream> _stream = new(() => LoadAll(name, pitchSpread));

    public AudioStream Stream => _stream.Value;
    public float Volume => volume;
    public float Reach => reach;

    /// <summary>So many times as fast as recorded.</summary>
    public float Pitch => pitch;

    /// <summary>Beyond this distance nobody would notice the sound any more.</summary>
    public float Range => reach * 14;

    /// <summary>The recordings are numbered from 1. One is picked at random, never the same twice in a row.</summary>
    private static AudioStreamRandomizer LoadAll(string name, float pitchSpread)
    {
        var all = new AudioStreamRandomizer
        {
            PlaybackMode = AudioStreamRandomizer.PlaybackModeEnum.RandomNoRepeats,
            RandomPitch = 1 + pitchSpread,
            RandomVolumeOffsetDb = 1.5f,
        };
        for (var number = 1; ResourceLoader.Exists(PathOf(name, number)); number++)
            all.AddStream(-1, GD.Load<AudioStream>(PathOf(name, number)));
        if (all.StreamsCount == 0) GD.PushWarning($"Keine Aufnahme für „{name}“ in res://audio");
        return all;
    }

    private static string PathOf(string name, int number) => $"res://audio/{name}_{number}.wav";
}

/// <summary>
/// The shot of a weapon in layers. Which of them are heard depends on the distance: a shot nearby
/// is not simply a louder version of one far away.
/// </summary>
public sealed record ShotSound(Sound Close, Sound Mid, Sound Far, Sound Tail);

/// <summary>An explosion as it sounds nearby and from a long way off, and what it throws up coming down again.</summary>
public sealed record BlastSound(Sound Close, Sound Far, Sound Debris, float From, float To);

/// <summary>All sounds of the game and how loud they are to each other, in decibels.</summary>
public static class Sounds
{
    public static readonly ShotSound Rifle = new(
        new("rifle_close", 2, reach: 18, pitchSpread: 0.03f),
        new("rifle_mid", -7, reach: 40, pitchSpread: 0.03f),
        new("rifle_far", -6, reach: 100, pitchSpread: 0.04f),
        new("rifle_tail", -7, reach: 45, pitchSpread: 0.04f));

    public static readonly ShotSound MachineGun = new(
        new("mg_close", 3, reach: 20, pitchSpread: 0.015f),
        new("mg_mid", -6, reach: 45, pitchSpread: 0.015f),
        new("mg_far", -5, reach: 115, pitchSpread: 0.02f),
        new("mg_tail", -9, reach: 50, pitchSpread: 0.04f));

    /// <summary>Short and dry.</summary>
    public static readonly BlastSound Grenade = new(
        new("grenade_close", 6, reach: 28, pitchSpread: 0.06f),
        new("grenade_far", 0, reach: 95, pitchSpread: 0.06f),
        new("debris", 2, reach: 9, pitchSpread: 0.12f), From: 45, To: 130);

    /// <summary>Deep and long, heard across the whole map.</summary>
    public static readonly BlastSound Shell = new(
        new("shell_close", 11, reach: 50, pitchSpread: 0.05f),
        new("shell_far", 4, reach: 170, pitchSpread: 0.06f),
        new("debris", 7, reach: 16, pitchSpread: 0.15f), From: 80, To: 260);

    /// <summary>The shot of a tank, sharper than what its shell does where it strikes.</summary>
    public static readonly BlastSound Cannon = new(
        new("cannon_close", 11, reach: 45, pitchSpread: 0.03f),
        new("cannon_far", 5, reach: 160, pitchSpread: 0.05f),
        new("debris", -2, reach: 9, pitchSpread: 0.15f), From: 70, To: 240);

    /// <summary>One shot of an automatic gun: the crack of a small charge, higher and drier than that of the tank.</summary>
    public static readonly BlastSound Autocannon = new(
        new("grenade_close", 1, reach: 34, pitch: 1.45f, pitchSpread: 0.03f),
        new("grenade_far", -3, reach: 110, pitch: 1.3f, pitchSpread: 0.03f),
        new("debris", -12, reach: 6, pitchSpread: 0.15f), From: 55, To: 170);

    public static readonly Sound Collapse = new("collapse", 9, reach: 38, pitchSpread: 0.06f);

    /// <summary>A shell from far away in the last second and a half before it strikes.</summary>
    public static readonly Sound Incoming = new("incoming", 5, reach: 35, pitchSpread: 0.08f);

    public static readonly Sound Casing = new("casing", -8, reach: 4);
    public static readonly Sound Reload = new("reload", -2, reach: 6);
    public static readonly Sound MachineGunReload = new("mg_reload", -2, reach: 7);

    public static readonly Sound Crack = new("crack", 2, reach: 11, pitchSpread: 0.1f);
    public static readonly Sound HitGround = new("hit_ground", 1, reach: 14, pitchSpread: 0.12f);
    public static readonly Sound HitStone = new("hit_stone", 2, reach: 15, pitchSpread: 0.12f);
    public static readonly Sound HitWood = new("hit_wood", 0, reach: 13, pitchSpread: 0.12f);
    public static readonly Sound HitBody = new("hit_body", 0, reach: 8);
    public static readonly Sound Ricochet = new("ricochet", -5, reach: 14, pitchSpread: 0.15f);

    /// <summary>A bullet that armour stops, a hit that goes through it and one that glances off.</summary>
    public static readonly Sound ArmourPing = new("armour_ping", 3, reach: 17, pitchSpread: 0.12f);
    public static readonly Sound ArmourHit = new("armour_hit", 6, reach: 36, pitchSpread: 0.06f);
    public static readonly Sound ArmourBounce = new("armour_bounce", 5, reach: 32, pitchSpread: 0.08f);

    public static readonly Sound Smoke = new("smoke", -2, reach: 14);

    public static readonly Sound StepGrass = new("step_grass", -6, reach: 6, pitchSpread: 0.1f);
    public static readonly Sound StepDirt = new("step_dirt", -7, reach: 6, pitchSpread: 0.1f);
    public static readonly Sound StepRoad = new("step_road", -5, reach: 6, pitchSpread: 0.1f);
    public static readonly Sound Rustle = new("rustle", -8, reach: 5, pitchSpread: 0.1f);
    public static readonly Sound Fall = new("fall", -1, reach: 7);

    public static readonly Sound Dig = new("dig", 5, reach: 7, pitchSpread: 0.08f);
    public static readonly Sound Sandbag = new("sandbag", 2, reach: 7, pitchSpread: 0.08f);

    /// <summary>Wire, tank traps, nets and mines: a blow on a post, the coil pulled apart, hands in the earth, a fuse screwed in.</summary>
    public static readonly Sound Hammer = new("hammer", -8, reach: 13, pitchSpread: 0.07f);
    public static readonly Sound Wire = new("wire", 2, reach: 7, pitchSpread: 0.06f);
    public static readonly Sound Scoop = new("scoop", 3, reach: 6, pitchSpread: 0.1f);
    public static readonly Sound Fuse = new("fuse", 3, reach: 4, pitchSpread: 0.05f);

    /// <summary>
    /// Loads all that a battle may need. Without it the first shell would hold up the picture until its recordings are
    /// there. It may run beside the game.
    /// </summary>
    public static void LoadForBattle()
    {
        Sound[] all =
        [
            .. new[] { Rifle, MachineGun }.SelectMany(shot => new[] { shot.Close, shot.Mid, shot.Far, shot.Tail }),
            .. new[] { Shell, Grenade, Cannon, Autocannon }.SelectMany(blast => new[] { blast.Close, blast.Far, blast.Debris }),
            Incoming, Collapse, Casing, Reload, MachineGunReload, Crack, HitGround, HitStone, HitWood, HitBody, Ricochet,
            ArmourPing, ArmourHit, ArmourBounce, Smoke, StepGrass, StepDirt, StepRoad, Rustle, Fall, Dig, Sandbag,
            Hammer, Wire, Scoop, Fuse,
        ];
        foreach (var sound in all) _ = sound.Stream;
        Shouts.LoadAll();
    }

    public static readonly Sound MenuMove = new("menu_move", 0, pitchSpread: 0.03f);
    public static readonly Sound MenuPress = new("menu_press", 0, pitchSpread: 0.02f);
}
