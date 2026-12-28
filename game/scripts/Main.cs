using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Starts a match and connects its session to the view and the input.</summary>
public partial class Main : Node3D
{
    public const string Scene = "res://scenes/Main.tscn";

    private IGameSession _session = null!;
    private Hud _hud = null!;
    private bool _paused;

    public override void _Ready()
    {
        var simulation = VillageMatch.Create(seed: 1);
        _session = new LocalSession(simulation, player: 0, new GarrisonBot(1, simulation.Map));

        var camera = new CameraRig(_session.Map, new Vector3(34, 0, 100));
        var army = new ArmyView(_session);
        _hud = new Hud(_session, army, camera);
        AddChild(new BattlefieldView(_session.Map));
        AddChild(camera);
        AddChild(army);
        AddChild(new FireEffects(_session));
        AddChild(new BattleSound(_session));
        AddChild(new Ambience(_session));
        AddChild(new TacticsView(_session));
        AddChild(_hud);
        AddChild(new CommandInput(_session, camera, army, _hud));
        // The pause menu would stop the match as soon as the window is in the background.
        var inspection = Inspection.FromCommandLine(_session, camera);
        AddChild(inspection as Node ?? new PauseMenu());
        _paused = inspection is { HoldsMatch: true };
    }

    public override void _Process(double delta)
    {
        if (!_paused) _session.Advance(delta);
    }

    public override void _UnhandledKeyInput(InputEvent input)
    {
        if (input is not InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.P }) return;
        _paused = !_paused;
        _hud.ShowPaused(_paused);
    }
}
