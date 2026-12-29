using System.Collections.Generic;
using Godot;

namespace Bounding.Game;

/// <summary>Speaks the lines of a page of the campaign one after the other. Lines without a recording are only read.</summary>
public partial class Conversation(IEnumerable<(string Speaker, string Text)> lines) : Node
{
    private const double BeforeFirst = 0.7;
    private const double BetweenLines = 0.55;
    private const double BetweenSentences = 0.2;

    private readonly AudioStreamPlayer _voice = new() { Bus = "Guide" };
    private readonly Queue<(AudioStream Recording, double Pause)> _waiting = [];
    private double _wait = BeforeFirst;

    public override void _Ready()
    {
        AddChild(_voice);
        foreach (var (speaker, text) in lines)
        {
            var recordings = MissionVoices.FaceToFace(speaker, text);
            for (var i = 0; i < recordings.Count; i++) _waiting.Enqueue((recordings[i], i == recordings.Count - 1 ? BetweenLines : BetweenSentences));
        }
    }

    public override void _Process(double delta)
    {
        _wait -= delta;
        if (_wait > 0 || !_waiting.TryDequeue(out var next)) return;
        _voice.Stream = next.Recording;
        _voice.Play();
        _wait = next.Recording.GetLength() + next.Pause;
    }
}
