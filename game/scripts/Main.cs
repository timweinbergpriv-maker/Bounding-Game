using System;
using System.Linq;
using Bounding.Net;
using Bounding.Sim;
using Godot;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

/// <summary>Starts a match and connects its session to the view and the input.</summary>
public partial class Main : Node3D
{
    public const string Scene = "res://scenes/Main.tscn";

    /// <summary>How far in front of the own men the camera looks at the start.</summary>
    private const float CameraLead = 18;

    private readonly MatchLaunch _launch = MatchLaunch.Next;
    private readonly NetStatus _status = new();
    private IGameSession? _session;
    private ClientSession? _joining;
    private Hud? _hud;
    private ArmyView? _army;
    private CameraRig? _camera;
    private CommandInput? _input;
    private bool _paused;
    private bool _demoSent;
    private double _untilLog;

    public override void _Ready()
    {
        switch (_launch.Kind)
        {
            case MatchKind.Local:
                if (_launch.Loaded is { } loaded)
                {
                    // Beginning anew from the menu then starts a fresh match.
                    MatchLaunch.Next = _launch with { Loaded = null };
                    Open(loaded.Session);
                    Restore(loaded.View);
                    break;
                }
                var simulation = VillageMatch.Create(seed: 1);
                Open(new LocalSession(simulation, player: 0, new GarrisonBot(1, simulation.Map)));
                break;
            case MatchKind.Host:
                Prepare("Bounding – Host");
                try
                {
                    var setup = new MatchSetup(MatchSetup.Village, (uint)Random.Shared.Next());
                    Open(new HostSession(setup, Line(UdpTransport.Host(_launch.Port))));
                }
                catch (InvalidOperationException)
                {
                    _status.Say($"Port {_launch.Port} ist belegt.\nLäuft schon ein Host auf diesem Rechner?");
                }
                break;
            case MatchKind.Join:
                Prepare("Bounding – Mitspieler");
                _joining = new ClientSession(Line(UdpTransport.Join(_launch.Address, _launch.Port)));
                break;
        }
    }

    public override void _ExitTree()
    {
        (_session as IDisposable)?.Dispose();
        _joining?.Dispose();
    }

    public override void _Process(double delta)
    {
        if (_joining is { IsReady: false } joining)
        {
            joining.Advance(delta);
            if (joining.IsReady) Open(joining);
            else _status.Say(joining.State == ClientState.Lost
                ? NetStatus.Explain(joining.Problem)
                : $"Verbinde mit {_launch.Address} …");
            return;
        }
        if (_session is null) return;
        if (!_paused) _session.Advance(delta);
        if (_launch.IsNetwork) Report(delta);
    }

