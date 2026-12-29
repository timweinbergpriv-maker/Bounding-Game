using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// The short film before the title: a call over the radio in the dark, the engagement it asks for, and the name of
/// the game. Any key leads on to the title screen. The dark beginning also hides that the scene is still being built.
/// </summary>
public partial class IntroScreen : Node
{
    public static readonly Color Dark = MenuStyle.Night;

    private const float FadeIn = 1.4f;
    private const float FadeOut = 0.3f;
    private const float HintAfter = 1.5f;

    /// <summary>The last word has died away before the name appears.</summary>
    private const float Silence = 0.75f;

    private readonly ColorRect _cover = new() { Color = Dark, MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly Label _hint = MenuStyle.Text("Beliebige Taste: überspringen", 16, new Color(Colors.White, 0.5f));
    private readonly IntroRadio _radio = new();
    private readonly Queue<Action> _build = [];
    private Task<OpeningBattle>? _battle;
    private IntroFilm? _film;
    private IntroTitle? _title;
    private float _time;
    private float _sinceCut;
    private bool _isLeaving;

    public override void _Ready()
    {
        GameSettings.Load(GetWindow());
        RunLog.Start(GetTree());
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
        layer.AddChild(new IntroBars());
        layer.AddChild(_radio);
        layer.AddChild(_hint);
        _hint.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomRight, margin: 30);
        _hint.GrowHorizontal = Control.GrowDirection.Begin;
        _hint.Modulate = Colors.Transparent;
        _battle = Task.Run(() => new OpeningBattle());
        _radio.Say(from: 0, to: 1, "Erbitten Feuerschutz", Mood.Calm);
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
        _hint.Modulate = new Color(Colors.White, Mathf.Clamp(_time - HintAfter, 0, 1));
        if (_film is null)
        {
            if (_battle.IsCompleted) Build(_battle.Result);
        }
        else if (_build.TryDequeue(out var part)) part();
        else if (!_film.IsRunning)
        {
            if (!_radio.IsBusy) _film.Start(_radio);
        }
        else if (!_film.IsOver)
        {
            _cover.Color = new Color(Dark, 1 - Mathf.SmoothStep(0, FadeIn, _film.Time));
        }
        else ShowTitle(seconds);
    }

    public override void _Input(InputEvent input)
    {
        if (_battle is null || input is not (InputEventKey { Pressed: true, Echo: false } or InputEventMouseButton { Pressed: true } or InputEventJoypadButton { Pressed: true })) return;
        // Whoever switches to another program or takes a picture does not want to skip anything.
        if (input is InputEventKey { Keycode: Key.Alt or Key.Meta or Key.Print or Key.Ctrl or Key.Shift } or InputEventKey { AltPressed: true } or InputEventKey { MetaPressed: true }) return;
        GetViewport().SetInputAsHandled();
        Leave();
    }

    private void Build(OpeningBattle battle)
    {
        _film = new IntroFilm(battle);
        AddChild(_film);
        // One after the other, so that the voice in the dark goes on and a key is heard in between.
        foreach (var part in _film.Parts()) _build.Enqueue(() => _film.AddChild(part));
    }

    private void ShowTitle(float seconds)
    {
        _sinceCut += seconds;
        _cover.Color = Dark;
        _hint.Hide();
        // Only its sounds are still wanted.
        _film!.Hide();
        if (_title is null)
        {
            if (_sinceCut < Silence) return;
            _title = new IntroTitle();
            _cover.AddSibling(_title);
            _title.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        }
        if (_title.IsOver) GoOn();
    }

    /// <summary>Fades out picture and sound at once, whatever is on.</summary>
    private void Leave()
    {
        if (_isLeaving) return;
        _isLeaving = true;
        _hint.Hide();
        _radio.Stop();
        var fade = CreateTween().SetParallel();
        fade.TweenProperty(_cover, "color", Dark, FadeOut);
        if (_title is not null) fade.TweenProperty(_title, "modulate:a", 0, FadeOut);
        if (_film is not null) fade.TweenMethod(Callable.From<float>(_film.Hush), 0f, 1f, FadeOut);
        fade.Chain().TweenCallback(Callable.From(GoOn));
    }

    private void GoOn()
    {
        _isLeaving = true;
        Callable.From(() => GetTree().ChangeSceneToFile(TitleScreen.Scene)).CallDeferred();
    }
}
