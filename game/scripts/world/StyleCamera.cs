using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;

namespace Bounding.Game;

/// <summary>
/// The camera of the style scene, with the controls of the game: WASD or the pressed wheel move,
/// Q and E turn, the wheel zooms. Started with "-- --shot=file.png --view=x,z,distance,yaw[,pitch]" it
/// takes one picture and quits. With "--measure" it prints the frame times of six seconds and quits.
/// </summary>
public partial class StyleCamera(Func<Vector3, float> ground) : Node3D
{
    private readonly Camera3D _camera = new() { Fov = 45, Far = 500, Near = 0.2f };
    private Vector3 _focus = new(-1, 0, -1);
    private float _distance = 30;
    private float _wantedDistance = 30;
    private float _yaw = 0.35f;
    private float _wantedYaw = 0.35f;
    private float? _pitch;
    private readonly List<double> _times = [];
    private bool _measures;
    private double _clock;
    private string? _shot;
    private int _frames;

    public override void _Ready()
    {
        AddChild(_camera);
        foreach (var argument in OS.GetCmdlineUserArgs())
        {
            var parts = argument.Split('=', 2);
            if (parts[0] == "--shot") _shot = parts[1];
            if (parts[0] == "--measure") _measures = true;
            if (parts[0] != "--view") continue;
            var view = Array.ConvertAll(parts[1].Split(','), number => float.Parse(number, CultureInfo.InvariantCulture));
            _focus = new Vector3(view[0], 0, view[1]);
            _distance = _wantedDistance = view[2];
            _yaw = _wantedYaw = view[3];
            if (view.Length > 4) _pitch = Mathf.DegToRad(view[4]);
        }
        if (_measures) DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        Place();
    }

    public override void _Process(double delta)
    {
        var step = (float)delta;
        var pan = new Vector3(
            Held(Key.D) + Held(Key.Right) - Held(Key.A) - Held(Key.Left), 0,
            Held(Key.S) + Held(Key.Down) - Held(Key.W) - Held(Key.Up));
        _focus += pan.Rotated(Vector3.Up, _yaw) * _distance * 0.9f * step;
        if (Input.IsKeyPressed(Key.Shift)) _wantedYaw += (Held(Key.E) - Held(Key.Q)) * 1.8f * step;
        _yaw = Mathf.Lerp(_yaw, _wantedYaw, 1 - Mathf.Exp(-10 * step));
        _distance = Mathf.Lerp(_distance, _wantedDistance, 1 - Mathf.Exp(-12 * step));
        Place();
        if (_measures) Measure(delta);
        // The first frames still lack shadows and occlusion.
        if (_shot is not null && ++_frames == 40) TakePicture(_shot);
    }

    public override void _UnhandledInput(InputEvent input)
    {
        switch (input)
        {
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp }:
                _wantedDistance = Mathf.Max(_wantedDistance * 0.87f, 5);
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown }:
                _wantedDistance = Mathf.Min(_wantedDistance * 1.15f, 90);
                break;
            case InputEventMouseMotion motion when motion.ButtonMask.HasFlag(MouseButtonMask.Middle):
                _focus -= new Vector3(motion.Relative.X, 0, motion.Relative.Y * 1.4f).Rotated(Vector3.Up, _yaw) * _distance * 0.0009f;
                break;
            case InputEventKey { Pressed: true, Echo: false, ShiftPressed: false, PhysicalKeycode: Key.Q or Key.E } key:
                _wantedYaw += key.PhysicalKeycode == Key.E ? Mathf.Pi / 2 : -Mathf.Pi / 2;
                break;
            case InputEventKey { Pressed: true, PhysicalKeycode: Key.Escape }:
                GetTree().Quit();
                break;
        }
    }

    private static float Held(Key key) => Input.IsPhysicalKeyPressed(key) ? 1 : 0;

    private void Place()
    {
        var pitch = _pitch ?? Mathf.DegToRad(Mathf.Lerp(28, 68, Mathf.Sqrt(Mathf.Clamp((_distance - 8) / 122, 0, 1))));
        var target = _focus with { Y = ground(_focus) + 1 };
        var back = new Vector3(0, Mathf.Sin(pitch), Mathf.Cos(pitch)).Rotated(Vector3.Up, _yaw);
        _camera.LookAtFromPosition(target + back * _distance, target);
    }

    private void Measure(double delta)
    {
        _clock += delta;
        if (_clock > 2) _times.Add(delta * 1000);
        if (_clock < 8) return;
        _times.Sort();
        GD.Print($"{_times.Count / 6} pictures per second, typical {_times[_times.Count / 2]:0.0} ms, slowest percent {_times[_times.Count * 99 / 100]:0.0} ms, "
            + $"{Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame) / 1e6:0.0} million triangles, "
            + $"{Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame)} draw calls");
        GetTree().Quit();
    }

    private async void TakePicture(string file)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng(file);
        GetTree().Quit();
    }
}
