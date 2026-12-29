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

    static Moves()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("moves.json") ?? throw new InvalidOperationException("The movements are missing.");
        var moves = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(stream)!;
        FallBack = new Moves(moves["FallBack"], staysOnSpot: false);
        FallForward = new Moves(moves["FallForward"], staysOnSpot: false);
        Charge = new Moves(moves["Charge"], staysOnSpot: true);
    }

    private Moves(JsonElement move, bool staysOnSpot)
    {
        Seconds = move.GetProperty("seconds").GetSingle();
        _frames = [.. move.GetProperty("frames").EnumerateArray().Select(PoseOf)];
        // A run has moved on by a whole cycle at its end. Without that way it can be laid on any.
        var way = staysOnSpot ? _frames[^1].HipsAt.Z - _frames[0].HipsAt.Z : 0;
        for (var i = 0; i < _frames.Length; i++)
        {
            var back = new Vector3(0, 0, -way * i / (_frames.Length - 1));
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
