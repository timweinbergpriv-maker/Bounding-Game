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
/// "-- --mode=battle --at=60 --view=100,100,40,0 --shot=file.png" or with "--measure" instead of the picture. The
/// own squads then advance on the village (not with "--stay"), and after that many seconds of the match the camera shows
/// x, z, distance and yaw. The view "fight,40,0" looks at the last shots. With enemy,
/// climbing, crawling, fallen, throwing, dragging, treating, flanking, smoke, blast, indoors, scout or strike instead of fight the match goes on until there is one.
/// Carrying lets shells fall beside riflemen until two men carry one of them on a stretcher, which needs an aid station; medics looks at medics, tent at the aid station, launcher at an own man with rockets, mortar and marksman likewise.
/// Piloting looks after the order for an own man with a drone, jamming for one whose jammer is on, gesture for an enemy who does something with his hands, dodging for somebody running from a grenade, building for engineers at work in an operation, airgun for a vehicle that fires at a drone.
/// "--vehicles=Tank" shows one kind of vehicle from several sides and as a wreck, with "--drive" on the move, with "--board" men get in and out, "--poses=reload" six moments of one movement side by side, with "--slow=0.02" also of a shot: "--poses=fire";
/// "--runs" lets the match go on while pictures are taken;
/// "--slow=0.1" lets everything that moves move that much slower, to catch a short moment;
/// "--burst" shows a hand grenade going off at four moments side by side, "--rockets" a rocket on its way; "--open" takes the top off every house.
/// "--select=0,2" selects squads by their place in the list, "--order=100,80" then sends them there or,
/// with "--deed=Storm", has them do that there, or with "--dig=Trench" build that there, along a line with "--order=30,110,40,114"; "--near" counts from the
/// first man of the squads, and the view "works,12,0" looks at what they have built, "selected,12,0" at their heavy weapon after the order; "--then=40" lets the match go on
/// for so many seconds after the order. "--press=Space,V" holds keys down. "--frames=10" takes the picture sooner, for a slow computer.
/// "--shells=100,80/104,80" lets heavy shells land there after the order, two seconds before the picture or "--after=6"; with "--near" and no order they count from the first man of the selected squads.
/// "--chart=100,100,1" shows the map at x, z and zoom instead of the 3D view.
/// "--do=key:L,click:800:400,drag:700:300:900:500,rclick:800:400,rhold:800:400,double:800:400,move:10:10" plays keys and the mouse,
/// one step per frame before the picture, to try what the player would do by hand. "lhold" pulls the left button and does not let go,
/// "corner" pulls it and lets go with Shift, as for a bend in what is to be built.
/// "--card=760,200,80,40" opens the order card for the selected squads at that point of the screen, for that place on the ground.
/// "--mission=HoldLine,60,60,70,110" sets up a mission instead of the advance: a line through the points, or
/// "SecureArea,x,z,radius" and "Attack,x,z,radius". Several are separated by a semicolon.
/// Without "--mode=battle" it is an operation, as in the game, and the squads stay at the base instead. "--build=Barracks,Armoury" has the
/// engineers build these near the base, "--recruit=Rifle,Rifle" sends for squads as soon as their building stands,
/// "--place=Armoury" begins to place a building under the mouse, and "--then=20" lets the match go on for that many seconds after the order.
/// "--aim=Explosive" begins to aim the artillery under the mouse, "--fire=100,80,20" has it fire there and lets 20 seconds go by, "--fire=100,80,30,Flare" does the same with flares.
/// "--again=3" gives the order again after so many seconds, over and over.
/// "--later=14,Dismount,30,118" gives the squads one more deed after so many seconds.
/// "--follow" keeps the camera on the man that the view has found.
/// "--add=0,Carrier,60,60,0;1,Rifle,120,60,180" puts more squads on the map: player, kind, place and facing in degrees.
/// "--script=2,1,3,Board,90,60/12,1,3,Dismount,90,60" gives orders to either side: second, player, place of the squad in the army of that player, a deed, Move, Shell or "Dig:Trench" (with a second place for the end of the line), and where. "outpost" instead of the place means the side's first outpost, as soon as it stands.
/// "--window=60,40" lets the nearest window burst, "--close=3" keeps fine detail three times as far.
/// "--barrage=100,90,15" lets a heavy shell land within 15 m of the place every second while "--measure" runs.
/// "--alone" leaves the enemy without orders.
/// "--lesson=tutorial_camera" shows a lesson of the tutorial or a mission, "--step=turn" at that step. Nobody marches off there by himself.
/// </summary>
public partial class Inspection(IGameSession session, CameraRig camera, BattleViews views, ArmyView army, Dictionary<string, string> wishes) : Node
{
    private const double WarmUp = 2;
    private const double Measured = 8;

    private readonly Queue<Vector3> _lastShots = new();
    private readonly Dictionary<int, int> _firedAt = [];
    private readonly List<double> _times = [];
    private readonly System.Diagnostics.Stopwatch _watch = new();
    private double _code, _drawing, _card;
    private bool _isWeighing;
    private readonly Queue<InputEvent> _steps = new();
    private double _clock;
    private int _frames;
    private readonly List<(SoldierRig Rig, Ragdoll Doll)> _limp = [];
    private readonly List<(SoldierRig Rig, Vector3 Place)> _scenes = [];
    private float _sceneTime;
    private int? _scene;
    private readonly LivingBody _living = new(3);

    /// <summary>Nobody leads the enemy, so that what is to be seen can go on undisturbed.</summary>
    public static bool IsAlone => OS.GetCmdlineUserArgs().Contains("--alone");

    /// <summary>The orders of "--script", as an opponent who gives them to both sides.</summary>
    public static IEnumerable<IBot> Staging()
    {
        const string wish = "--script=";
        return OS.GetCmdlineUserArgs().Where(argument => argument.StartsWith(wish, StringComparison.Ordinal)).SelectMany(argument => new[] { new Stage(0, argument[wish.Length..]), new Stage(1, argument[wish.Length..]) });
    }

    private sealed class Stage(int player, string script) : IBot
    {
        private readonly Queue<string[]> _left = new(script.Split('/').Select(line => line.Split(',')).Where(line => Number(line[1]) == player));

        public int Player => player;

        public IEnumerable<Command> Think(Snapshot snapshot)
        {
            while (_left.TryPeek(out var line) && snapshot.Tick >= Number(line[0]) * Simulation.TicksPerSecond)
            {
                // "outpost" instead of a place waits for the first outpost of that side and means its middle.
                var outposts = snapshot.Operation?.Structures.Where(structure => structure is { Kind: StructureKind.Outpost, Built: >= 1 } && structure.Player == player).ToArray() ?? [];
                if (line[4] == "outpost" && outposts.Length == 0) break;
                _left.Dequeue();
                // A place below zero counts from the end of the army, where the squads of "--add" stand.
                var army = snapshot.Squads.Where(squad => squad.Player == player).ToArray();
                int[] squads = [army[((int)Number(line[2]) + army.Length) % army.Length].Id];
                var place = line[4] == "outpost" ? OperationText.Middle(outposts[0]) : new SimVector(Number(line[4]), Number(line[5]));
                yield return line[3] switch
                {
                    "Move" => new MoveCommand(squads, new Order(place)),
                    "Shell" => new TrialShellCommand(place),
                    var dig when dig.StartsWith("Dig:", StringComparison.Ordinal) => new FortifyCommand(squads, Enum.Parse<WorkKind>(dig[4..]), place, line.Length > 7 ? new SimVector(Number(line[6]), Number(line[7])) : place),
                    _ => new ActCommand(squads, Enum.Parse<Deed>(line[3]), place),
                };
            }
        }
    }

