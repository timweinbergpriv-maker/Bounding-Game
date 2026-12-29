using System.Collections.Generic;
using Godot;

namespace Bounding.Game;

/// <summary>The radio traffic of the film, heard and written out in small letters.</summary>
public partial class IntroRadio : Control
{
    private const float VoiceVolume = 4;
    private const float KeyToVoice = 0.25f;
    private const float TextStays = 1.1f;

    /// <summary>The words of a call follow each other closely, the message itself after a breath.</summary>
    private const float BetweenWords = 0.02f;
    private const float BeforeMessage = 0.12f;

    private static readonly Color Amber = new("e8a92f");

    private readonly AudioStreamPlayer _voice = new() { Bus = "Radio", VolumeDb = VoiceVolume };
    private readonly AudioStreamPlayer _key = new() { Bus = "Radio" };
    private readonly AudioStreamPlayer _hiss = new() { Bus = "Radio" };
    private readonly Label _caller = MenuStyle.Text("", 20, Amber);
    private readonly Label _message = MenuStyle.Text("", 20, new Color("edefe9"));
    private readonly HBoxContainer _line = new() { MouseFilter = MouseFilterEnum.Ignore, Modulate = Colors.Transparent };
    private readonly Queue<(AudioStream Words, float Pause)> _words = [];
    private float _wait;
    private float _textLeft;
    private bool _isOnAir;

    public bool IsBusy => _isOnAir;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        foreach (var player in new[] { _voice, _key, _hiss }) AddChild(player);
        _hiss.Stream = RadioVoices.Hiss;
        _caller.LabelSettings.Font = MenuStyle.Bold;
        _line.AddThemeConstantOverride("separation", 14);
        _line.AddChild(_caller);
        _line.AddChild(_message);
        AddChild(_line);
    }

    /// <summary>Squads and speakers go by their number. Without a receiver the message is for everybody.</summary>
    public void Say(int from, int? to, string sentence, Mood mood)
    {
        _words.Clear();
        if (to is { } receiver)
        {
            Add(Bounding.Sim.CallSigns.Names[receiver], BetweenWords);
            Add(RadioVoices.From, BetweenWords);
        }
        Add(Bounding.Sim.CallSigns.Names[from], BeforeMessage);
        Add(sentence, 0);
        (_caller.Text, _message.Text) = (Bounding.Sim.CallSigns.Names[from], sentence);
        _textLeft = float.PositiveInfinity;
        _isOnAir = true;
        _wait = KeyToVoice;
        _key.Stream = RadioVoices.KeyDown;
        _key.Play();
        _hiss.Play();

        void Add(string words, float pause)
        {
            if (RadioVoices.Of(words, from, mood) is { } recording) _words.Enqueue((recording, pause));
        }
    }

    public void Stop()
    {
        _words.Clear();
        _voice.Stop();
        _hiss.Stop();
        (_isOnAir, _textLeft) = (false, 0);
    }

    public override void _Process(double delta)
    {
        var seconds = (float)delta;
        _textLeft -= seconds;
        _line.Modulate = new Color(Colors.White, Mathf.MoveToward(_line.Modulate.A, _textLeft > 0 ? 1 : 0, seconds * 5));
        // Between the bars, near the lower one.
        var size = _line.GetCombinedMinimumSize();
        _line.Position = new Vector2((Size.X - size.X) / 2, Size.Y - IntroBars.HeightIn(Size) - size.Y - Size.Y * 0.05f);
        if (!_isOnAir) return;
        _wait -= seconds;
        if (_wait > 0) return;
        if (_words.TryDequeue(out var next))
        {
            _voice.Stream = next.Words;
            _voice.Play();
            _wait = (float)next.Words.GetLength() + next.Pause;
            return;
        }
        _hiss.Stop();
        _key.Stream = RadioVoices.KeyUp;
        _key.Play();
        (_isOnAir, _textLeft) = (false, TextStays);
    }
}
