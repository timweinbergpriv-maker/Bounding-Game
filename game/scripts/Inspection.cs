using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Bounding.Sim;
using Godot;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

/// <summary>
/// Takes pictures of a match and measures its speed without a player. Start the scene Main.tscn with
/// "-- --at=60 --view=100,100,40,0 --shot=file.png" or with "--measure" instead of the picture. The
/// own squads then advance on the village, and after that many seconds of the match the camera shows
/// x, z, distance and yaw. The view "fight,40,0" looks at the last shots; enemy, climbing, crawling or fallen instead of fight looks
/// at a soldier like that.
/// </summary>
public partial class Inspection(IGameSession session, CameraRig camera, Dictionary<string, string> wishes) : Node
{
    private const double WarmUp = 2;
    private const double Measured = 8;

    private readonly Queue<Vector3> _lastShots = new();
    private readonly List<double> _times = [];
    private double _clock;
    private int _frames;

    public static Inspection? FromCommandLine(IGameSession session, CameraRig camera)
    {
        var wishes = OS.GetCmdlineUserArgs().Where(argument => argument.StartsWith("--", StringComparison.Ordinal))
            .Select(argument => argument.Split('=', 2)).ToDictionary(parts => parts[0], parts => parts.Length > 1 ? parts[1] : "");
        return wishes.ContainsKey("--shot") || wishes.ContainsKey("--measure") ? new Inspection(session, camera, wishes) : null;
    }

    public override void _Ready()
    {
        session.Ticked += Remember;
        int[] own = [.. session.Current.Squads.Where(squad => squad.Player == session.Player).Select(squad => squad.Id)];
        for (var i = 0; i < own.Length; i++)
            session.Send(new MoveCommand([own[i]], new Order(new SimVector(66 + i % 3 * 7, 70 + i * 6), 0, Formation.Wedge, Approach.Fast)));
        var until = double.Parse(wishes.GetValueOrDefault("--at", "0"), CultureInfo.InvariantCulture);
        var started = Time.GetTicksMsec();
        for (var time = 0d; time < until; time += Simulation.TickSeconds) session.Advance(Simulation.TickSeconds);
        GD.Print($"{until} s of the match took {(Time.GetTicksMsec() - started) / 1000d:0.0} s, {session.Current.Soldiers.Length} soldiers in view");
        if (wishes.ContainsKey("--measure"))
        {
            DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
            Engine.MaxFps = 0;
        }

        var view = wishes.GetValueOrDefault("--view", "fight,40,0").Split(',');
        var isPlace = char.IsAsciiDigit(view[0][0]);
        var numbers = view.Skip(isPlace ? 0 : 1).Select(number => float.Parse(number, CultureInfo.InvariantCulture)).ToArray();
        var focus = isPlace ? new Vector3(numbers[0], 0, numbers[1])
            : WaitForSoldier(view[0]) is { } soldier ? session.Map.ToWorld(soldier.Position)
            : _lastShots.Count == 0 ? new Vector3(session.Map.Width, 0, session.Map.Depth) / 2
            : _lastShots.OrderBy(shot => shot.X).ElementAt(_lastShots.Count / 2);
        camera.Show(focus, numbers[^2], numbers[^1]);
    }

    public override void _ExitTree() => session.Ticked -= Remember;

    public override void _Process(double delta)
    {
        if (wishes.TryGetValue("--shot", out var file))
        {
            // The first frames still lack shadows and occlusion.
            if (++_frames == int.Parse(wishes.GetValueOrDefault("--frames", "30"))) TakePicture(file);
            return;
        }
        _clock += delta;
        if (_clock > WarmUp) _times.Add(delta * 1000);
        if (_clock < WarmUp + Measured) return;
        _times.Sort();
        GD.Print($"{_times.Count / Measured:0} pictures per second, typical {_times[_times.Count / 2]:0.0} ms, slowest percent {_times[_times.Count * 99 / 100]:0.0} ms, "
            + $"{Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame) / 1e6:0.0} million triangles, "
            + $"{Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame)} draw calls");
        GetTree().Quit();
    }

    /// <summary>Lets the match go on, for a minute at most, until a soldier does what the view asks for.</summary>
    private SoldierState? WaitForSoldier(string kind)
    {
        Func<SoldierState, bool>? isMeant = kind switch
        {
            "enemy" => soldier => soldier.Player != session.Player && soldier.Wound < Wound.Critical,
            "climbing" => soldier => soldier.Activity == Activity.Climbing && session.Map.TerrainAt(soldier.Position) == Terrain.LowWall,
            "crawling" => soldier => soldier.Activity != Activity.Idle && soldier.Stance == Stance.Prone,
            "fallen" => soldier => soldier.Wound >= Wound.Critical,
            _ => null,
        };
        for (var time = 0d; isMeant is not null && time < 60; time += Simulation.TickSeconds)
        {
            var found = session.Current.Soldiers.Where(isMeant).ToArray();
            if (found.Length > 0) return found[0];
            session.Advance(Simulation.TickSeconds);
        }
        return null;
    }

    private void Remember(Snapshot snapshot)
    {
        foreach (var shot in snapshot.Events.OfType<ShotEvent>().Where(shot => shot.SoldierId >= 0))
        {
            _lastShots.Enqueue(new Vector3(shot.From.X, 0, shot.From.Z));
            if (_lastShots.Count > 30) _lastShots.Dequeue();
        }
    }

    private async void TakePicture(string file)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng(file);
        GetTree().Quit();
    }
}