    /// <summary>Squads that are only there to be looked at.</summary>
    public static void AddSquads(Simulation simulation)
    {
        const string wish = "--add=";
        if (OS.GetCmdlineUserArgs().FirstOrDefault(argument => argument.StartsWith(wish, StringComparison.Ordinal)) is not { } wished) return;
        foreach (var parts in wished[wish.Length..].Split(';').Select(squad => squad.Split(',')))
        {
            float Number(int part) => float.Parse(parts[part], CultureInfo.InvariantCulture);
            simulation.AddSquad((int)Number(0), Enum.Parse<SquadType>(parts[1]), new SimVector(Number(2), Number(3)), Mathf.DegToRad(Number(4)));
        }
    }

    /// <summary>How many times farther than usual fine detail is wanted.</summary>
    public static float Closeness => OS.GetCmdlineUserArgs().FirstOrDefault(argument => argument.StartsWith("--close=", StringComparison.Ordinal)) is { } wish ? Number(wish[8..]) : 1;

    /// <summary>True when the game was started to take pictures or to measure.</summary>
    public static bool IsWanted => OS.GetCmdlineUserArgs().Any(argument => argument.StartsWith("--shot", StringComparison.Ordinal) || argument.StartsWith("--measure", StringComparison.Ordinal));

    public static Inspection? FromCommandLine(IGameSession session, CameraRig camera, BattleViews views, ArmyView army)
    {
        var wishes = OS.GetCmdlineUserArgs().Where(argument => argument.StartsWith("--", StringComparison.Ordinal))
            .Select(argument => argument.Split('=', 2)).ToDictionary(parts => parts[0], parts => parts.Length > 1 ? parts[1] : "");
        return wishes.ContainsKey("--shot") || wishes.ContainsKey("--measure") ? new Inspection(session, camera, views, army, wishes) : null;
    }

    /// <summary>For a picture the match stands still at the wanted moment.</summary>
    public bool HoldsMatch => !wishes.ContainsKey("--runs") && (wishes.ContainsKey("--shot"));

