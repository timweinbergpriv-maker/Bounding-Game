using System;
using System.Collections.Generic;
using Bounding.Sim;
using Godot;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

/// <summary>
/// An actor of the intro. He goes from mark to mark by the clock of his picture, fires when he is told to and is shown
/// like any soldier of the game.
/// </summary>
public partial class IntroMan : Node3D
{
    private const float Upright = 1.67f, OnKnee = 1.07f, Flat = 0.4f;

    /// <summary>He has been at it for so long when the picture begins.</summary>
    private const float RunUp = 2;
    private const float RunUpStep = 1 / 30f;

    /// <summary>Whoever is faster than this runs.</summary>
    private const float FastestWalk = 2.6f;
    private const float SlowestWalk = 0.2f;

    private const float Bow = 0.45f;

    /// <summary>From close by his shots are to be seen going through him.</summary>
    private const float Recoil = 1.4f;

    /// <summary>In the sun a flash hardly lights the wall in front of him.</summary>
    private const float FlashGlow = 0.16f;

    /// <summary>
    /// Where he is at a second of the picture and how he stays there until he leaves for the next mark. Turn is in degrees
    /// clockwise from north. While he moves he looks where he goes. Height is for a man who is neither upright nor on his knee.
    /// </summary>
    public sealed record Mark(float At, float X, float Z, float Turn = 0, Stance Stance = Stance.Standing, float? Height = null);

    private readonly GameMap _map;
    private readonly Mark[] _marks;
    private readonly SoldierView _view;
    private readonly WeaponType _weapon;
    private readonly LivingBody _living;
    private float _time = -RunUp;
    private float _step;

    public IntroMan(GameMap map, int number, Material uniform, Mark[] marks, WeaponType weapon = WeaponType.Rifle)
    {
        (_map, _marks, _weapon, Number) = (map, marks, weapon, number);
        _view = new SoldierView(number, SquadType.Rifle, weapon, GearType.None, uniform, uniform, uniform)
        {
            ShowsSigns = false,
            IsClose = true,
            Ground = at => _map.ToWorld(new SimVector(at.X, at.Z)).Y,
        };
        AddChild(_view);
        _living = new LivingBody(number);
        Visible = false;
    }

    public int Number { get; }

    /// <summary>The seconds at which he fires, and at what.</summary>
    public float[] Shots { get; init; } = [];
    public Vector3 Target { get; init; }

    /// <summary>What he does with his hands and his head, by the second of the picture.</summary>
    public Func<float, BodyPose, BodyPose>? Acting { get; init; }

    /// <summary>How hard he has been working, from 0 for rested to 1 for out of breath.</summary>
    public float Effort { get; init; } = 0.35f;

    /// <summary>He slides, so his feet do not stay where they are.</summary>
    public bool Slides { get; init; }

    /// <summary>
    /// How far he has come from his first mark by a second of the picture, when his movement decides that. The way leads through all
    /// marks. From the time of the last one on he is in its stance, even while he still slides.
    /// </summary>
    public Func<float, float>? Way { get; init; }

    public Vector3 Place => _view.Position;

    /// <summary>He gets into his stride before anybody sees him.</summary>
    public void Rehearse()
    {
        _living.Effort = Effort;
        _view.Acting = pose => _living.Live(Acting is { } acting ? acting(_time, pose) : pose, _view.GlobalTransform, _step, holdsFeet: !Slides);
        while (_time < 0) Play(RunUpStep, null);
        _time = 0;
    }

    public void Play(float seconds, FireEffects? effects)
    {
        var before = _time;
        _time += seconds;
        _step = seconds;
        foreach (var shot in Shots)
        {
            if (shot <= before || shot > _time) continue;
            // Nobody holds quite still.
            var target = Target + new Vector3(Mathf.Sin(shot * 91), Mathf.Sin(shot * 57), Mathf.Sin(shot * 73)) * 0.7f;
            _view.Fired(target);
            _living.Shoot(Recoil);
            effects?.ShowShot(_view.Muzzle, target, glow: FlashGlow);
        }
        var (place, facing, state) = Now();
        _view.Show(_map.ToWorld(place), facing, state, 0, seconds, 0);
    }

    private (SimVector Place, float Facing, SoldierState State) Now()
    {
        if (Way is not null) return OnHisWay(Way);
        var number = Math.Max(0, Array.FindLastIndex(_marks, mark => mark.At <= _time));
        var mark = _marks[number];
        var place = new SimVector(mark.X, mark.Z);
        var facing = Mathf.DegToRad(mark.Turn - 90);
        var activity = Activity.Idle;
        if (number + 1 < _marks.Length && (_marks[number + 1].X, _marks[number + 1].Z) != (mark.X, mark.Z))
        {
            var next = _marks[number + 1];
            var way = new SimVector(next.X, next.Z) - place;
            activity = way.Length() / (next.At - mark.At) > FastestWalk ? Activity.Running : Activity.Walking;
            facing = MathF.Atan2(way.Y, way.X);
            place += way * (_time - mark.At) / (next.At - mark.At);
        }
        return (place, facing, State(place, facing, activity, mark));
    }

    private (SimVector Place, float Facing, SoldierState State) OnHisWay(Func<float, float> way)
    {
        var gone = way(_time);
        var last = _marks[^1];
        var speed = (gone - way(_time - RunUpStep)) / RunUpStep;
        // He does not turn on the spot at a mark but in a bow around it.
        var place = (On(gone - Bow) + On(gone) + On(gone + Bow)) / 3;
        var ahead = On(gone + Bow) - On(gone - Bow);
        var facing = MathF.Atan2(ahead.Y, ahead.X);
        var activity = _time >= last.At ? Activity.Idle : speed > FastestWalk ? Activity.Running : speed > SlowestWalk ? Activity.Walking : Activity.Idle;
        return (place, facing, State(place, facing, activity, gone > 0 ? last : _marks[0]));
    }

    /// <summary>The place on the line through all marks after so many metres. Before the first and behind the last it goes straight on.</summary>
    private SimVector On(float metres)
    {
        for (var i = 1; ; i++)
        {
            SimVector from = new(_marks[i - 1].X, _marks[i - 1].Z), way = new SimVector(_marks[i].X, _marks[i].Z) - from;
            if (metres <= way.Length() || i == _marks.Length - 1) return from + SimVector.Normalize(way) * metres;
            metres -= way.Length();
        }
    }

    private SoldierState State(SimVector place, float facing, Activity activity, Mark mark)
    {
        var stance = activity == Activity.Idle ? mark.Stance : Stance.Standing;
        var height = stance switch { Stance.Standing => Upright, Stance.Kneeling => mark.Height ?? OnKnee, _ => Flat };
        return new SoldierState(Number, 0, 0, _weapon, place, facing, stance, height, activity, Wound.None, null);
    }
}
