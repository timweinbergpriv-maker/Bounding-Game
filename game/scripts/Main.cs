using System;
using System.Collections.Generic;
using System.Diagnostics;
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

    private const string BackHint = "Esc: zurück zum Hauptmenü";

    /// <summary>How long someone who joins by invitation keeps calling. Passing the answer on takes people a while.</summary>
    private static readonly TimeSpan InvitePatience = TimeSpan.FromMinutes(10);

    /// <summary>Seconds a joining game tries by itself before it bothers the player with an answer to pass on.</summary>
    private const double AnswerAfter = 4;

    /// <summary>How far in front of the own men the camera looks at the start, and how far in front of the own base, which is to be in the picture as a whole.</summary>
    private const float CameraLead = 18;
    private const float CameraLeadAtBase = 5;

    /// <summary>In the first pictures everything is still being built.</summary>
    private const int PicturesBeforeTidying = 3;

    /// <summary>A match that goes on over a line that is already there, on its way from one scene to the next.</summary>
    private sealed record Handover(IGameSession Session, UdpTransport? Line, RouterPort? Router);

    private static Handover? _carried;

    private readonly MatchLaunch _launch = MatchLaunch.Next;
    private readonly NetStatus _status = new();
    private IGameSession? _session;
    private TimeSpan _advancing;
    private ClientSession? _joining;
    private RouterPort? _router;
    private UdpTransport? _line;
    private Hud? _hud;
    private ArmyView? _army;
    private CameraRig? _camera;
    private CommandInput? _input;
    private Planning? _planning;
    private Guide? _guide;
    private AutoSave? _autoSave;
    private RecordingKeeper? _recording;
    private ReplayBar? _replayBar;
    private BattleSpeed? _speed;
    private int _errorsBefore;
    private int _picturesToTidy;

    /// <summary>The map of this match, or null for a loaded one that does not say.</summary>
    private string? _map;

    /// <summary>True while a picture is taken of one moment of the match.</summary>
    private bool _stands;
    private bool _demoSent;
    private double _untilLog;
    private double _untilNotice;
    private double _joiningFor;
    private (string Details, NetStatus.Offer? Invite, bool TakesAnswer) _hostNotice = ("", null, false);
    private (string Details, NetStatus.Offer? Answer) _joinNotice = ("", null);

    /// <summary>What happened to the answer the host last put in, for the line below the invitation.</summary>
    private string _answerNote = "";
    private bool _hasKnocked;

    /// <summary>How many people were in the match when the host last looked.</summary>
    private int _peopleSeen = 1;
    private bool _isHandedOn;
    private double _runningFor;
    private double _waitedFor;

    /// <summary>How long the host of a test match of two against two waits for players, in seconds.</summary>
    private const double DemoWait = 25;

    /// <summary>The squads this player led when last looked, or null while he led all of them.</summary>
    private HashSet<int>? _led;
    private HashSet<int> _ownSquads = [];

    public override void _Ready()
    {
        RunLog.Start(GetTree());
        SoundGuard.Start(GetTree());
        _errorsBefore = RunLog.Failures;
        _map = _launch.Loaded is { } saved ? saved.View?.Map : _launch.Map;
        if (_carried is { } carried)
        {
            // The next match with the same player. Session, line and router go on as they are.
            _carried = null;
            GetTree().Paused = false;
            Prepare(_launch.Kind == MatchKind.Host ? "Bounding – Host" : "Bounding – Mitspieler");
            (_line, _router) = (carried.Line, carried.Router);
            Open(carried.Session);
            return;
        }
        switch (_launch.Kind)
        {
            case MatchKind.Local:
                if (_launch.Replay is { } replay)
                {
                    Open(replay.Session);
                    Restore(replay.View);
                    break;
                }
                if (_launch.Loaded is { } loaded)
                {
                    // Beginning anew from the menu then starts a fresh match.
                    MatchLaunch.Next = _launch with
                    {
                        Loaded = null,
                        Map = _map ?? _launch.Map,
                        Conditions = loaded.Session.Map.Conditions,
                        Scenario = loaded.Session.Script?.Scenario,
                        Platoon = loaded.Session.Script?.Platoon,
                        Sandbox = loaded.Session.Current.Sandbox is { } practice ? new SandboxLaunch(practice.Plan, IsSetup: false) : null,
                        Level = loaded.Session.Level ?? _launch.Level,
                        Mode = loaded.Session.Current.Sandbox is not null ? GameMode.Sandbox : loaded.Session.Current.Operation switch { null => GameMode.Battle, { Defence: not null } => GameMode.Defence, _ => GameMode.Operation },
                        Force = loaded.Session.Current.Operation?.Force ?? _launch.Force,
                        Victory = loaded.Session.Current.Operation?.Victory ?? _launch.Victory,
                        EnemySupply = loaded.Session.EnemySupply ?? _launch.EnemySupply,
                        Defence = loaded.Session.Current.Operation?.Defence is { } defence ? new DefenceOptions(defence.Waves, loaded.Session.Level ?? _launch.Level) : null,
                    };
                    Open(loaded.Session);
                    Restore(loaded.View);
                    break;
                }
                if (_launch.Scenario is { } scenario)
                {
                    Open(ScenarioRun.Start(scenario, (uint)Random.Shared.Next(), platoon: _launch.Platoon));
                    break;
                }
                if (_launch.Mode == GameMode.Sandbox)
                {
                    OpenSandbox();
                    break;
                }
                var simulation = NewSetup().CreateSimulation();
                Inspection.AddSquads(simulation);
                simulation.AllowsTrials = Inspection.IsWanted;
                IBot[] opponents = Inspection.IsAlone ? [] : Opponents(simulation);
                Open(new LocalSession(simulation, player: 0, [.. opponents, .. Inspection.Staging()]));
                break;
            case MatchKind.Host:
                Prepare("Bounding – Host");
                try
                {
                    _line = UdpTransport.Host(_launch.Port);
                }
                catch (PortInUseException)
                {
                    _status.Say("Hier läuft schon ein eröffnetes Spiel.", Words.Of($"Der Port {_launch.Port} ist belegt. Schließe das andere Spiel auf diesem Rechner.\n{BackHint}"));
                    break;
                }
                // Two people on one side need the computer on the other, which the host then leads for both.
                Open(new HostSession(NewSetup() with { Together = _launch.IsTogether, Pairs = _launch.IsPairs }, Line(_line),
                    options: new HostOptions(Name: _launch.Name ?? GameSettings.PlayerName), opponents: _launch.IsTogether || _launch.IsPairs ? Opponents : null));
                // Two ways in for a player from the internet: the router passes the port on when asked,
                // or both games call each other at the same time, for which each has to know its own address.
                _router = RouterPort.Open(_launch.Port);
                _line.AskForAddress(_launch.AddressServers);
                break;
            case MatchKind.Join:
                Prepare("Bounding – Mitspieler");
                _line = _launch.Invite is { } invite ? UdpTransport.Join(invite.EndPoints, InvitePatience) : UdpTransport.Join(_launch.Address, _launch.Port);
                // The host may need to know where to call back.
                if (_launch.Invite is not null) _line.AskForAddress(_launch.AddressServers);
                _joining = new ClientSession(Line(_line), new ClientOptions(Name: _launch.Name ?? GameSettings.PlayerName));
                break;
        }
    }

    public override void _ExitTree()
    {
        _recording?.WriteAtLast();
        if (_isHandedOn) return;
        if (_launch.Replay is { } replay)
        {
            replay.Session.Reel.Dispose();
            MatchLaunch.Next = MatchLaunch.Next with { Replay = null };
        }
        (_session as IDisposable)?.Dispose();
        _joining?.Dispose();
        _line?.Dispose();
        _router?.Dispose();
        if (_launch.IsNetwork) GetWindow().Title = "Bounding";
    }

    public override void _Process(double delta)
    {
        if (_joining is { IsReady: false } joining)
        {
            joining.Advance(delta);
            if (joining.IsReady) Open(joining);
            else if (joining.State == ClientState.Lost)
                _status.Say(NetStatus.Explain(joining.Problem, _launch.Invite is not null), Words.Of($"{NetStatus.Advise(joining.Problem, _launch.Invite is not null)}\n{BackHint}"));
            else if (_launch.Invite is null) _status.Say(Words.Of($"Verbinde mit {_launch.Address} …"), BackHint);
            else ReportJoining(delta);
            return;
        }
        if (_session is null) return;
        if (_picturesToTidy > 0 && --_picturesToTidy == 0) TidyUp();
        _recording?.Update();
        if (_autoSave is not null && RunLog.Failures > _errorsBefore)
        {
            // Once is enough, however many follow.
            _errorsBefore = int.MaxValue;
            _autoSave.Say("Es ist ein Fehler aufgetreten. Im Menü (Esc) kannst du ihn melden.");
        }
        if (_replayBar is not null && _planning is { IsHolding: true }) ((ReplaySession)_session).Refresh();
        if (!_stands && _planning is not { IsHolding: true } && _replayBar is not { IsJumping: true })
        {
            try
            {
                LetPass(delta);
            }
            catch when (_autoSave is not null)
            {
                // What is left of the match must not take the place of a sound one.
                _autoSave.IsMatchBroken = true;
                throw;
            }
        }
        if (_launch.IsNetwork) Report(delta);
    }

    /// <summary>
    /// Loading a match leaves a lot of memory behind. Unless it is sorted out now, while everything has just appeared, the garbage
    /// collector does so in the middle of the first fight and holds up the picture for as long as several take.
    /// </summary>
    private static void TidyUp()
    {
        // What has survived twice counts as old and is left alone from then on.
        for (var i = 0; i < 2; i++) GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true);
    }

    /// <summary>
    /// A session waits for its steps when the pictures are slower than those. A picture that was long only because of such a
    /// wait must not lead to the next one, so its time goes in smaller parts, for which nobody waits.
    /// </summary>
    private void LetPass(double delta)
    {
        var parts = delta >= Simulation.TickSeconds && delta - _advancing.TotalSeconds < Simulation.TickSeconds ? (int)(delta / Simulation.TickSeconds) + 1 : 1;
        var began = Stopwatch.GetTimestamp();
        for (var i = 0; i < parts; i++) _session!.Advance(delta / parts);
        _advancing = Stopwatch.GetElapsedTime(began);
    }

    public override void _UnhandledKeyInput(InputEvent input)
    {
        // Before the match has arrived there is no menu yet, so Escape leads back by itself.
        if (_session is null && input.IsActionPressed("ui_cancel")) GetTree().ChangeSceneToFile(TitleScreen.Scene);
    }

    /// <summary>What a network match needs before there is anything to show.</summary>
    private void Prepare(string title)
    {
        // The title screen, which loads the settings otherwise, is skipped on this way in.
        GameSettings.Load(GetWindow());
        GetWindow().Title = title;
        // The session has to go on while a menu holds everything else.
        ProcessMode = ProcessModeEnum.Always;
        _status.ShowsTraffic = _launch.IsLogged;
        AddChild(_status);
    }

    /// <summary>The computer on the other side. Every match needs one of its own, because it remembers what it has seen.</summary>
    private IBot[] Opponents(Simulation simulation) =>
    [
        simulation.Mode switch
        {
            // An operation needs an opponent who builds up and takes sites as well.
            GameMode.Operation => new OperationBot(1, simulation.Map, _launch.Level),
            GameMode.Defence => new WaveBot(1, simulation.Map),
            _ => new GarrisonBot(1, simulation.Map),
        },
    ];

    private MatchSetup NewSetup() => new(_launch.Map, (uint)Random.Shared.Next(), _launch.Mode, _launch.Defence, _launch.Force, _launch.Conditions, Victory: _launch.Victory, EnemySupply: _launch.EnemySupply);

    /// <summary>The practice ground: first to be set up, then as a match.</summary>
    private void OpenSandbox()
    {
        var map = MatchSetup.CreateMap(_launch.Map, _launch.Conditions);
        if (_launch.Sandbox is { IsSetup: false } ready)
        {
            var match = new Simulation(map, (uint)Random.Shared.Next());
            match.BeginSandbox(ready.Plan);
            Open(new LocalSession(match, player: 0, SandboxBot.For(map, ready.Plan)));
        }
        else Open(new SandboxSetup(map, _launch.Sandbox?.Plan ?? SandboxFile.Read(_launch.Map)));
        if (_launch.Sandbox?.Looks is { } looks) _camera!.Looks = looks;
    }

    private void ChangeSandbox(SandboxPlan plan, bool isSetup)
    {
        SandboxFile.Write(_map!, plan);
        MatchLaunch.Next = _launch with { Loaded = null, Map = _map!, Mode = GameMode.Sandbox, Sandbox = new SandboxLaunch(plan, isSetup, _camera!.Looks) };
        GetTree().ReloadCurrentScene();
    }

    private void Open(IGameSession session)
    {
        _session = session;
        _picturesToTidy = PicturesBeforeTidying;
        var replay = session as ReplaySession;
        if (session is IRecordable && !Inspection.IsWanted && (session as LocalSession)?.Script is null) _recording = new RecordingKeeper(session);
        (session as LocalSession)?.RunInBackground();
        (session as HostSession)?.RunInBackground();
        replay?.RunInBackground();
        if (session is IRematch rematch) rematch.Restarted += BeginAnew;
        var own = session.Current.Soldiers.Where(soldier => soldier.Player == session.Player).Select(soldier => soldier.Position).ToList();
        var middle = new SimVector(session.Map.Width, session.Map.Depth) / 2;
        var centre = own.Count == 0 ? middle : own.Aggregate(SimVector.Zero, (sum, place) => sum + place) / own.Count;
        var home = session.Current.Operation?.Structures.Where(structure => structure.Player == session.Player && structure.Kind == StructureKind.Base).ToArray() ?? [];
        if (home.Length > 0) centre = OperationText.Middle(home[0]);
        var focus = centre + (middle - centre) * Mathf.Min(1, (home.Length > 0 ? CameraLeadAtBase : CameraLead) / Mathf.Max(1, SimVector.Distance(middle, centre)));

        // The camera looks from the own men towards the middle of the map, where the enemy comes from.
        _camera = new CameraRig(session.Map, new Vector3(focus.X, 0, focus.Y),
            own.Count == 0 ? -Mathf.Pi / 2 : WorldSpace.ToYaw(Formations.Facing(middle - centre)));
        var earthworks = new Earthworks(session);
        var obstacles = new Obstacles(session);
        _army = new ArmyView(session, earthworks);
        var situation = new Situation(session, _army);
        var signs = new SignLayer(session, _army, situation, _camera);
        var views = new BattleViews(_camera, signs, new TacticalMap(session, _army, situation));
        var setup = session as SandboxSetup;
        var setupTool = setup is null ? null : new SetupTool(setup, views, _army);
        var practice = session.Current.Sandbox;
        _replayBar = replay is null ? null : new ReplayBar(replay, JumpTo);
        _speed = replay is not null ? new BattleSpeed(_launch.Replay?.Speed ?? 1)
            : practice is not null && setup is null && !Inspection.IsWanted ? new BattleSpeed() : null;
        // Names, lines of text and places pointed out only exist among people.
        var chat = session is ITeamTalk talk ? new ChatBox(talk) : null;
        var pointers = session is ITeamTalk pointing ? new TeamPointers(pointing, session, views) { Note = chat!.Note } : null;
        _hud = new Hud(session, _army, situation, views)
        {
            Chat = chat,
            Pointers = pointers,
            Corner = replay is not null ? null : setup is not null ? new SetupPanel(setup, setupTool!, () => ChangeSandbox(setup.Plan, isSetup: false))
                : practice is null ? null
                : new SandboxPanel(session, session.Send, _map is null ? null : isSetup => ChangeSandbox(practice.Plan, isSetup)),
            BesideClock = _speed is not null ? _speed : _launch.IsNetwork ? _status.Beside : null,
            BelowClock = _replayBar,
        };
        signs.Overlay = () => _hud.Areas;
        views.Marks.Overlay = () => _hud.Areas;
        var blasts = new GrenadeEffects(session);
        var debris = new Debris(session.Map);
        var radio = new Radio(session);
        Node[] action = [new FireEffects(session, _army), new RocketEffects(session, _army), blasts, debris, new BattleSound(session, _army), radio, new TacticsView(session), new DroneView(session, _army)];
        // A match with others in it does not stop for one of them.
        _planning = new Planning(session, _hud, canHold: !_launch.IsNetwork, startsHeld: _launch.Loaded is not null || _launch.Replay is { IsHeld: true }) { Held = action };
        _hud.Send = _planning.Send;
        if (_replayBar is not null) _replayBar.Planning = _planning;
        _input = new CommandInput(session, views, _army, _hud, _planning);
        var plans = new PlanOverlay(session, _camera, views, new SquadPlans(session, _army, _planning), () => _hud.ShowsAllPlans)
        {
            Reach = new ReachPlans(session, _army, views),
            ShowsReach = () => _hud.ShowsReach,
        };
        var missions = new MissionTool(session, views, _army, _hud, _planning);
        var works = new WorkPlacement(session, views, _planning) { IsInterrupted = () => missions.IsBusy };
        setupTool?.DrawWith(works);
        var sites = new SiteMarks(session, _planning);
        var unfinished = new SiteSigns(session, views, _army, _planning) { Overlay = () => _hud.Areas, IsClickTaken = () => _input.IsClickTaken() };
        _hud.OrderCard.SiteAt = place => TargetOrders.At(session.Map, session.Current, place) is { Kind: TargetKind.WorkSite } site ? site : null;
        // In the missions of the campaign only the story decides about bridges.
        if ((session as LocalSession)?.Script?.Scenario.Mission is null)
            _hud.OrderCard.IsBridgeDown = place => session.Map.Bridges.Where(bridge => bridge.DistanceTo(place) < Balance.Default.Bridges.CallRange)
                .OrderBy(bridge => bridge.DistanceTo(place)).Select(bridge => (bool?)TargetOrders.IsDown(session.Current, bridge)).FirstOrDefault();
        works.Began = () =>
        {
            missions.Stop();
        };
        _hud.OrderCard.WorkWanted += works.Start;
        _input.IsClickTaken = () => missions.IsBusy || works.IsActive;
        _input.MissionAt = screen => missions.MissionAt(screen)?.Handle;
        views.Marks.Planning = _planning;
        views.Marks.Plans = () => plans.Current;
        views.Marks.Reach = () => plans.CurrentReach;
        views.Marks.Below = missions.DrawBelowSigns;
        views.Marks.Taken = plans.Taken = () => missions.Labels;
        // Pictures and measurements are taken of the single player match. There the pause menu
        // would stop the match as soon as the window is in the background.
        var inspection = _launch.IsNetwork ? null : Inspection.FromCommandLine(session, _camera, views, _army);
        _stands = inspection is { HoldsMatch: true };
        var script = (session as LocalSession)?.Script;
        if (script is { Scenario.Mission: null })
        {
            // So that the first quarter turn is a whole one, as the tutorial says.
            _camera.Looks = _camera.Looks with { Yaw = Mathf.Snapped(_camera.Looks.Yaw, Mathf.Pi / 2) };
            _guide = new Guide(script, session.Map, _camera, views, _army, _hud, _planning, _input);
        }
        Node? leads = script is { Scenario.Mission: not null } ? new MissionView(script, session, _camera, views, radio) : _guide;
        var canRestart = !_launch.IsNetwork && setup is null && replay is null && (_map is not null || script is not null);
        // In an operation squads, buildings and flags come and change while it runs.
        var isOperation = session.Current.Operation is not null;
        Node[] operation = [];
        if (isOperation)
        {
            // It hears clicks before the selection and Escape before the menu, so it comes last.
            var placement = new BuildPlacement(session, views, _army, _planning);
            var fire = new FirePlacement(session, views, _planning);
            var marks = new OperationMarks(session, () => placement.Sketch, () => fire.Sketch);
            (signs.Operation, views.Marks.Operation) = (marks, marks);
            marks.Overlay = () => _hud.Areas;
            _hud.ClosedRoadNear = marks.ClosedRoadNear;
            _hud.BuildWanted += kind =>
            {
                fire.Cancel();
                works.Cancel();
                placement.Start(kind);
            };
            _hud.FireWanted += kind =>
            {
                placement.Cancel();
                works.Cancel();
                fire.Start(kind);
            };
            works.Began += () =>
            {
                placement.Cancel();
                fire.Cancel();
            };
            _input.IsClickTaken = () => placement.IsActive || fire.IsActive || missions.IsBusy || works.IsActive;
            operation = [new StructureView(session), new SiteView(session), new TruckView(session), new StretcherView(session, earthworks), .. replay is null ? [new EndScreen(session, _hud, canRestart, _recording is null ? null : WatchAgain)] : Array.Empty<Node>(), placement, fire];
        }
        var vehicles = new VehicleView(session, _army);
        _army.Vehicles = vehicles;
        if (Inspection.IsWanted) Scatter.Closeness = Inspection.Closeness;
        var field = new BattlefieldView(session.Map, hasFlags: !isOperation && practice is null);
        if (session is LocalSession local && inspection is null) _autoSave = new AutoSave(local, ViewNow, () => _guide?.NoteSave());
        Node[] parts =
        [
            field, new OpenHouses(session, field), new Wreckage(session, field, blasts, debris), new CrateView(session, earthworks), earthworks, obstacles, sites, _camera, _army, vehicles, .. action, new Ambience(session), new FlareLights(session), _planning, plans, views, new OrderEchoes(session, views, _army, _planning), unfinished, _input.Hint, _hud, _input, missions,
            .. leads is null ? Array.Empty<Node>() : [leads],
            inspection as Node ?? new PauseMenu(matchGoesOn: _launch.IsNetwork, canRestart, save: session is LocalSession ? Save : null, keep: replay is not null ? () => true : setup is not null ? KeepSetup : _autoSave is null ? null : _autoSave.Keep,
                report: close => new ReportScreen(close, session, session is LocalSession running ? () => SaveFiles.Capture(running, "Fehlerbericht", ViewNow()) : null), session: session),
            .. _autoSave is null ? Array.Empty<Node>() : [_autoSave],
            .. operation, works,
            .. setupTool is null ? Array.Empty<Node>() : [setupTool],
            .. pointers is null ? Array.Empty<Node>() : [pointers],
        ];
        if (setup is not null)
        {
            // Nobody can be led yet, and nothing goes on that could be held.
            foreach (var part in new Node[] { _input, _planning, missions, unfinished }) part.ProcessMode = ProcessModeEnum.Disabled;
            views.RoomForText = 400;
            _camera.Looks = new CameraPlace(middle.X, middle.Y, WorldSpace.ToYaw(0), session.Map.Width * 0.45f);
        }

        bool KeepSetup()
        {
            SandboxFile.Write(_map!, setup!.Plan);
            return true;
        }
        foreach (var part in parts)
        {
            // In a network match the fight goes on behind a menu, and so does all that shows it: a picture that stands
            // still looks like a pause, which there is none. Only what takes orders waits for the menu to close.
            if (_launch.IsNetwork && part is CameraRig or Planning or CommandInput or TargetHint or SiteSigns or MissionTool or WorkPlacement or BuildPlacement or FirePlacement)
                part.ProcessMode = ProcessModeEnum.Pausable;
            AddChild(part);
        }
    }

    /// <summary>Leaves the match, which is over, for its recording.</summary>
    private void WatchAgain()
    {
        try
        {
            if (_recording?.Write(isWanted: true) is { } game) ReplayFiles.Watch(GetTree(), game);
        }
        catch (Exception problem)
        {
            GD.PushWarning($"Wiederholung: {problem}");
        }
    }

    /// <summary>Shows a replay from another moment on. Whatever shows the match is made anew for it, as after loading.</summary>
    private void JumpTo(ReplaySession session)
    {
        MatchLaunch.Next = _launch with { Replay = new ReplayLaunch(session, ViewNow(), _speed?.Chosen, _planning is { IsHolding: true }) };
        _isHandedOn = true;
        GetTree().ReloadCurrentScene();
    }

    private void Save(string name, SavedGame? replaced)
    {
        _guide?.NoteSave();
        SaveFiles.Write((LocalSession)_session!, name, ViewNow(), replaced);
    }

    private ViewState ViewNow() => new(_camera!.Looks, [.. _army!.Selected], new(_input!.Groups), _map);

    /// <summary>Shows a loaded match as it was left.</summary>
    private void Restore(ViewState? view)
    {
        if (view is null) return;
        _camera!.Looks = view.Camera;
        _input!.Restore(view.Groups, view.Selected);
    }

    /// <summary>A host behind a router does not hear a call until he has called back. Says so once the wait gets long.</summary>
    private void ReportJoining(double delta)
    {
        const string Calling = "Verbinde mit deinem Mitspieler …";
        _joiningFor += delta;
        if (_joiningFor < AnswerAfter)
        {
            _status.Say(Calling, BackHint);
            return;
        }
        // Asking the computer for its addresses takes too long to do it for every picture.
        _untilNotice -= delta;
        if (_untilNotice <= 0) (_joinNotice, _untilNotice) = (NetStatus.ExplainJoining(_line!, _launch.Invite!), 1);
        _status.Say(Calling, _joinNotice.Details.Length == 0 ? BackHint : Words.Of($"{_joinNotice.Details}\n{BackHint}"), _joinNotice.Answer);
    }

    /// <summary>Takes the answer of the joining player from the clipboard and calls him back.</summary>
    private void TakeAnswer()
    {
        var answer = Invite.Parse(DisplayServer.ClipboardGet());
        _hasKnocked = answer is { IsAnswer: true };
        _answerNote = answer switch
        {
            null => "In der Zwischenablage liegt keine Antwort. Kopiere zuerst die Antwort, die dir dein Mitspieler geschickt hat.",
            { IsAnswer: false } => "Das ist eine Einladung, keine Antwort. Deine Einladung fügt dein Mitspieler bei sich ein. Sein Spiel zeigt ihm dann die Antwort für dich.",
            _ => "",
        };
        if (_hasKnocked) _line!.Knock(answer!.EndPoints);
    }

    private void Report(double delta)
    {
        var host = _session as HostSession;
        var client = _session as ClientSession;
        // Once the match is decided nobody waits for anybody. Who is gone then has simply gone home.
        var isDecided = _session!.Current.Operation is { Winner: >= 0 };
        if (isDecided)
        {
            _status.Say("");
        }
        else if (host?.State == HostState.WaitingForPlayers && _line is not null)
        {
            _untilNotice -= delta;
            if (_untilNotice <= 0) (_hostNotice, _untilNotice) = (NetStatus.ExplainHost(_router, _line, host.Missing), 1);
            var places = host.Places;
            // Whoever joins next starts with a clean slate, also while the match still waits for more.
            if (places.People.Sum() > _peopleSeen) (_hasKnocked, _answerNote) = (false, "");
            _peopleSeen = places.People.Sum();
            var note = !_hasKnocked ? _answerNote
                : _line.IsKnocking ? "Antwort angenommen. Verbinde mit deinem Mitspieler …"
                : NetStatus.AdviseHost(_launch.Port);
            if (_launch.IsPairs && places.Free == 0)
            {
                _status.Say("Alle sind da.", NetStatus.Tell(places, host.Player), alone: (NetStatus.GoOn(hasBegun: host.Current.Tick > 0), () => host.PlaysAlone = true));
            }
            else
            {
                var details = _launch.IsPairs ? Words.Of($"{_hostNotice.Details}\n\n{NetStatus.Tell(places, host.Player)}") : _hostNotice.Details;
                _status.Say(NetStatus.Waiting(host.Missing), note.Length == 0 ? details : Words.Of($"{details}\n\n{note}"), _hostNotice.Invite,
                    _hostNotice.TakesAnswer ? ("Antwort einfügen", TakeAnswer) : null,
                    // Against the computer nobody has to wait for the other one, and two against two places may stay free.
                    _launch.IsPairs ? (NetStatus.GoOn(hasBegun: host.Current.Tick > 0), () => host.PlaysAlone = true)
                    : _launch.IsTogether ? (NetStatus.GoOnAlone(hasBegun: host.Current.Tick > 0), () => host.PlaysAlone = true) : null);
            }
        }
        else if (host is not null)
        {
            // Whoever joins next starts with a clean slate.
            (_hasKnocked, _answerNote, _peopleSeen) = (false, "", host.Places.People.Sum());
            _status.Say("");
        }
        else if (client?.State == ClientState.Rejoining)
        {
            _status.Say("Die Verbindung ist abgebrochen.", "Das Spiel versucht, wieder beizutreten. Die Partie hält solange an.\nÜber das Menü (Esc) kommst du zurück zum Hauptmenü.");
        }
        else if (client?.State == ClientState.Lost)
        {
            var advice = NetStatus.Advise(client.Problem, _launch.Invite is not null);
            _status.Say(NetStatus.Explain(client.Problem), advice.Length == 0
                ? "Über das Menü (Esc) kommst du zurück zum Hauptmenü."
                : Words.Of($"{advice}\nÜber das Menü (Esc) kommst du zurück zum Hauptmenü."));
        }
        else if (client is { State: ClientState.Joined, Places: { IsOfMany: true, IsRunning: false } waiting })
        {
            // Among several the host decides when it begins, and it holds when someone goes missing.
            var withHost = client.Player == 0 ? "Du spielst mit dem Host zusammen." : "Du spielst gegen den Host.";
            if (client.Current.Tick == 0)
                _status.Say("Der Host hat die Partie noch nicht begonnen.", Words.Of($"{withHost}\n{NetStatus.Tell(waiting, client.Player)}"),
                    changeSide: client.CanChangeSide ? client.ChangeSide : null);
            else
                _status.Say("Die Partie hält an.", Words.Of($"Der Host wartet auf einen Mitspieler.\n{NetStatus.Tell(waiting, client.Player)}"));
        }
        else
        {
            _status.Say("");
        }
        ReportLead();
        // Who went on alone gets the other player back with the same invitation.
        _status.OfferInvite(!isDecided && host is { State: HostState.Running, PlaysAlone: true, Places.Free: > 0 } ? () => host.PlaysAlone = false : null);
        if (host is not null) _status.Report(_launch.IsPairs ? NetStatus.Role("Host", host.Places, host.Player) : "Host", host.RoundTripMs, host.Received, host.Sent);
        if (client is not null)
            _status.Report(client.Places is { IsOfMany: true } many ? NetStatus.Role("Mitspieler", many, client.Player) : "Mitspieler", client.RoundTripMs, client.Received, client.Sent);

        // A test without clicks: two against two the host begins after a while with whoever has come.
        if (_launch is { IsDemo: true, IsPairs: true } && host is { State: HostState.WaitingForPlayers, Current.Tick: 0 } && (_waitedFor += delta) > DemoWait) host.PlaysAlone = true;
        var isRunning = host?.State == HostState.Running || client is { State: ClientState.Joined, Places: null or { IsRunning: true } };
        if (_launch.IsDemo && !_demoSent && isRunning)
        {
            _demoSent = true;
            var session = _session!;
            int[] squads = [.. session.Current.Squads.Where(squad => squad.Player == session.Player).Select(squad => squad.Id)];
            var target = new SimVector(session.Map.Width / 2f + (session.Player == 0 ? -8 : 8), session.Map.Depth / 2f);
            session.Send(new MoveCommand(squads, new Order(target, null, Formation.Line, Approach.Fast)));
        }

        if (isRunning) _runningFor += delta;
        if (_launch.RematchAfter > 0 && _runningFor > _launch.RematchAfter && _session is IRematch { WantsRematch: false } again) again.AskForRematch();
        if (_launch.PlaysOn && _session is IPlayOn { CanPlayOn: true, WantsToPlayOn: false } on) on.AskToPlayOn();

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

    /// <summary>Says below the clock which squads have changed hands between the two who lead a side together.</summary>
    private void ReportLead()
    {
        if (_session is not ISharedLead lead || _hud is null) return;
        var now = _session.Current;
        int[] own = [.. now.Squads.Where(squad => squad.Player == _session.Player).Select(squad => squad.Id)];
        // The word about who leads what can arrive before the first picture of the match, and nothing is shared out before its first step.
        if (own.Length == 0 || now.Tick == 0) return;
        HashSet<int>? led = lead.IsShared ? [.. own.Where(lead.Leads)] : null;
        // At the first sharing out every squad is named, later only those that were there before.
        var (before, known) = (_led, _led is null ? [.. own] : _ownSquads);
        (_led, _ownSquads) = (led, [.. own]);
        if (led is null)
        {
            if (before is not null) _hud.Tell("Du führst wieder alle Trupps.");
            return;
        }
        // A squad that has just arrived was announced by the operation already.
        var names = CallSigns.Of(now, _session.Player);
        string Names(IEnumerable<int> squads) => string.Join(", ", squads.Where(known.Contains).Order().Select(squad => names.GetValueOrDefault(squad, "")).Where(name => name.Length > 0));
        var gained = Names(before is null ? led : led.Except(before));
        var lost = Names(before is null ? own.Except(led) : before.Except(led));
        if (gained.Length > 0) _hud.Tell(Words.Of($"Du führst jetzt: {gained}."));
        if (lost.Length == 0) return;
        // By his name, if he has given one.
        var partner = _session is ITeamTalk talk ? talk.Members.FirstOrDefault(member => member.Side == talk.Self.Side && member.Seat != talk.Self.Seat) : null;
        _hud.Tell(partner is { Name.Length: > 0 } ? Words.Of($"{partner.Name} führt jetzt: {lost}.") : Words.Of($"Dein Mitspieler führt jetzt: {lost}."));
    }

    /// <summary>Both players wanted another match and the session has begun it. Everything that shows a match is made anew for it.</summary>
    private void BeginAnew()
    {
        _carried = new Handover(_session!, _line, _router);
        _isHandedOn = true;
        GetTree().ReloadCurrentScene();
    }

    private ITransport Line(ITransport transport) =>
        _launch.LagMs > 0 ? new LaggyTransport(transport, _launch.Line) : transport;
}