    public override void _Ready()
    {
        session.Ticked += Remember;
        // Without the title screen nobody has asked for the language yet.
        if (Language.IsOnTrial) Language.Apply(GetWindow(), 0);
        int[] own = [.. session.Current.Squads.Where(squad => squad.Player == session.Player).Select(squad => squad.Id)];
        var missionKey = 0;
        foreach (var wish in wishes.GetValueOrDefault("--mission", "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = wish.Split(',');
            var kind = Enum.Parse<MissionKind>(parts[0]);
            var values = parts.Skip(1).Select(number => float.Parse(number, CultureInfo.InvariantCulture)).ToArray();
            var isLine = kind == MissionKind.HoldLine;
            SimVector[] points = [.. Enumerable.Range(0, isLine ? values.Length / 2 : 1).Select(i => new SimVector(values[2 * i], values[2 * i + 1]))];
            session.Send(new SetMissionCommand([], ++missionKey, kind, points, isLine || values.Length < 3 ? 0 : values[2]));
        }
        var script = (session as LocalSession)?.Script;
        while (script is not null && wishes.TryGetValue("--step", out var step) && script.Outcome == Outcome.Open && script.Step.Id != step) script.GoOn();
        var staysPut = script is not null || session.Current.Operation is not null || wishes.ContainsKey("--mission") || wishes.ContainsKey("--stay");
        for (var i = 0; i < own.Length && !staysPut; i++)
            session.Send(new MoveCommand([own[i]], new Order(new SimVector(66 + i % 3 * 7, 70 + i * 6), 0, Formation.Wedge, Approach.Fast)));
        var toBuild = new Queue<StructureKind>(Wished<StructureKind>("--build"));
        var toRecruit = Wished<SquadType>("--recruit").ToList();
        var until = double.Parse(wishes.GetValueOrDefault("--at", "0"), CultureInfo.InvariantCulture);
        var started = Time.GetTicksMsec();
        for (var time = 0d; time < until; time += Simulation.TickSeconds)
        {
            if (session.Current.Operation is not null && session.Current.Tick % Simulation.TicksPerSecond == 0) Operate(toBuild, toRecruit);
            session.Advance(Simulation.TickSeconds);
            // The enemies of a mission come because its script sends them.
            if (script is { Scenario.Mission: not null }) script.Update(new PlayerView(), Simulation.TickSeconds);
        }
        GD.Print($"{until} s of the match took {(Time.GetTicksMsec() - started) / 1000d:0.0} s, {session.Current.Soldiers.Length} soldiers in view, "
            + $"the first own one at {session.Current.Soldiers.Where(soldier => soldier.Player == session.Player).Select(soldier => soldier.Position.ToString()).FirstOrDefault("nowhere")}");
        if (wishes.TryGetValue("--slow", out var slow)) Engine.TimeScale = double.Parse(slow, CultureInfo.InvariantCulture);
        if (wishes.ContainsKey("--measure"))
        {
            DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
            Engine.MaxFps = 0;
        }

        var view = wishes.GetValueOrDefault("--view", "fight,40,0").Split(',');
        var isPlace = char.IsAsciiDigit(view[0][0]);
        var numbers = view.Skip(isPlace ? 0 : 1).Select(number => float.Parse(number, CultureInfo.InvariantCulture)).ToArray();
        var focus = isPlace ? new Vector3(numbers[0], 0, numbers[1])
            : view[0] != "piloting" && WaitFor(view[0]) is { } place ? session.Map.ToWorld(place)
            : _lastShots.Count == 0 ? new Vector3(session.Map.Width, 0, session.Map.Depth) / 2
            : _lastShots.OrderBy(shot => shot.X).ElementAt(_lastShots.Count / 2);
        // "--view=start" leaves the camera where the match begins.
        if (view[0] != "start") camera.Show(focus, numbers[^2], numbers[^1]);

        // In an operation squads have joined by now.
        own = [.. session.Current.Squads.Where(squad => squad.Player == session.Player).Select(squad => squad.Id)];
        if (wishes.TryGetValue("--select", out var chosen)) army.Select(chosen.Split(',').Select(number => own[int.Parse(number, CultureInfo.InvariantCulture)]));
        if (wishes.TryGetValue("--chart", out var map)
            && map.Split(',').Select(number => float.Parse(number, CultureInfo.InvariantCulture)).ToArray() is [var x, var z, var zoom])
            views.OpenMap(new Vector2(x, z), zoom);
        foreach (var key in wishes.GetValueOrDefault("--press", "").Split(',', StringSplitOptions.RemoveEmptyEntries))
            Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = Enum.Parse<Key>(key), Keycode = Enum.Parse<Key>(key), Pressed = true });
        Plan(wishes.GetValueOrDefault("--do", ""));
        // What places buildings joins the scene after this node.
        if (wishes.TryGetValue("--place", out var placed)) Callable.From(() =>
        {
            GetParent().GetChildren().OfType<BuildPlacement>().FirstOrDefault()?.Start(Enum.Parse<StructureKind>(placed));
            GetViewport().WarpMouse(GetViewport().GetVisibleRect().Size * new Vector2(0.5f, 0.45f));
        }).CallDeferred();
        if (wishes.TryGetValue("--aim", out var fire)) Callable.From(() =>
        {
            GetParent().GetChildren().OfType<FirePlacement>().FirstOrDefault()?.Start(Enum.Parse<FireKind>(fire));
            GetViewport().WarpMouse(GetViewport().GetVisibleRect().Size * new Vector2(0.5f, 0.45f));
        }).CallDeferred();
        if (wishes.TryGetValue("--fire", out var call))
        {
            var parts = call.Split(',');
            var spot = parts.Take(3).Select(number => float.Parse(number, CultureInfo.InvariantCulture)).ToArray();
            session.Send(new FireSupportCommand(parts.Length > 3 ? Enum.Parse<FireKind>(parts[3]) : FireKind.Explosive, new SimVector(spot[0], spot[1])));
            for (var time = 0f; time < spot[2]; time += Simulation.TickSeconds) session.Advance(Simulation.TickSeconds);
        }
        // "--sky=Clear,Rain,0.5" shows the weather half way from one to the other.
        if (wishes.TryGetValue("--sky", out var sky) && sky.Split(',') is [var now, var next, var turned])
            session.Map.Show(new WeatherState(Enum.Parse<Weather>(now), Enum.Parse<Weather>(next), Number(turned)));
        if (wishes.ContainsKey("--open") && GetParent().GetChildren().OfType<OpenHouses>().FirstOrDefault() is { } houses) houses.OpensAll = true;
        if (wishes.TryGetValue("--poses", out var moment)) ShowPoses(focus, moment);
        if (wishes.TryGetValue("--vehicles", out var vehicles)) ShowVehicles(focus, Enum.Parse<VehicleKind>(vehicles));
        if (wishes.ContainsKey("--burst"))
        {
            float[] ages = [0.03f, 0.25f, 0.8f, 2.2f];
            for (var i = 0; i < ages.Length; i++)
            {
                var middle = focus with { X = focus.X + (i - 1.5f) * 6 };
                GetParent().GetChildren().OfType<GrenadeEffects>().FirstOrDefault()?.ShowAt(session.Map.ToWorld(middle.ToSim()), ages[i]);
            }
        }
        if (wishes.ContainsKey("--rockets") && GetParent().GetChildren().OfType<RocketEffects>().FirstOrDefault() is { } rockets)
        {
            float[] ages = [0.03f, 0.12f, 0.24f, 0.8f];
            for (var i = 0; i < ages.Length; i++)
            {
                var from = session.Map.ToWorld(new SimVector(focus.X - 14, focus.Z + (i - 1.5f) * 5)) + Vector3.Up * 1.3f;
                rockets.ShowAt(from, session.Map.ToWorld(new SimVector(focus.X + 21, focus.Z + (i - 1.5f) * 5)) + Vector3.Up, 0.25f, ages[i]);
            }
        }
        if (wishes.TryGetValue("--order", out var target))
        {
            var ordered = target.Split(',').Select(number => float.Parse(number, CultureInfo.InvariantCulture)).ToArray();
            if (wishes.ContainsKey("--near"))
            {
                var home = session.Current.Soldiers.First(soldier => army.Selected.Contains(soldier.SquadId)).Position;
                for (var i = 0; i < ordered.Length; i++) ordered[i] += i % 2 == 0 ? home.X : home.Y;
            }
            var there = new SimVector(ordered[0], ordered[1]);
            _order = wishes.TryGetValue("--deed", out var deed) ? new ActCommand([.. army.Selected], Enum.Parse<Deed>(deed), there)
                : wishes.TryGetValue("--dig", out var work) ? new FortifyCommand([.. army.Selected], Enum.Parse<WorkKind>(work), there, ordered.Length > 3 ? new SimVector(ordered[2], ordered[3]) : there)
                : new MoveCommand([.. army.Selected], new Order(there));
            session.Send(_order);
            var more = double.Parse(wishes.GetValueOrDefault("--then", "0"), CultureInfo.InvariantCulture);
            for (var time = 0d; time < more; time += Simulation.TickSeconds) session.Advance(Simulation.TickSeconds);
            if (view[0] == "piloting" && WaitFor(view[0]) is { } pilot) camera.Show(session.Map.ToWorld(pilot), numbers[^2], numbers[^1]);
            if (view[0] == "selected") camera.Show(session.Map.ToWorld(session.Current.Soldiers.Where(soldier => army.Selected.Contains(soldier.SquadId)).MaxBy(soldier => soldier.Gear)!.Position), numbers[^2], numbers[^1]);
            if (view[0] == "works" && session.Current.Works is [_, ..] works)
                camera.Show(session.Map.ToWorld(new SimVector((float)works.Average(work => work.X) + 0.5f, (float)works.Average(work => work.Z) + 0.5f)), numbers[^2], numbers[^1]);
        }
    }

    /// <summary>Only once the scene has been drawn, so that what is destroyed has been there to see.</summary>
    private void LandShells()
    {
        if (wishes.TryGetValue("--shells", out var shells))
        {
            // With "--near" and no order they count from the first man of the selected squads, to show losses.
            var from = wishes.ContainsKey("--near") && !wishes.ContainsKey("--order")
                ? session.Current.Soldiers.First(soldier => army.Selected.Contains(soldier.SquadId)).Position : default;
            foreach (var shell in shells.Split('/').Select(place => place.Split(',').Select(number => float.Parse(number, CultureInfo.InvariantCulture)).ToArray()))
                session.Send(new TrialShellCommand(new SimVector(shell[0] + from.X, shell[1] + from.Y)));
            // The match stands still for the picture, but its dust is to settle when a time is given.
            if (wishes.ContainsKey("--after")) Engine.TimeScale = 10;
            var pause = double.Parse(wishes.GetValueOrDefault("--after", "2"), CultureInfo.InvariantCulture);
            for (var time = 0d; time < pause; time += Simulation.TickSeconds) session.Advance(Simulation.TickSeconds);
        }
    }

    private int? _followed;
    private Command? _order;
    private double _sinceOrder;
    private VehicleModel? _boarded;
    private readonly List<(SoldierView Man, RampWalk? Walk)> _boarders = [];
    private float _boardTime;

    /// <summary>With "--board" five men get into a carrier, and a little later out of it again.</summary>
    private void BoardVehicle(float seconds)
    {
        if (_boarded is not { } model) return;
        const float inAt = 2, outAt = 10.5f, apart = 0.75f;
        var before = _boardTime;
        _boardTime += seconds;
        model.IsOpen = _boardTime is (> 0.5f and < 7.5f) or > 8.8f;
        for (var i = 0; i < _boarders.Count; i++)
        {
            var (man, walk) = _boarders[i];
            bool Passes(float moment) => before < moment && _boardTime >= moment;
            var waits = session.Map.ToWorld((model.Position + new Vector3(-6.4f - i * 0.9f, 0, i % 2 == 0 ? 0.5f : -0.5f)).ToSim());
            // After getting out they spread to both sides.
            var spread = Mathf.Clamp(_boardTime - outAt - i * apart - 1.1f, 0, 1.6f) * 3.2f;
            var outside = session.Map.ToWorld((model.Position + new Vector3(-5.6f - spread * 0.6f, 0, (i % 2 == 0 ? 1 : -1) * spread * 0.8f)).ToSim());
            if (Passes(inAt + i * apart)) walk = new RampWalk(model, goesIn: true, man.Position);
            if (Passes(outAt + i * apart))
            {
                walk = new RampWalk(model, goesIn: false, outside);
                model.Seated--;
            }
            var isOut = _boardTime > outAt + i * apart;
            var place = isOut ? outside : waits;
            var state = session.Current.Soldiers[0] with { Id = -1, Weapon = WeaponType.Rifle, Stance = Stance.Standing, Height = 1.75f, Activity = isOut && spread is > 0 and < 5 ? Activity.Running : Activity.Idle, Details = null, Gesture = Gesture.None };
            var facing = isOut ? Mathf.Atan2(i % 2 == 0 ? 0.8f : -0.8f, -0.6f) : 0;
            if (walk is not null)
            {
                if (walk.Step(seconds, outside))
                {
                    man.IsOnRamp = walk.IsOnRamp;
                    (place, facing) = (walk.Place, Mathf.Atan2(walk.Ahead.Z, walk.Ahead.X));
                    state = state with { Height = 1.1f, Activity = walk.IsMoving ? Activity.Running : Activity.Idle };
                }
                else
                {
                    if (!isOut) model.Seated++;
                    walk = null;
                }
            }
            _boarders[i] = (man, walk);
            man.Visible = walk is { IsHidden: false } || isOut && walk is null || _boardTime < inAt + i * apart;
            if (man.Visible) man.Show(place, facing, state, 0, seconds, 0);
        }
    }

    private (VehicleModel Model, VehicleKind Kind, Vector3 Start)? _driven;
    private float _way, _heading, _driveTime;

    /// <summary>With "--drive" one vehicle drives a bend, stops, fires, is hit and burns out, all within twenty seconds.</summary>
    private void DriveVehicles(float seconds)
    {
        if (_driven is not var (model, kind, start)) return;
        var before = _driveTime;
        _driveTime += seconds;
        bool Passes(float moment) => before < moment && _driveTime >= moment;

        var speed = 6 * Mathf.SmoothStep(0, 1.5f, _driveTime) * (1 - Mathf.SmoothStep(5, 6.2f, _driveTime));
        var bend = _driveTime is > 2 and < 4.5f ? -0.25f : 0;
        (_way, _heading) = (_way + speed * seconds, _heading + bend * seconds);
        if (before == 0) model.Position = session.Map.ToWorld(start.ToSim());
        var ahead = new Vector3(Mathf.Cos(_heading), 0, -Mathf.Sin(_heading));
        model.Position = session.Map.ToWorld((model.Position + ahead * speed * seconds).ToSim());
        model.Rotation = new Vector3(0, _heading, 0);
        model.Drive((speed - bend * 1.4f) * seconds, (speed + bend * 1.4f) * seconds, bend * 1.1f);
        model.Aim(0.9f * Mathf.SmoothStep(5.5f, 7.5f, _driveTime), 0.07f * Mathf.SmoothStep(7, 7.8f, _driveTime));
        foreach (var moment in kind == VehicleKind.Tank ? new[] { 8.2f, 10 } : []) if (Passes(moment)) model.Fire();
        if (kind == VehicleKind.Carrier && _driveTime is > 8.2f and < 10.8f && Mathf.PosMod(_driveTime, 0.9f) < 0.5f && Mathf.PosMod(_driveTime, 0.1f) < seconds)
        {
            model.Fire();
            GetParent().GetChildren().OfType<FireEffects>().FirstOrDefault()?.ShowShot(model.Muzzle.GlobalPosition, model.Muzzle.GlobalPosition + model.Muzzle.GlobalBasis.X.Normalized() * 90);
        }
        if (kind == VehicleKind.FightingVehicle && _driveTime is > 8.2f and < 11.2f && Mathf.PosMod(_driveTime, 1.6f) < 1.2f && Mathf.PosMod(_driveTime, 0.3f) < seconds) model.Fire();
        if (kind == VehicleKind.AntiAir) model.Aim(0.9f * Mathf.SmoothStep(5.5f, 7.5f, _driveTime), 0.6f * Mathf.SmoothStep(7, 7.8f, _driveTime));
        model.IsOpen = model.HasRamp && _driveTime is > 6 and < 11.5f;
        if (Passes(11.5f)) model.Damage = 0.8f;
        if (Passes(11.5f) || Passes(14.5f)) GetParent().GetChildren().OfType<GrenadeEffects>().FirstOrDefault()?.ShowAt(model.Position + Vector3.Up, 0);
        if (Passes(14.55f)) model.BurnOut();
        var numbers = wishes["--view"].Split(',').Select(number => float.Parse(number, CultureInfo.InvariantCulture)).ToArray();
        camera.Show(model.Position + ahead * (kind == VehicleKind.Tank ? 2 : -1), numbers[2], Mathf.DegToRad(numbers[3]));
    }

    /// <summary>One kind of vehicle four times: its own side from the front and from behind with an open ramp, the enemy's, and a wreck. A man beside them shows how large they are.</summary>
    private void ShowVehicles(Vector3 focus, VehicleKind kind)
    {
        if (wishes.ContainsKey("--drive"))
        {
            _driven = (new VehicleModel(kind, isOwn: true), kind, focus);
            GetParent().AddChild(_driven.Value.Model);
            return;
        }
        if (wishes.ContainsKey("--board"))
        {
            _boarded = new VehicleModel(kind, isOwn: true) { Seated = 3 };
            GetParent().AddChild(_boarded);
            // The camera looks at the ramp.
            _boarded.Position = session.Map.ToWorld((focus with { X = focus.X + 4.5f }).ToSim());
            for (var i = 0; i < 5; i++)
            {
                var boarder = new SoldierView(i, SquadType.Rifle, WeaponType.Rifle, GearType.None, WorldMaterials.Uniform(new Color("54553f")), new StandardMaterial3D(), new StandardMaterial3D());
                GetParent().AddChild(boarder);
                _boarders.Add((boarder, null));
            }
            return;
        }
        for (var i = 0; i < 4; i++)
        {
            var model = new VehicleModel(kind, isOwn: i != 2) { IsOpen = i == 1 };
            GetParent().AddChild(model);
            model.Position = session.Map.ToWorld((focus with { X = focus.X + (i - 1.5f) * 5.5f }).ToSim());
            model.RotationDegrees = new Vector3(0, i switch { 0 => -60, 1 => 125, 2 => -100, _ => -50 }, 0);
            model.Aim(i switch { 0 => 0.3f, 1 => -0.5f, _ => 0 }, 0.06f);
            if (i == 3) model.BurnOut();
        }
        var man = new SoldierRig(WeaponModel.Rifle, WorldMaterials.Uniform(new Color("54553f")));
        GetParent().AddChild(man);
        man.Position = session.Map.ToWorld((focus with { X = focus.X - 5.5f, Z = focus.Z + 3.4f }).ToSim());
        man.Take(BodyPose.Aim);
    }

    private readonly List<SoldierRig> _actors = [];
    private double _time;

    /// <summary>Six moments of one movement side by side, or with "all" six movements that go on and on.</summary>
    private void ShowPoses(Vector3 focus, string name)
    {
        for (var i = 0; i < 6; i++)
        {
            var share = i / 5f;
            var rig = new SoldierRig(name.StartsWith("belt", StringComparison.Ordinal) ? WeaponModel.MachineGun : WeaponModel.Rifle, WorldMaterials.Uniform(new Color("54553f")));
            GetParent().AddChild(rig);
            rig.Position = session.Map.ToWorld((focus with { X = focus.X + (i - 2.5f) * 1.5f }).ToSim());
            rig.RotationDegrees = new Vector3(0, 60, 0);
            if (name == "drag" && i % 2 == 1)
            {
                // Behind the man before him in the row, as the simulation and the view place him.
                rig.Position = session.Map.ToWorld((focus with { X = focus.X + (i - 3.5f) * 1.5f }).ToSim()) - rig.Basis.Z * 1.15f;
                rig.RotationDegrees = new Vector3(0, 240, 0);
            }
            if (name == "all") _actors.Add(rig);
            if (name.StartsWith("scene", StringComparison.Ordinal))
            {
                // "scene3" shows only the fourth of them.
                if (name != "scenes" && i > 0)
                {
                    rig.Hide();
                    continue;
                }
                _scene = name == "scenes" ? null : int.Parse(name[5..], CultureInfo.InvariantCulture);
                if (_scene is not null) rig.Position = session.Map.ToWorld(focus.ToSim());
                _scenes.Add((rig, rig.Position));
                continue;
            }
            if (name == "dolls")
            {
                // From standing, kneeling and running, away from the camera, with more and more force.
                rig.Take(i % 3 == 0 ? BodyPose.Aim : i % 3 == 1 ? BodyPose.KneelingAim : BodyPose.Running(0.2f, 0));
                var way = rig.Basis * (i % 2 == 0 ? Vector3.Back : Vector3.Forward);
                var force = i * 0.5f;
                Callable.From(() =>
                {
                    if (army.Dolls.Begin(rig, null, 0, way * (0.6f + 0.9f * force) + Vector3.Up * (1.2f + 1.7f * force), Vector3.Up.Cross(way) * (0.6f + 1.8f * force), rig.GlobalPosition + way * force) is { } doll) _limp.Add((rig, doll));
                }).CallDeferred();
                continue;
            }
            if (name == "stretcher") rig = ShowStretcher(focus, i, rig);
            if (name == "drones")
            {
                // One lies on its side to show its belly.
                var drone = new DroneModel(isStrike: i % 2 == 1) { Position = rig.Position + new Vector3(0, 1.2f, 0), RotationDegrees = new Vector3(i < 2 ? 0 : i < 4 ? 70 : -35, 50, 0) };
                GetParent().AddChild(drone);
                rig.Hide();
            }
            if (name == "fire" && GetParent().GetChildren().OfType<FireEffects>().FirstOrDefault() is { } fire)
            {
                Callable.From(() => fire.ShowShot(rig.Muzzle, rig.Muzzle + new Vector3(Mathf.Sin(Mathf.Pi / 3), 0, Mathf.Cos(Mathf.Pi / 3)) * 60)).CallDeferred();
            }
            rig.Take(name switch
            {
                "reload" => BodyPose.Reloading(BodyPose.KneelingAim, 0.05f + share * 0.8f, false),
                "reloadprone" => BodyPose.Reloading(BodyPose.ProneAim, 0.05f + share * 0.8f, true),
                "belt" => BodyPose.ReloadingBelt(BodyPose.KneelingAim, i switch { 0 => 0.08f, 1 => 0.28f, 2 => 0.42f, 3 => 0.62f, 4 => 0.82f, _ => 0.89f }, false),
                "beltprone" => BodyPose.ReloadingBelt(BodyPose.ProneAim, i switch { 0 => 0.08f, 1 => 0.28f, 2 => 0.42f, 3 => 0.62f, 4 => 0.82f, _ => 0.89f }, true),
                "mine" => BodyPose.LayingMine(i switch { 0 => 0.03f, 1 => 0.08f, 2 => 0.44f, 3 => 0.5f, 4 => 0.6f, _ => 0.9f }, isLarge: true),
                "wire" => BodyPose.Wiring(i switch { 0 => 0.1f, 1 => 0.25f, 2 => 0.42f, 3 => 0.54f, 4 => 0.7f, _ => 0.735f }),
                "refill" => BodyPose.Refilling(i switch { 0 or 1 => 0.3f, 2 => 0.38f, 3 => 0.55f, 4 => 0.75f, _ => 0.1f }, i == 0 ? 0.4f : 1, false),
                "refillprone" => BodyPose.Refilling(i switch { 0 or 1 => 0.3f, 2 => 0.38f, 3 => 0.55f, 4 => 0.75f, _ => 0.1f }, i == 0 ? 0.4f : 1, true),
                "throwprone" => BodyPose.ThrowingProne(i switch { 0 => 0.15f, 1 => 0.35f, 2 => 0.55f, 3 => 0.62f, 4 => 0.74f, _ => 0.88f }),
                "drag" => i % 2 == 0 ? BodyPose.Dragging(share) : BodyPose.Dragged(share),
                "build" => BodyPose.Hammering(share * 0.75f, isKneeling: i > 3),
                "stretcher" => i switch { < 2 => BodyPose.Carrying(0.15f), 2 or 5 => BodyPose.OnStretcher, _ => BodyPose.Bandaging(0.3f) },
                "launch" => BodyPose.Launching(share),
                "rocket" => i < 3 ? BodyPose.Shouldering(i == 1 ? BodyPose.KneelingAim : BodyPose.Aim, i / 2f) : i == 3 ? BodyPose.AimingRocket(BodyPose.KneelingAim) : BodyPose.LoadingRocket(BodyPose.KneelingAim, i == 4 ? 0.45f : 0.62f),
                "rocketprone" => BodyPose.LoadingRocketProne(share),
                "mortar" => BodyPose.SettingUpMortar(i switch { 0 => 0.05f, 1 => 0.18f, 2 => 0.36f, 3 => 0.44f, 4 => 0.6f, _ => 0.85f }),
                "bombs" => BodyPose.DroppingBombs(i switch { 0 => 0.02f, 1 => 0.2f, 2 => 0.45f, 3 => 0.6f, 4 => 0.74f, _ => 1 }),
                "steer" => i < 2 ? BodyPose.Steering(share) : i < 4 ? BodyPose.Jamming(share) : BodyPose.JammingProne(share),
                "door" => BodyPose.AtDoor(isKneeling: i % 2 == 1),
                "clear" => BodyPose.Clearing(share, share * 2 - 1),
                "stack" => BodyPose.Stacking(0.05f + share * 0.8f),
                "dig" => BodyPose.Digging(share * 0.85f),
                "aid" => BodyPose.SelfAid(share),
                "fall" => BodyPose.Falling(false, share),
                "fallback" => BodyPose.Falling(true, share),
                "run" => BodyPose.Running(share, 0),
                "aimup" => (i < 3 ? BodyPose.Aim : BodyPose.KneelingAim).AimedAt(-30 + i % 3 * 30),
                "dive" => share < 0.5f ? BodyPose.Blend(BodyPose.Moving(0.1f, true), BodyPose.Diving, share * 2) : BodyPose.Blend(BodyPose.Diving, BodyPose.ProneAim, share * 2 - 1),
                "vault" => BodyPose.Vaulting(share),
                "blown" => BodyPose.Thrown(true, Mathf.Min(1, share * 1.5f), Mathf.Max(0, share * 3 - 2)),
                "riseface" => BodyPose.Rising(share, onlyToHisKnees: false),
                "riseback" => BodyPose.Rising(share, onlyToHisKnees: true),
                "riseknee" => BodyPose.Aim.Struck(share),
                "creep" => BodyPose.Clearing(share, 0).Stepping(i < 2 ? Moves.Creep : i < 4 ? Moves.CreepAside : Moves.BackAway, i * 0.55f, 1),
                "march" => BodyPose.Marching(share * 6, i),
                "cover" => BodyPose.TakingCover(share * BodyPose.CoverSeconds),
                "signal" => BodyPose.Signalling(share * 2.4f),
                "nod" => BodyPose.Nodding(share * 0.8f),
                "setoff" => BodyPose.SettingOff(share * 1.1f),
                "slide" => BodyPose.SlidingToKnee(0.4f + share * 1.2f),
                "edge" => i switch { 0 => BodyPose.KneelingAim, 1 => BodyPose.Aim, 2 => BodyPose.Rested(0.9f), 3 => BodyPose.Rested(1.4f), 4 => BodyPose.Squatting, _ => BodyPose.Ready.Tucked(1, isHigh: true) },
                "throw" => BodyPose.Throwing(share),
                "fire" => BodyPose.Aim,
                _ => BodyPose.Resting,
            });
        }
    }

    /// <summary>One stretcher in the hands of two men, and one on the ground with two men beside it.</summary>
    private SoldierRig ShowStretcher(Vector3 focus, int number, SoldierRig rig)
    {
        var isCarried = number < 3;
        var middle = session.Map.ToWorld((focus with { X = focus.X + (isCarried ? -1.5f : 1.5f) }).ToSim());
        var lift = Vector3.Up * (isCarried ? StretcherModel.CarriedHeight : 0);
        if (number is 2 or 5) GetParent().AddChild(new StretcherModel { Position = middle + lift, HasPatient = true });
        rig.Position = middle + number switch
        {
            0 => new Vector3(StretcherModel.Length / 2, 0, 0),
            1 => new Vector3(-StretcherModel.Length / 2, 0, 0),
            3 => new Vector3(-0.4f, 0, -0.8f),
            4 => new Vector3(0.4f, 0, 0.8f),
            _ => lift + Vector3.Up * StretcherModel.CanvasHeight,
        };
        rig.RotationDegrees = new Vector3(0, number switch { 3 => 0, 4 => 180, _ => 90 }, 0);
        if (number == 3) rig.Wear(StretcherModel.OnBack);
        rig.HasPack = number is not (2 or 5);
        return rig;
    }

    /// <summary>The movements of the intro, one man for each, over and over.</summary>
    private void PlayScenes(float seconds)
    {
        if (_scenes.Count == 0) return;
        _sceneTime += seconds;
        var time = _sceneTime % 4;
        for (var i = 0; i < _scenes.Count; i++)
        {
            var (rig, place) = _scenes[i];
            var (pose, way) = (_scene ?? i) switch
            {
                0 => (BodyPose.Marching(time, 2), BodyPose.MarchWay(time)),
                1 => (BodyPose.TakingCover(time), BodyPose.CoverWay(time)),
                2 => (BodyPose.Signalling(time), 0),
                3 => (BodyPose.Nodding(Mathf.Max(0, time - 1.9f)), 0),
                4 => (BodyPose.SettingOff(time), BodyPose.SetOffWay(time)),
                6 => (BodyPose.KneelThrowing(_sceneTime % 6), 0),
                7 => (BodyPose.Rested(0.9f), 0),
                8 => (BodyPose.Signalling(time), 0),
                9 => (BodyPose.Ready, 0),
                10 => (BodyPose.KneelingAim, 0),
                _ => (BodyPose.SlidingToKnee(time), BodyPose.SlideWay(time)),
            };
            rig.Position = place + rig.Basis.Z.Normalized() * (way - ((_scene ?? i) is 2 or 3 or > 5 ? 0 : 2.5f));
            if (_scene > 5)
            {
                // Bursts of three.
                if (_scene == 7 && (_sceneTime % 1.6f) is var burst && burst < 0.31f && (int)(burst / 0.1f) != (int)((burst - seconds) / 0.1f)) _living.Shoot();
                if (!wishes.ContainsKey("--still")) pose = _living.Live(pose, rig.GlobalTransform, seconds);
            }
            rig.Take(pose);
        }
    }

    private void MoveActors(double delta)
    {
        foreach (var (rig, doll) in _limp) rig.Take(doll.PoseIn(rig.GlobalTransform, (float)Engine.GetPhysicsInterpolationFraction()));
        PlayScenes((float)delta);
        if (_actors.Count == 0) return;
        _time += delta;
        foreach (var layer in GetTree().Root.FindChildren("*", nameof(CanvasLayer), true, false).Cast<CanvasLayer>()) layer.Hide();
        var time = (float)_time;
        _actors[0].Take(BodyPose.Reloading(BodyPose.KneelingAim, Mathf.Clamp(time % 4 / 3, 0, 1), false));
        _actors[1].Take(BodyPose.Running(time * 1.5f, 0));
        _actors[2].Take(Through(BodyPose.Moving(time * 1.3f, true), BodyPose.Diving, BodyPose.ProneAim, (time % 3 - 1) / 0.75f));
        _actors[3].Take(BodyPose.Throwing(Mathf.Clamp((time % 3 - 0.4f) / 1.5f, 0, 1)));
        _actors[4].Take(Falling(true));
        _actors[5].Take(Falling(false));

        BodyPose Falling(bool isBackwards) => time % 5 < 1 ? BodyPose.Aim : BodyPose.Blend(BodyPose.Aim, BodyPose.Falling(isBackwards, Mathf.Min(1, (time % 5 - 1) / 2.2f)), Mathf.SmoothStep(0, 0.3f, time % 5 - 1));

        static BodyPose Through(in BodyPose from, in BodyPose middle, in BodyPose end, float share) => Mathf.Clamp(share, 0, 1) is var at && at < 0.45f
            ? BodyPose.Blend(from, middle, Mathf.Sin(at / 0.45f * Mathf.Pi / 2))
            : BodyPose.Blend(middle, end, 1 - Mathf.Cos((at - 0.45f) / 0.55f * Mathf.Pi / 2));
    }

    private IEnumerable<T> Wished<T>(string wish) where T : struct, Enum =>
        wishes.GetValueOrDefault(wish, "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Enum.Parse<T>);

    /// <summary>Builds and sends for squads as a player would, one thing at a time.</summary>
    private void Operate(Queue<StructureKind> toBuild, List<SquadType> toRecruit)
    {
        if (session.Current.Operation is not { } operation) return;
        var rules = Balance.Default.Operation;
        var home = operation.Structures.First(structure => structure.Player == session.Player && structure.Kind == StructureKind.Base);
        if (toBuild.TryPeek(out var kind) && operation.Supply >= rules.Structures[kind].Cost
            && operation.Structures.All(structure => structure.Player != session.Player || structure.Built >= 1))
        {
            // An outpost stands at a road, far from the base.
            var step = kind == StructureKind.Outpost ? 5 : 2;
            var places = from x in Enumerable.Range(-15, 31) from z in Enumerable.Range(-15, 31)
                         let place = OperationText.Middle(home) + new SimVector(x * step, z * step)
                         where BuildRules.Check(session.Map, session.Current, session.Player, kind, place, false) == BuildProblem.None
                         orderby SimVector.Distance(place, OperationText.Middle(home))
                         select place;
            int[] engineers = [.. session.Current.Squads.Where(squad => squad.Player == session.Player && squad.Type == SquadType.Engineer).Select(squad => squad.Id)];
            if (places.Take(1).ToArray() is [var free])
            {
                session.Send(new BuildCommand(engineers, toBuild.Dequeue(), free));
                return;
            }
        }
        for (var i = 0; i < toRecruit.Count; i++)
        {
            var values = rules.Squads[toRecruit[i]];
            var from = operation.Structures.Where(structure => structure.Player == session.Player && structure.Kind == values.From && structure.Built >= 1).ToArray();
            if (from.Length == 0 || operation.Supply < values.Cost) continue;
            session.Send(new RecruitCommand(from[0].Id, toRecruit[i]));
            toRecruit.RemoveAt(i);
            return;
        }
    }

    public override void _ExitTree() => session.Ticked -= Remember;

    /// <summary>Turns the wished steps into the events the window would send.</summary>
    private void Plan(string steps)
    {
        foreach (var step in steps.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = step.Split(':');
            if (parts[0] == "key")
            {
                var key = Enum.Parse<Key>(parts[1]);
                _steps.Enqueue(new InputEventKey { PhysicalKeycode = key, Keycode = key, Pressed = true });
                _steps.Enqueue(new InputEventKey { PhysicalKeycode = key, Keycode = key, Pressed = false });
                continue;
            }
            var numbers = parts.Skip(1).Select(number => float.Parse(number, CultureInfo.InvariantCulture)).ToArray();
            var from = new Vector2(numbers[0], numbers[1]);
            var to = numbers.Length > 3 ? new Vector2(numbers[2], numbers[3]) : from;
            var button = parts[0] is "rclick" or "rhold" ? MouseButton.Right : MouseButton.Left;
            var mask = button == MouseButton.Right ? MouseButtonMask.Right : MouseButtonMask.Left;
            _steps.Enqueue(new InputEventMouseMotion { Position = from, GlobalPosition = from });
            if (parts[0] == "move") continue;
            var isShifted = wishes.GetValueOrDefault("--press", "").Split(',').Contains("Shift");
            for (var press = 0; press < (parts[0] == "double" ? 2 : 1); press++)
            {
                _steps.Enqueue(new InputEventMouseButton { ButtonIndex = button, Pressed = true, Position = from, GlobalPosition = from, ButtonMask = mask, DoubleClick = press == 1, ShiftPressed = isShifted });
                if (to != from) _steps.Enqueue(new InputEventMouseMotion { Position = to, GlobalPosition = to, ButtonMask = mask });
                if (parts[0] is "rhold" or "lhold") continue;
                _steps.Enqueue(new InputEventMouseButton { ButtonIndex = button, Pressed = false, Position = to, GlobalPosition = to, ShiftPressed = isShifted || parts[0] == "corner" });
            }
        }
    }

    private static float Number(string text) => float.Parse(text, CultureInfo.InvariantCulture);

    private bool _hasActedLater;

    public override void _Process(double delta)
    {
        MoveActors(delta);
        DriveVehicles((float)delta);
        BoardVehicle((float)delta);
        Burst((float)delta);
        if (_followed is { } id && session.Current.Soldiers.Where(man => man.Id == id).ToArray() is [var man])
        {
            var before = session.Previous.Soldiers.Where(other => other.Id == id).Append(man).First();
            var numbers = wishes["--view"].Split(',')[1..].Select(number => float.Parse(number, CultureInfo.InvariantCulture)).ToArray();
            camera.Show(session.Map.ToWorld(SimVector.Lerp(before.Position, man.Position, session.Blend)), numbers[0], numbers[1]);
        }
        _sinceOrder += delta;
        if (!_hasActedLater && wishes.TryGetValue("--later", out var later) && later.Split(',') is [var pauseFirst, var next, var x, var z] && _sinceOrder >= Number(pauseFirst))
        {
            _hasActedLater = true;
            session.Send(new ActCommand([.. army.Selected], Enum.Parse<Deed>(next), new SimVector(Number(x), Number(z))));
        }
        if (_order is not null && wishes.TryGetValue("--again", out var pause) && _sinceOrder >= double.Parse(pause, CultureInfo.InvariantCulture))
        {
            session.Send(_order);
            _sinceOrder = 0;
        }
        if (_steps.Count > 0 && _frames >= 2) Input.ParseInputEvent(_steps.Dequeue());
        // A held right click needs a real mouse, so the card is opened directly: at this point of the screen, for this place on the ground.
        if (_frames == 3 && wishes.TryGetValue("--card", out var card) && GetTree().Root.FindChildren("*", "", true, false).OfType<Hud>().FirstOrDefault() is { } hud)
        {
            var at = card.Split(',').Select(Number).ToArray();
            hud.OrderCard.OpenAt(new Vector2(at[0], at[1]), new SimVector(at[2], at[3]), [.. army.Selected], army.HasHeavyWeapon, _ => { });
        }
        if (wishes.TryGetValue("--shot", out var file))
        {
            if (_frames == 1) LandShells();
            // The first frames still lack shadows and occlusion. A computer without graphics card may take fewer.
            if (++_frames == int.Parse(wishes.GetValueOrDefault("--frames", "60"), CultureInfo.InvariantCulture)) TakePicture(file);
            return;
        }
        _clock += delta;
        Barrage();
        if (_clock > WarmUp) _times.Add(delta * 1000);
        if (_clock > WarmUp) Weigh();
        if (_clock < WarmUp + Measured) return;
        _times.Sort();
        GD.Print($"{_times.Count / Measured:0} pictures per second, typical {_times[_times.Count / 2]:0.0} ms, slowest percent {_times[_times.Count * 99 / 100]:0.0} ms, of it game code {_code / _times.Count:0.00} ms, drawing on the processor {_drawing / _times.Count:0.00} ms and on the graphics card {_card / _times.Count:0.00} ms, "
            + $"{Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame) / 1e6:0.0} million triangles, "
            + $"{Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame)} draw calls");
        TellSlowest();
        GetTree().Quit();
    }

    private int _landed;
    private WindowBlast? _burst;
    private float _untilBurst = 0.7f;

    /// <summary>The window on the ground floor nearest to a place bursts, again and again.</summary>
    private void Burst(float seconds)
    {
        if (!wishes.TryGetValue("--window", out var wish)) return;
        _untilBurst -= seconds;
        if (_untilBurst > 0 || _burst is { Age: < 14 }) return;
        _burst?.QueueFree();
        var wished = wish.Split(',').Select(Number).ToArray();
        var near = new SimVector((float)wished[0], (float)wished[1]);
        var (house, window) = session.Map.Buildings.SelectMany(house => house.Openings.Where(opening => opening is { Kind: OpeningKind.Window, Storey: 0 }).Select(opening => (house, opening)))
            .MinBy(found => SimVector.Distance(near, new SimVector(found.opening.X + 0.5f, found.opening.Z + 0.5f)));
        var (out_, at) = (Vector3.Zero, new SimVector(window.X + 0.5f, window.Z + 0.5f));
        if (window.X == house.X) (out_, at.X) = (Vector3.Left, house.X);
        else if (window.X == house.X + house.Width - 1) (out_, at.X) = (Vector3.Right, house.X + house.Width);
        else if (window.Z == house.Z) (out_, at.Y) = (Vector3.Forward, house.Z);
        else (out_, at.Y) = (Vector3.Back, house.Z + house.Depth);
        var foot = session.Map.ToWorld(at + new SimVector(out_.X, out_.Z));
        GD.Print($"Window at {foot}, outwards {out_}");
        AddChild(_burst = new WindowBlast(session.Map.ToWorld(at) with { Y = foot.Y + 1.6f }, out_, 0.9f, 1.25f, foot.Y));
    }

    /// <summary>One shell a second, the same ones every time, so that two measurements can be compared.</summary>
    private void Barrage()
    {
        if (_clock < WarmUp + _landed || !wishes.TryGetValue("--barrage", out var barrage)) return;
        var (numbers, random) = (barrage.Split(',').Select(Number).ToArray(), new Random(_landed++));
        var way = Formations.Direction(random.NextSingle() * Mathf.Tau) * Mathf.Sqrt(random.NextSingle()) * (float)numbers[2];
        session.Send(new TrialShellCommand(new SimVector((float)numbers[0], (float)numbers[1]) + way));
    }

    /// <summary>Adds up where the time of a picture goes: all _Process and _Draw together, and the two halves of the drawing.</summary>
    private void Weigh()
    {
        var viewport = GetViewport().GetViewportRid();
        _drawing += RenderingServer.ViewportGetMeasuredRenderTimeCpu(viewport) + RenderingServer.GetFrameSetupTimeCpu();
        _card += RenderingServer.ViewportGetMeasuredRenderTimeGpu(viewport);
        if (_isWeighing) return;
        _isWeighing = true;
        RenderingServer.ViewportSetMeasureRenderTime(viewport, true);
        GetTree().ProcessFrame += NotePicture;
        RenderingServer.FramePreDraw += () => _code += _codeNow = _watch.Elapsed.TotalMilliseconds;
    }

    /// <summary>What went on in one picture, to find out what holds up the slow ones.</summary>
    private readonly record struct Picture(double All, double Code, bool HasStep, int Collections, double Paused);

    private readonly List<Picture> _pictures = [];
    private double _codeNow;
    private int _tickBefore;
    private int _collectionsBefore;
    private double _pausedBefore;

    private void NotePicture()
    {
        var (tick, collections, paused) = (session.Current.Tick, GC.CollectionCount(0), GC.GetTotalPauseDuration().TotalMilliseconds);
        if (_watch.IsRunning) _pictures.Add(new Picture(_watch.Elapsed.TotalMilliseconds, _codeNow, tick != _tickBefore, collections - _collectionsBefore, paused - _pausedBefore));
        (_tickBefore, _collectionsBefore, _pausedBefore) = (tick, collections, paused);
        _watch.Restart();
    }

    /// <summary>Tells the slowest pictures from all others: how long they took, and how often there was a step of the match or a collection of garbage in them.</summary>
    private void TellSlowest()
    {
        var sorted = _pictures.OrderByDescending(picture => picture.All).ToArray();
        var some = Math.Max(1, sorted.Length / 50);
        Tell("slowest fiftieth", sorted[..some]);
        Tell("all others", sorted[some..]);
        GD.Print($"garbage: {GC.CollectionCount(0)} collections, {GC.CollectionCount(1)} of the middle and {GC.CollectionCount(2)} of the last generation, server {System.Runtime.GCSettings.IsServerGC}, {System.Runtime.GCSettings.LatencyMode}");

        static void Tell(string name, Picture[] pictures) => GD.Print($"{name}: {pictures.Average(one => one.All):0.0} ms, game code {pictures.Average(one => one.Code):0.0} ms, "
            + $"with a step {pictures.Count(one => one.HasStep) * 100 / pictures.Length} %, with garbage collected {pictures.Count(one => one.Collections > 0) * 100 / pictures.Length} %, held up by it {pictures.Average(one => one.Paused):0.0} ms");
    }

    /// <summary>Lets the match go on, for three minutes at most, until there is what the view asks for.</summary>
    private SimVector? WaitFor(string kind)
    {
        if (kind == "tent" && session.Current.Operation?.Structures.Where(one => one.Kind == StructureKind.AidStation).ToArray() is [var tent, ..]) return OperationText.Middle(tent);
        if (kind == "base" && session.Current.Operation?.Structures.Where(one => one.Kind == StructureKind.Base && one.Player == session.Player).ToArray() is [var home, ..]) return OperationText.Middle(home);
        if (kind == "outpost" && session.Current.Operation?.Structures.Where(one => one.Kind == StructureKind.Outpost).ToArray() is [var outpost, ..]) return OperationText.Middle(outpost);
        Func<SoldierState, bool>? isMeant = kind switch
        {
            "enemy" => soldier => soldier.Player != session.Player && soldier.IsFit,
            "climbing" => soldier => soldier.Activity == Activity.Climbing && session.Map.TerrainAt(soldier.Position) == Terrain.LowWall,
            "crawling" => soldier => soldier.Activity != Activity.Idle && soldier.Stance == Stance.Prone,
            "fallen" => soldier => soldier.Wound >= Wound.Critical,
            "captive" => soldier => soldier.Gesture == Gesture.GivenUp,
            "carrying" => soldier => session.Current.Operation is { } field && field.Stretchers.Any(one => one.IsCarried && one.PatientId == soldier.Id),
            "loading" => soldier => soldier is { Gesture: Gesture.Treating, Details.Action: ActionKind.CarryStretcher },
            "medics" => soldier => session.Current.Squads.Any(squad => squad.Id == soldier.SquadId && squad.Type == SquadType.Medic),
            "launcher" => soldier => soldier.Player == session.Player && soldier.Gear == GearType.Launcher && soldier.Activity == Activity.Idle,
            "mortar" => soldier => soldier.Player == session.Player && soldier.Gear == GearType.Mortar && soldier.Activity == Activity.Idle,
            "marksman" => soldier => soldier.Player == session.Player && soldier.Weapon == WeaponType.Marksman && soldier.Activity == Activity.Idle,
            "throwing" => soldier => soldier is { Stance: Stance.Kneeling, Details.Action: ActionKind.ThrowSmoke },
            "dragging" => soldier => soldier is { Stance: Stance.Kneeling, Details.Action: ActionKind.Rescue } && soldier.Activity != Activity.Idle,
            "treating" => soldier => soldier is { Stance: Stance.Kneeling, Activity: Activity.Idle, Details.Action: ActionKind.Rescue },
            "gesture" => soldier => soldier.Player != session.Player && soldier.Gesture is not (Gesture.None or Gesture.Resting),
            "piloting" => soldier => soldier.Details?.Action == ActionKind.FlyDrone,
            "jamming" => soldier => session.Current.Air.Jammers.Any(jammer => SimVector.Distance(jammer.Position, soldier.Position) < 0.1f),
            "gunreload" => soldier => soldier is { Weapon: WeaponType.MachineGun, Gesture: Gesture.Reloading, Activity: Activity.Idle },
            "pronethrow" => soldier => soldier is { Stance: Stance.Prone, Gesture: Gesture.ThrowingGrenade or Gesture.ThrowingSmoke },
            "refill" => soldier => soldier is { Stance: Stance.Kneeling, Gesture: Gesture.Refilling } && session.Current.Tick - _firedAt.GetValueOrDefault(soldier.Id, -1000) > 8 * Simulation.TicksPerSecond,
            // Where somebody has laid his weapon on.
            "rim" => soldier => soldier.Rest == Rest.Rim,
            "sill" => soldier => soldier.Rest == Rest.Sill,
            "sacks" => soldier => soldier.Rest == Rest.Sandbags,
            "atwall" => soldier => soldier.Rest == Rest.Wall,
            "dodging" => soldier => soldier.Details?.Action == ActionKind.Dodge,
            "building" => soldier => soldier.Activity == Activity.Idle && soldier.Player == session.Player
                && session.Current.Squads.Any(squad => squad.Id == soldier.SquadId && squad.Type == SquadType.Engineer)
                && session.Current.Operation is { } operation && operation.Structures.Any(structure => structure.Player == session.Player && structure.Built is > 0.15f and < 1),
            "flanking" => soldier => session.Current.Squads.Any(squad => squad.Id == soldier.SquadId && squad is { Drill: Drill.Flank, Plan.Way.Length: > 0 }),
            _ => null,
        };
        Func<DroneState, bool>? isMeantDrone = kind switch
        {
            "scout" => drone => drone is { Kind: DroneKind.Scout, Phase: DronePhase.OnStation },
            "strike" => drone => drone is { Kind: DroneKind.Strike, Phase: not DronePhase.Falling } && (drone.Player != session.Player || drone.Battery < 0.96f),
            _ => null,
        };
        if (isMeant is null && isMeantDrone is null && kind is not ("smoke" or "blast" or "indoors" or "airgun")) return null;
        for (var time = 0d; time < 180; time += Simulation.TickSeconds)
        {
            if (isMeantDrone is not null)
            {
                if (session.Current.Air.Drones.Where(isMeantDrone).ToArray() is [var drone, ..]) return new SimVector(drone.Position.X, drone.Position.Z);
            }
            else if (kind == "blast")
            {
                if (session.Current.Events.OfType<BlastEvent>().FirstOrDefault() is { } blast) return new SimVector(blast.Position.X, blast.Position.Z);
            }
            else if (kind == "airgun")
            {
                if (session.Current.Events.OfType<CannonEvent>().FirstOrDefault(shell => shell.To.Y > shell.From.Y + 5) is { } raised) return new SimVector(raised.From.X, raised.From.Z);
            }
            else if (kind == "indoors")
            {
                if (session.Current.Soldiers.FirstOrDefault(man => session.Map.Buildings.Any(house => house.Contains(man.Position))) is { } guest) return guest.Position;
            }
            else if (isMeant is null)
            {
                if (session.Current.Smoke.FirstOrDefault(cloud => cloud.Radius > 6.5f) is { Radius: > 0 } cloud) return new SimVector(cloud.Centre.X, cloud.Centre.Z);
            }
            else if (session.Current.Soldiers.Where(isMeant).ToArray() is [var first, ..])
            {
                _followed = wishes.ContainsKey("--follow") ? first.Id : null;
                return first.Position;
            }
            if (kind is "carrying" or "loading" && (int)(time / Simulation.TickSeconds) % (15 * Simulation.TicksPerSecond) == 0 && session.Current.Soldiers.All(man => man.IsFit)
                && session.Current.Soldiers.Where(man => session.Current.Squads.Any(squad => squad.Id == man.SquadId && squad.Player == session.Player && squad.Type == SquadType.Rifle)).ToArray() is [.., var target])
            {
                GD.Print($"Shell at {time} s: {string.Join(' ', session.Current.Soldiers.Where(man => man.Player == session.Player).Select(man => man.Wound))}");
                session.Send(new TrialShellCommand(target.Position + new SimVector(4, 3)));
            }
            session.Advance(Simulation.TickSeconds);
        }
        GD.Print($"No {kind} within three minutes");
        return null;
    }
    private void Remember(Snapshot snapshot)
    {
        foreach (var shot in snapshot.Events.OfType<ShotEvent>().Where(shot => shot.SoldierId >= 0))
        {
            _firedAt[shot.SoldierId] = snapshot.Tick;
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