    public override void _UnhandledKeyInput(InputEvent input)
    {
        // Before the match has arrived there is no menu yet, so Escape leads back by itself.
        if (_session is null && input.IsActionPressed("ui_cancel")) GetTree().ChangeSceneToFile(TitleScreen.Scene);
        if (input is not InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.P }) return;
        // A match with others in it does not stop for one of them.
        if (_launch.IsNetwork || _hud is null) return;
        _paused = !_paused;
        _hud.ShowPaused(_paused);
    }

    /// <summary>What a network match needs before there is anything to show.</summary>
    private void Prepare(string title)
    {
        // The title screen, which loads the settings otherwise, is skipped on this way in.
        GameSettings.Load(GetWindow());
        GetWindow().Title = title;
        // The session has to go on while a menu holds everything else.
        ProcessMode = ProcessModeEnum.Always;
        AddChild(_status);
    }

    private void Open(IGameSession session)
    {
        _session = session;
        var own = session.Current.Soldiers.Where(soldier => soldier.Player == session.Player).Select(soldier => soldier.Position).ToList();
        var middle = new SimVector(session.Map.Width, session.Map.Depth) / 2;
        var centre = own.Count == 0 ? middle : own.Aggregate(SimVector.Zero, (sum, place) => sum + place) / own.Count;
        var focus = centre + (middle - centre) * Mathf.Min(1, CameraLead / Mathf.Max(1, SimVector.Distance(middle, centre)));

        // The camera looks from the own men towards the middle of the map, where the enemy comes from.
        _camera = new CameraRig(session.Map, new Vector3(focus.X, 0, focus.Y),
            own.Count == 0 ? -Mathf.Pi / 2 : WorldSpace.ToYaw(Formations.Facing(middle - centre)));
        _army = new ArmyView(session);
        _hud = new Hud(session, _army, _camera);
        _input = new CommandInput(session, _camera, _army, _hud);
        Node[] parts =
        [
            new BattlefieldView(session.Map), _camera, _army, new FireEffects(session), new BattleSound(session), new Ambience(session),
            new TacticsView(session), _hud, _input, new PauseMenu(matchGoesOn: _launch.IsNetwork, save: session is LocalSession ? Save : null),
        ];
        foreach (var part in parts)
        {
            // In a network match only this node keeps going during a menu, not the view.
            if (_launch.IsNetwork && part is not PauseMenu) part.ProcessMode = ProcessModeEnum.Pausable;
            AddChild(part);
        }
    }

    private void Save(string name, SavedGame? replaced)
    {
        var view = new ViewState(_camera!.Looks, _hud!.Formation, [.. _army!.Selected], new(_input!.Groups));
        SaveFiles.Write((LocalSession)_session!, name, view, replaced);
    }

    /// <summary>Shows a loaded match as it was left. It waits, so that the player can look around first.</summary>
    private void Restore(ViewState? view)
    {
        _paused = true;
        _hud!.ShowPaused(true);
        if (view is null) return;
        _camera!.Looks = view.Camera;
        _hud.Formation = view.Formation;
        _input!.Restore(view.Groups, view.Selected);
    }

    private void Report(double delta)
    {
        var host = _session as HostSession;
        var client = _session as ClientSession;
        _status.Say(host?.State == HostState.WaitingForPlayers ? $"Warte auf Mitspieler …\nPort {_launch.Port}"
            : client?.State == ClientState.Lost ? NetStatus.Explain(client.Problem)
            : "");
        if (host is not null) _status.Report("Host", host.RoundTripMs, host.Received, host.Sent);
        if (client is not null) _status.Report("Mitspieler", client.RoundTripMs, client.Received, client.Sent);

        var isRunning = host?.State == HostState.Running || client?.State == ClientState.Joined;
        if (_launch.IsDemo && !_demoSent && isRunning)
        {
            _demoSent = true;
            var session = _session!;
            int[] squads = [.. session.Current.Squads.Where(squad => squad.Player == session.Player).Select(squad => squad.Id)];
            var target = new SimVector(session.Map.Width / 2f + (session.Player == 0 ? -8 : 8), session.Map.Depth / 2f);
            session.Send(new MoveCommand(squads, new Order(target, null, Formation.Line, Approach.Fast)));
        }

        _untilLog -= delta;
        if (!_launch.IsLogged || _untilLog > 0) return;
        _untilLog = 1;
        var now = _session!.Current;
        GD.Print($"[net] {(host is not null ? "host" : "client")} {(isRunning ? "running" : "waiting")} tick {now.Tick}"
            + $" own {now.Soldiers.Count(soldier => soldier.Player == _session.Player)}"
            + $" enemies {now.Soldiers.Count(soldier => soldier.Player != _session.Player)}"
            + $" suspected {now.Suspicions.Length}"
            + $" rtt {host?.RoundTripMs ?? client!.RoundTripMs} ms"
            + $" in {(host?.Received ?? client!.Received).BytesPerSecond / 1000:0.0} kB/s"
            + $" out {(host?.Sent ?? client!.Sent).BytesPerSecond / 1000:0.0} kB/s"
            + (client is not null ? $" picture {client.PictureDelaySeconds * 1000:0} ms behind" : ""));
    }

    private ITransport Line(ITransport transport) =>
        _launch.LagMs > 0 ? new LaggyTransport(transport, _launch.Line) : transport;
}
