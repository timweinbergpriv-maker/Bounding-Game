using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using Godot;

namespace Bounding.Game;

/// <summary>
/// Ready-made movements, taken from animations of the soldier model by tools/moves/extract.gd. Where they come from is
/// told in models/QUELLEN.md. Each is a row of poses at even distances in time.
/// </summary>
public sealed class Moves
{
    private readonly BodyPose[] _frames;

    public float Seconds { get; }

    public static Moves FallBack { get; }
    public static Moves FallForward { get; }

    /// <summary>One cycle of two steps at a run, on the spot.</summary>
    public static Moves Charge { get; }

    /// <summary>Torn off his feet by a blast: he turns over in the air and comes down on his back.</summary>
    public static Moves BlownAway { get; }

    /// <summary>Struck without falling, ending as it begins.</summary>
    public static Moves HitLow { get; }
    public static Moves RiseFromBack { get; }
    public static Moves RiseFromFace { get; }
    public static Moves RiseFromKnee { get; }

    /// <summary>One cycle of two steps in a crouch, on the spot: ahead, to the left and backwards.</summary>
    public static Moves Creep { get; }
    public static Moves CreepAside { get; }
    public static Moves BackAway { get; }

    /// <summary>A long walk on the spot with looks to both sides.</summary>
    public static Moves Patrol { get; }

    /// <summary>Out of a run down onto the left side, sliding, and up again into the run.</summary>
    public static Moves SlideLeft { get; }

    /// <summary>Standing, he ducks and turns his head away.</summary>
    public static Moves Duck { get; }

    /// <summary>How far one cycle leads, before it was laid on the spot.</summary>
    public Vector3 Way { get; }

    static Moves()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("moves.json") ?? throw new InvalidOperationException("The movements are missing.");
        var moves = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(stream)!;
        FallBack = new Moves(moves["FallBack"], staysOnSpot: false);
        FallForward = new Moves(moves["FallForward"], staysOnSpot: false);
        Charge = new Moves(moves["Charge"], staysOnSpot: true);
        BlownAway = new Moves(moves["BlownAway"], staysOnSpot: false);
        HitLow = new Moves(moves["HitLow"], staysOnSpot: false);
        RiseFromBack = new Moves(moves["RiseFromBack"], staysOnSpot: false);
        RiseFromFace = new Moves(moves["RiseFromFace"], staysOnSpot: false);
        RiseFromKnee = new Moves(moves["RiseFromKnee"], staysOnSpot: false);
        Creep = new Moves(moves["Creep"], staysOnSpot: true);
        CreepAside = new Moves(moves["CreepAside"], staysOnSpot: true);
        BackAway = new Moves(moves["BackAway"], staysOnSpot: true);
        Patrol = new Moves(moves["Patrol"], staysOnSpot: false);
        SlideLeft = new Moves(moves["SlideLeft"], staysOnSpot: false);
        Duck = new Moves(moves["Duck"], staysOnSpot: false);
    }

    /// <summary>One of the movements that only scenes need, such as the intro. They are read when the first is asked for.</summary>
    public static Moves OfScene(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("scenes.json") ?? throw new InvalidOperationException("The movements for scenes are missing.");
        return new Moves(JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(stream)![name], staysOnSpot: false);
    }

    private Moves(JsonElement move, bool staysOnSpot)
    {
        Seconds = move.GetProperty("seconds").GetSingle();
        _frames = [.. move.GetProperty("frames").EnumerateArray().Select(PoseOf)];
        // A run has moved on by a whole cycle at its end. Without that way it can be laid on any.
        Way = staysOnSpot ? (_frames[^1].HipsAt - _frames[0].HipsAt) with { Y = 0 } : Vector3.Zero;
        for (var i = 0; i < _frames.Length; i++)
        {
            var back = -Way * i / (_frames.Length - 1);
            var frame = _frames[i];
            _frames[i] = frame with { HipsAt = frame.HipsAt + back, LeftFoot = frame.LeftFoot + back, RightFoot = frame.RightFoot + back };
        }
    }

    /// <summary>The pose at a share of the movement, from 0 to 1.</summary>
    public BodyPose At(float share)
    {
        var at = Mathf.Clamp(share, 0, 1) * (_frames.Length - 1);
        var first = Mathf.Min((int)at, _frames.Length - 2);
        return BodyPose.Blend(_frames[first], _frames[first + 1], at - first);
    }

    public BodyPose AtSeconds(float seconds) => At(seconds / Seconds);

    private static BodyPose PoseOf(JsonElement frame)
    {
        var values = frame.EnumerateArray().Select(value => value.EnumerateArray().Select(number => number.GetSingle()).ToArray()).ToArray();
        return BodyPose.Ready with
        {
            HipsAt = Place(0),
            Hips = Turn(1),
            Chest = Turn(2),
            Head = Turn(3),
            LeftFoot = Place(4),
            LeftFootTurn = Turn(5),
            LeftKnee = Place(6),
            RightFoot = Place(7),
            RightFootTurn = Turn(8),
            RightKnee = Place(9),
            LeftHandFree = new HandHold(Place(10), Place(11), Place(12)),
            LeftElbow = Place(13),
            RightHandFree = new HandHold(Place(14), Place(15), Place(16)),
            RightElbow = Place(17),
        };

        Vector3 Place(int at) => new(values[at][0], values[at][1], values[at][2]);
        Quaternion Turn(int at) => new Quaternion(values[at][0], values[at][1], values[at][2], values[at][3]).Normalized();
    }
}
