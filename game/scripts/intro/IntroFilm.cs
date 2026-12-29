using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

/// <summary>The engagement of the intro, played by the simulation and filmed from fixed positions among the men.</summary>
public partial class IntroFilm : Node3D
{
    /// <summary>Seconds of the match that have passed before the first picture, so that all have taken up their places.</summary>
    private const float RunUp = 1.6f;

    /// <summary>So long the film is, until the last shell cuts it off.</summary>
    private const float Length = OpeningBattle.LastShellAt - RunUp + 0.3f;

    /// <summary>One position of the camera until the next cut. All values run from the first to the second.</summary>
    private sealed record Shot(float From, float Fov, Func<float, (Vector3 Eye, Vector3 Target)> Place);

    private readonly OpeningBattle _battle;
    private readonly LocalSession _session;
    private readonly Shot[] _shots;
    private readonly Camera3D _camera = new() { Far = 600, Near = 0.08f };
    private IntroRadio? _radio;
    private Vector3 _runners;
    private float _jolt;
    private int _said;

    public IntroFilm(OpeningBattle battle)
    {
        _battle = battle;
        _session = new LocalSession(battle.Simulation, player: 0, battle);
        while (_session.Current.Tick < RunUp * Simulation.TicksPerSecond) _session.Advance(Simulation.TickSeconds);
        _session.Ticked += Feel;
        _runners = MiddleOf(battle.Riflemen);
        _shots =
        [
            // Behind the machine gunners, against the last light.
            new(0, 36, way => (On(80 - way * 1.4f, 126.2f - way * 0.7f, 1.35f), On(69.5f, 94, 2.6f))),
            // Along the wall while the machine guns fire.
            new(OpeningBattle.FireAt - RunUp + 0.7f, 30, way => (On(65.5f + way * 0.8f, 122.6f, 1.2f), On(76, 120.4f, 0.95f))),
            // With the riflemen over the field.
            new(OpeningBattle.BoundAt - RunUp + 1.7f, 38, way => (Beside(new Vector3(4.2f - way * 1.4f, 1.15f, 5.4f)), Beside(new Vector3(-1.5f, 1.1f, -3)))),
            // Over their shoulders, as the shells come down on the village.
            new(OpeningBattle.ShellAt - RunUp - 1, 25, way => (Beside(new Vector3(-7 + way * 0.8f, 1.35f, 9 - way * 0.8f)), On(105.5f, 68, 3.4f))),
        ];
    }

    public bool IsRunning => _radio is not null;
    public float Time { get; private set; }
    public bool IsOver => Time >= Length;

    /// <summary>What the scene is made of, the largest piece first.</summary>
    public IEnumerable<Node> Parts()
    {
        var earthworks = new Earthworks(_session);
        var army = new ArmyView(_session, earthworks) { ShowsSigns = false };
        var field = new BattlefieldView(_session.Map, hasFlags: false);
        var blasts = new GrenadeEffects(_session);
        Node[] parts = [field, _camera, new Wreckage(_session, field, blasts), earthworks, army, new FireEffects(_session, army), blasts, new BattleSound(_session, army), new Ambience(_session)];
        return parts;
    }

    public void Start(IntroRadio radio)
    {
        _radio = radio;
        Aim();
    }

    /// <summary>Lets the sounds of the battle die away, from 0 to 1. The settings are applied again afterwards.</summary>
    public void Hush(float share)
    {
        foreach (var player in FindChildren("*", "AudioStreamPlayer3D", owned: false).Cast<AudioStreamPlayer3D>())
            if (player.Playing) player.VolumeDb -= share * 6;
    }

    public override void _Process(double delta)
    {
        if (_radio is null) return;
        Time += (float)delta;
        if (IsOver) return;
        _session.Advance(delta);
        _runners = _runners.Lerp(MiddleOf(_battle.Riflemen), 1 - Mathf.Exp(-6 * (float)delta));
        if (_said == 0 && Time > 0.9f) Say(1, "Feuerschutz steht", Mood.Calm);
        if (_said == 1 && Time > OpeningBattle.BoundAt - RunUp + 0.5f) Say(0, "Rücken vor", Mood.Tense);
        _jolt *= Mathf.Exp(-5 * (float)delta);
        Aim();
    }

    /// <summary>The ground shakes the camera when a shell strikes, the more the nearer it is.</summary>
    private void Feel(Snapshot snapshot)
    {
        foreach (var blast in snapshot.Events.OfType<BlastEvent>())
            _jolt = Mathf.Max(_jolt, 7 / Mathf.Max(10, _camera.GlobalPosition.DistanceTo(new Vector3(blast.Position.X, blast.Position.Y, blast.Position.Z))));
    }

    private void Say(int squad, string sentence, Mood mood)
    {
        _said++;
        _radio!.Say(squad, null, sentence, mood);
    }

    private void Aim()
    {
        var number = Array.FindLastIndex(_shots, shot => shot.From <= Time);
        var shot = _shots[number];
        var end = number + 1 < _shots.Length ? _shots[number + 1].From : Length;
        var (eye, target) = shot.Place((Time - shot.From) / (end - shot.From));
        // A camera that somebody holds is never quite still.
        eye += new Vector3(Mathf.Sin(Time * 1.7f), Mathf.Sin(Time * 2.3f + 1), Mathf.Sin(Time * 1.3f + 2)) * 0.012f;
        target += new Vector3(Mathf.Sin(Time * 1.1f + 3), Mathf.Sin(Time * 1.9f), 0) * 0.05f;
        target += new Vector3(Mathf.Sin(Time * 61), Mathf.Sin(Time * 73 + 1), Mathf.Sin(Time * 67 + 2)) * _jolt * eye.DistanceTo(target) * 0.05f;
        _camera.Fov = shot.Fov;
        _camera.LookAtFromPosition(eye, target);
    }

    private Vector3 On(float x, float z, float height) => _session.Map.ToWorld(new SimVector(x, z)) + Vector3.Up * height;

    private Vector3 Beside(Vector3 offset) => On(_runners.X + offset.X, _runners.Z + offset.Z, offset.Y);

    private Vector3 MiddleOf(int squad)
    {
        var men = _session.Current.Soldiers.Where(man => man.SquadId == squad && man.IsFit).Select(man => man.Position).ToArray();
        return men.Length == 0 ? _runners : _session.Map.ToWorld(men.Aggregate(SimVector.Zero, (sum, place) => sum + place) / men.Length);
    }
}
