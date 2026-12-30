using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// The short film before the title screen, with its own sound. Any key leads on. It begins in the dark, which also hides that
/// the scene is still being built.
/// </summary>
public partial class IntroScreen : Node
{
    public static readonly Color Dark = MenuStyle.Night;

    private const float FadeIn = 1.4f;
    private const float FadeOut = 0.3f;
    private const float HintAfter = 1.5f;
    private const float HintUntil = 7;

    private const string Sound = "res://audio/intro.ogg";

    /// <summary>So quiet that nobody hears it.</summary>
    private const float Silent = -60;

    private readonly ColorRect _cover = new() { Color = Dark, MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly IntroBars _bars = new();
    private readonly Label _hint = MenuStyle.Text("Beliebige Taste: überspringen", 16, new Color(Colors.White, 0.5f));
    private readonly AudioStreamPlayer _sound = new() { Bus = "Battle" };
    private readonly Queue<Action> _build = [];
    private Task<Simulation>? _battle;
    private IntroFilm? _film;
    private IntroTitle? _title;
    private float _time;
    private bool _isLeaving;

    public override void _Ready()
    {
        GameSettings.Load(GetWindow());
        RunLog.Start(GetTree());
        SoundGuard.Start(GetTree());
        if (GameSettings.ShowIntro.Pick(false, true))
        {
            GoOn();
            return;
        }
        RenderingServer.SetDefaultClearColor(Dark);
        Input.MouseMode = Input.MouseModeEnum.Hidden;
        var layer = new CanvasLayer();
        AddChild(layer);
        layer.AddChild(_cover);
        _cover.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(_bars);
        AddChild(_sound);
        _sound.Stream = GD.Load<AudioStream>(Sound);
        layer.AddChild(_hint);
        _hint.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomRight, margin: 30);
        _hint.GrowHorizontal = Control.GrowDirection.Begin;
        _hint.Modulate = Colors.Transparent;
        _battle = Task.Run(OpeningBattle.Create);
    }

    public override void _ExitTree()
    {
        Input.MouseMode = Input.MouseModeEnum.Visible;
        // A task may not outlive the scene that waits for it.
        _battle?.Wait();
    }

    public override void _Process(double delta)
    {
        if (_battle is null || _isLeaving) return;
        var seconds = (float)delta;
        _time += seconds;
        _hint.Modulate = new Color(Colors.White, Mathf.Clamp(Mathf.Min(_time - HintAfter, HintUntil - _time), 0, 1));
        if (_film is null)
        {
            if (_battle.IsCompleted) Build(_battle.Result);
        }
        else if (_build.TryDequeue(out var part)) part();
        else if (!_film.IsRunning)
        {
            _film.Start();
            _sound.Play();
        }
        else Play(_film, seconds);
    }

    public override void _Input(InputEvent input)
    {
        if (_battle is null || input is not (InputEventKey { Pressed: true, Echo: false } or InputEventMouseButton { Pressed: true } or InputEventJoypadButton { Pressed: true })) return;
        // Whoever switches to another program or takes a picture does not want to skip anything.
        if (input is InputEventKey { Keycode: Key.Alt or Key.Meta or Key.Print or Key.Ctrl or Key.Shift } or InputEventKey { AltPressed: true } or InputEventKey { MetaPressed: true }) return;
        GetViewport().SetInputAsHandled();
        Leave();
    }

    private void Build(Simulation land)
    {
        _film = new IntroFilm(land);
        AddChild(_film);
        // One after the other, so that a key is heard in between.
        foreach (var part in _film.Parts()) _build.Enqueue(part);
    }

    private void Play(IntroFilm film, float seconds)
    {
        // The picture follows the sound, which goes on when the computer cannot keep up.
        if (_sound.Playing)
        {
            var heard = (float)(_sound.GetPlaybackPosition() + AudioServer.GetTimeSinceLastMix());
            seconds *= Mathf.Clamp(1 + (heard - film.Time - seconds) * 0.8f, 0.85f, 1.3f);
        }
        if (_title is null)
        {
            film.Play(seconds);
            _cover.Color = new Color(Dark, 1 - Mathf.SmoothStep(0, FadeIn, film.Time));
            if (film.Time < IntroFilm.TitleAt) return;
            _hint.Hide();
            _title = new IntroTitle(film);
            _cover.AddSibling(_title);
            _title.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            return;
        }
        // Below the dashes the men march on until it is dark.
        _cover.Color = new Color(Dark, _title.Darkness);
        if (_title.Darkness < 1) film.Play(seconds);
        else
        {
            film.Hide();
            // On the dark nobody sees them any more, on the paper they would be in the way.
            _bars.Hide();
        }
        if (_title.IsOver) GoOn();
    }

    /// <summary>Fades out picture and sound at once, whatever is on.</summary>
    private void Leave()
    {
        if (_isLeaving) return;
        _isLeaving = true;
        _hint.Hide();
        var fade = CreateTween().SetParallel();
        fade.TweenProperty(_cover, "color", IntroTitle.MenuPaper, FadeOut);
        fade.TweenProperty(_bars, "modulate:a", 0, FadeOut);
        if (_title is not null) fade.TweenProperty(_title, "modulate:a", 0, FadeOut);
        fade.TweenProperty(_sound, "volume_db", Silent, FadeOut).SetEase(Tween.EaseType.In).SetTrans(Tween.TransitionType.Quad);
        fade.Chain().TweenCallback(Callable.From(GoOn));
    }

    private void GoOn()
    {
        _isLeaving = true;
        RenderingServer.SetDefaultClearColor(IntroTitle.MenuPaper);
        Callable.From(() => GetTree().ChangeSceneToFile(TitleScreen.Scene)).CallDeferred();
    }
}
