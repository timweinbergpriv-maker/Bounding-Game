using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

/// <summary>
/// The pictures of the intro, staged by hand: a squad marches in a staggered column, comes under fire and bounds forward,
/// one covering while the other runs, always by turns. In the end it marches on, and seen from above the long shadows of the
/// men are the dashes below the name of the game. The sound is one recording, mixed for these times by tools/audio/build_intro.py.
/// </summary>
public partial class IntroFilm : Node3D
{
    /// <summary>The seconds at which the pictures begin. The sound is made for them.</summary>
    private const float March = 0, Contact = 6, Glance = 9, Cover = 12, Bound = 14, Halt = 17, Swap = 19, Squad = 22, SquadBack = 23.5f, Strike = 25, Onward = 28;

    /// <summary>From here on the title draws over the last picture, until nothing is left of it.</summary>
    public const float TitleAt = Onward + 5;

    /// <summary>The name of the game appears.</summary>
    public const float NameAt = TitleAt + 2.6f;

    private const float ShellsAt = Strike + 0.4f;

    /// <summary>He has already loaded his legs when the picture begins.</summary>
    private const float SetsOffBefore = 0.15f;

    private const float WalkSpeed = 1.35f;
    private const int ColumnMen = 8;
    private const float ColumnGap = 3.4f;

    /// <summary>In the last picture the sun stands straight ahead of the column, and so high that a shadow is as long as a dash.</summary>
    private static readonly Vector3 LastSun = new(0, -0.56f, 1);
    private const float LastSunGain = 1.7f;
    private const float ManHeight = 1.75f;

    /// <summary>One position of the camera until the next cut, by the seconds since the last one.</summary>
    private sealed record Shot(float From, float Fov, Func<float, Transform3D> Camera, IntroMan[] Men)
    {
        /// <summary>Rounds of the enemy: when, from where and to where.</summary>
        public (float At, Vector3 From, Vector3 To)[] Incoming { get; init; } = [];
    }

    private readonly LocalSession _session;
    private readonly Camera3D _camera = new() { Far = 600, Near = 0.08f };
    private readonly Material _uniform = WorldMaterials.Uniform(new Color("54553f"));
    private readonly List<Shot> _shots = [];
    private FireEffects _fire = null!;
    private GrenadeEffects _blasts = null!;
    private Node3D _light = null!;
    private Shot? _now;
    private float _jolt;

    public IntroFilm(OpeningBattle battle)
    {
        _session = new LocalSession(battle.Simulation, player: 0, battle);
        _session.Ticked += Feel;
    }

    public bool IsRunning { get; private set; }
    public float Time { get; private set; }

    /// <summary>The shadows of the men in the last picture on the screen, from the rear of the column to its head.</summary>
    public IEnumerable<(Vector2 From, Vector2 To)> Shadows()
    {
        var length = ManHeight / -LastSun.Y * LastSun.Z;
        return _shots[^1].Men.Reverse().Select(man => (_camera.UnprojectPosition(man.Place + Vector3.Back * length), _camera.UnprojectPosition(man.Place)));
    }

    /// <summary>What the scene is made of, the largest piece first. Each is built in its own frame.</summary>
    public IEnumerable<Action> Parts()
    {
        var field = new BattlefieldView(_session.Map, hasFlags: false);
        yield return () => AddChild(field);
        yield return () =>
        {
            AddChild(_camera);
            var earthworks = new Earthworks(_session);
            AddChild(earthworks);
            AddChild(_blasts = new GrenadeEffects(_session));
            AddChild(new Wreckage(_session, field, _blasts));
            AddChild(_fire = new FireEffects(_session, new ArmyView(_session, earthworks)));
            _light = field.FindChildren("*", nameof(DirectionalLight3D), owned: false).Cast<Node3D>().First();
        };
        foreach (var stage in new Func<Shot>[] { Marching, UnderFire, Glancing, Covering, Bounding, Halting, Swapping, () => SquadBounds(isBack: false), () => SquadBounds(isBack: true), Striking, MarchingOn })
            yield return () =>
            {
                var shot = stage();
                _shots.Add(shot);
                foreach (var man in shot.Men)
                {
                    AddChild(man);
                    man.Rehearse();
                }
            };
    }

    public void Start()
    {
        IsRunning = true;
        Show(0);
    }

    /// <summary>Goes on by so many seconds.</summary>
    public void Play(float seconds)
    {
        Time += seconds;
        if (Time >= ShellsAt) _session.Advance(Mathf.Min(seconds, Time - ShellsAt));
        _jolt *= Mathf.Exp(-5 * seconds);
        Show(seconds);
    }

    private void Show(float seconds)
    {
        var shot = _shots.FindLast(shot => shot.From <= Time)!;
        if (shot != _now)
        {
            foreach (var man in _now?.Men ?? []) man.Hide();
            foreach (var man in shot.Men) man.Show();
            _now = shot;
            _camera.Fov = shot.Fov;
            if (shot == _shots[^1])
            {
                _light.LookAtFromPosition(Vector3.Zero, LastSun);
                ((DirectionalLight3D)_light).LightEnergy *= LastSunGain;
            }
        }
        var since = Time - shot.From;
        foreach (var man in shot.Men) man.Play(seconds, _fire);
        foreach (var (at, from, to) in shot.Incoming)
        {
            if (at > since - seconds && at <= since)
            {
                _fire.ShowRound(from, to);
                _blasts.RaiseDust(to, 0.22f);
            }
        }
        var view = shot.Camera(since);
        // A camera that somebody holds is never quite still, and the ground shakes it when a shell strikes. In the end it floats.
        var hold = shot == _shots[^1] ? 0 : 1;
        var sway = new Vector3(Mathf.Sin(Time * 1.7f), Mathf.Sin(Time * 2.3f + 1), Mathf.Sin(Time * 1.3f + 2)) * 0.012f * hold;
        var turn = new Vector3(Mathf.Sin(Time * 1.9f), Mathf.Sin(Time * 1.1f + 3), 0) * 0.004f * hold + new Vector3(Mathf.Sin(Time * 61), Mathf.Sin(Time * 73 + 1), Mathf.Sin(Time * 67 + 2)) * _jolt * 0.03f;
        _camera.GlobalTransform = new Transform3D(view.Basis * Basis.FromEuler(turn), view.Origin + sway);
    }

    /// <summary>The nearer a shell strikes, the more the camera shakes.</summary>
    private void Feel(Snapshot snapshot)
    {
        foreach (var blast in snapshot.Events.OfType<BlastEvent>())
            _jolt = Mathf.Max(_jolt, 7 / Mathf.Max(10, _camera.GlobalPosition.DistanceTo(new Vector3(blast.Position.X, blast.Position.Y, blast.Position.Z))));
    }

    private Vector3 On(float x, float z, float height = 0) => _session.Map.ToWorld(new SimVector(x, z)) + Vector3.Up * height;

    private static Transform3D Look(Vector3 eye, Vector3 target) => new(Basis.LookingAt(target - eye), eye);

    private IntroMan Man(int number, params IntroMan.Mark[] marks) => new(_session.Map, number, _uniform, marks);

    /// <summary>Several bursts of a few rounds each.</summary>
    private static float[] Bursts(int rounds, params float[] starts) => [.. starts.SelectMany(start => Enumerable.Range(0, rounds).Select(i => start + i * 0.09f))];

    private Vector3 Enemy => On(88, 71, 1.4f);

    // The pictures, in their order.

    /// <summary>Between the two rows of the column, whose last men go past the camera.</summary>
    private Shot Marching() => new(March, 40, t => Look(On(99.5f, 141 - 0.45f * t, 0.5f), On(99.3f, 118 - 0.45f * t, 1.6f)), Column(122.4f));

    /// <summary>The first round cracks over them, and two men run for the wall.</summary>
    private Shot UnderFire()
    {
        return new(Contact, 38, t => Look(On(83.6f - 0.1f * t, 122.7f, 0.85f), On(88.5f - 0.5f * t, 121, 0.95f)),
        [
            TakingCover(4, 0.42f, 86.1f, 120.5f),
            TakingCover(3, 0.62f, 87.9f, 120.55f),
        ])
        {
            Incoming = [(0.4f, Enemy, On(90.5f, 125, 0.1f)), (0.95f, Enemy, On(89.3f, 119.1f, 0.7f)), (1.4f, Enemy, On(93, 124, 0.1f)), (1.9f, Enemy, On(87.2f, 119.1f, 0.9f)), (2.02f, Enemy, On(88.6f, 119.1f, 0.85f)), (2.6f, Enemy, On(85, 119.1f, 0.8f))],
        };
    }

    /// <summary>Two men behind the wall: I cover, you go. The other nods.</summary>
    private Shot Glancing() => new(Glance, 34, t => Look(On(84.3f + 0.1f * t, 122.5f - 0.05f * t, 1.05f), On(87.1f, 120.4f, 0.8f)),
        [
            Actor(3, (t, _) => BodyPose.Signalling(t - 0.1f), new IntroMan.Mark(-2, 87.9f, 120.55f, 350, Stance.Kneeling)),
            Actor(4, (t, _) => BodyPose.Nodding(t - 1.75f), new IntroMan.Mark(-2, 86.1f, 120.5f, 20, Stance.Kneeling)),
        ])
        { Incoming = [(0.2f, Enemy, On(88.9f, 119.1f, 0.95f)), (2.2f, Enemy, On(85.4f, 119.1f, 0.9f))] };

    /// <summary>The first comes up and fires over the wall.</summary>
    private Shot Covering() => new(Cover, 34, t => Look(On(89.8f, 121.5f - 0.08f * t, 1.45f), On(87.4f, 118.4f, 1.2f)),
        [new IntroMan(_session.Map, 3, _uniform, [new(-2, 87.9f, 120.3f, 0, Stance.Kneeling, 0.95f), new(0.15f, 87.9f, 120.3f, 0, Stance.Kneeling, 1.4f)])
        {
            Acting = (t, pose) => BodyPose.Blend(Lowered(pose), pose, Mathf.SmoothStep(0.1f, 0.5f, t)),
            Shots = Bursts(3, 0.6f, 1.2f, 1.7f),
            Target = Enemy,
        }]);

    /// <summary>The other pushes himself off and runs, and the camera runs ahead of him through the corn.</summary>
    private Shot Bounding() => new(Bound, 38, t =>
        {
            var way = BodyPose.SetOffWay(t + SetsOffBefore);
            return Look(On(92.1f, 114.2f - way, 1), On(89.7f, 118.9f - way, 1.05f));
        },
        [
            new IntroMan(_session.Map, 4, _uniform, [new(-2, 90.2f, 118.9f, 0, Stance.Kneeling), new(4, 89.6f, 101.75f)])
            {
                Way = t => BodyPose.SetOffWay(t + SetsOffBefore),
                Acting = (t, _) => BodyPose.SettingOff(t + SetsOffBefore),
            },
            Firing(3, Bursts(3, 0.15f, 0.75f, 1.35f, 1.95f, 2.55f), new IntroMan.Mark(-2, 87.9f, 120.2f, 0, Stance.Kneeling, 1.4f)),
        ])
        { Incoming = [(0.5f, Enemy, On(88.4f, 116, 0.1f)), (1.1f, Enemy, On(91.4f, 114.5f, 0.1f)), (1.7f, Enemy, On(88.6f, 111, 0.1f)), (2.4f, Enemy, On(90.8f, 108.2f, 0.1f))] };

    /// <summary>Out of the run he slides on his knee and fires.</summary>
    private Shot Halting() => new(Halt, 36, t => Look(On(91, 104.8f - 0.15f * t, 1.4f), On(88.4f, 100.9f, 0.9f)),
        [SlidingIn(4, -0.2f, 88.9f, 101.6f, Bursts(3, 1.05f, 1.6f))]);

    /// <summary>Now the first runs past him, slides in and takes over.</summary>
    private Shot Swapping() => new(Swap, 40, t => Look(On(90.6f, 104.6f - 0.15f * t, 1.3f), On(86.9f, 99.6f - 0.2f * t, 1.05f)),
        [
            Firing(4, Bursts(3, 0.1f, 0.65f, 1.2f, 1.75f), new IntroMan.Mark(-2, 88.9f, 101.6f, 0, Stance.Kneeling)),
            SlidingIn(3, 0.95f, 84.4f, 98.2f, Bursts(3, 2.45f, 2.8f)),
        ])
        { Incoming = [(0.8f, Enemy, On(87.4f, 102, 0.1f)), (1.5f, Enemy, On(85, 99.4f, 0.1f))] };

    /// <summary>The whole squad from the side: two cover, two run. Then from the other side, with the parts changed.</summary>
    private Shot SquadBounds(bool isBack)
    {
        float front = 96.5f, rear = 103.5f;
        if (isBack)
            return new(SquadBack, 25, t => Look(On(58.5f, 97 - 0.8f * t, 1.5f), On(74, 97 - 0.8f * t, 1.15f)),
            [
                Firing(5, Bursts(2, 0.05f, 0.4f, 0.75f, 1.1f), new IntroMan.Mark(-2, 72.6f, front, 0, Stance.Kneeling)),
                Firing(6, Bursts(2, 0.22f, 0.57f, 0.92f, 1.27f), new IntroMan.Mark(-2, 74.6f, front - 1.3f, 0, Stance.Kneeling)),
                Man(7, new(-2, 75.6f, rear + 9.6f), new(2, 75.6f, rear - 9.6f)),
                Man(8, new(-2, 73.4f, rear + 11.6f), new(2, 73.4f, rear - 7.6f)),
            ]);
        return new(Squad, 26, t => Look(On(91, 99.8f - 1.4f * t, 1.6f), On(74, 99.2f - 1.4f * t, 1.15f)),
        [
            Firing(7, Bursts(2, 0.1f, 0.5f, 0.9f, 1.3f), new IntroMan.Mark(-2, 74.4f, rear + 0.6f, 0, Stance.Kneeling)),
            Firing(8, Bursts(2, 0.3f, 0.7f, 1.1f), new IntroMan.Mark(-2, 76, rear - 0.7f, 0, Stance.Kneeling)),
            Man(5, new(-2, 72.6f, rear + 5.2f), new(1.4f, 72.6f, front - 4), new(3, 72.6f, front - 4)),
            Man(6, new(-2, 74.6f, rear + 2.8f), new(1.4f, 74.6f, front - 6.4f), new(3, 74.6f, front - 6.4f)),
        ]);
    }

    /// <summary>Shells come down on the village, over the heads of the men.</summary>
    private Shot Striking() => new(Strike, 25, t => Look(On(80 + 0.27f * t, 97 - 0.27f * t, 1.35f), On(105.5f, 68, 3.4f)),
        [
            Man(3, new(-2, 87.6f, 91.4f, 20, Stance.Kneeling), new(1.35f, 87.6f, 91.4f, 20, Stance.Prone)),
            Man(4, new(-2, 85.4f, 88.6f, 20, Stance.Kneeling), new(0.8f, 85.4f, 88.6f, 20, Stance.Prone)),
            Man(5, new(-2, 90.6f, 87.4f, 10, Stance.Kneeling), new(1.1f, 90.6f, 87.4f, 10, Stance.Prone)),
        ]);

    /// <summary>
    /// The column again. The camera rises from behind it until it looks straight down, always at the middle of the column,
    /// and turns until north is to the right.
    /// </summary>
    private Shot MarchingOn()
    {
        const float middle = (ColumnMen - 1) * ColumnGap / 2;
        const float front = 122.5f;
        return new(Onward, 24, t =>
        {
            var centre = On(99.5f, front + middle + 1.6f - WalkSpeed * t, 1);
            var steepness = Mathf.Lerp(9, 90, Mathf.SmoothStep(0.2f, 4.2f, t));
            var roll = Mathf.SmoothStep(1.6f, 4.8f, t) * 90;
            var turn = new Basis(Vector3.Right, -Mathf.DegToRad(steepness)) * new Basis(Vector3.Back, Mathf.DegToRad(roll));
            return new Transform3D(turn, centre + turn.Z * Mathf.Lerp(23, 38, Mathf.SmoothStep(0.5f, 4.6f, t)));
        }, Column(front));
    }

    /// <summary>Eight men on both sides of the road, always by turns. The last one goes on the left.</summary>
    private IntroMan[] Column(float front) =>
    [
        .. Enumerable.Range(0, ColumnMen).Select(i =>
        {
            var (x, z) = (i % 2 == 1 ? 98.1f : 100.9f, front + i * ColumnGap);
            const float until = 12;
            return Actor(20 + i, (t, _) => BodyPose.Marching(t, i),
                new(-2.5f, x, z + 2.5f * WalkSpeed), new(until, x, z - until * WalkSpeed));
        }),
    ];

    private IntroMan Actor(int number, Func<float, BodyPose, BodyPose> acting, params IntroMan.Mark[] marks) => new(_session.Map, number, _uniform, marks) { Acting = acting };

    private IntroMan Firing(int number, float[] shots, params IntroMan.Mark[] marks) => new(_session.Map, number, _uniform, marks) { Shots = shots, Target = Enemy };

    /// <summary>He ducks at that second, runs and slides behind the wall, where he ends at the given place.</summary>
    private IntroMan TakingCover(int number, float at, float x, float z)
    {
        var way = new SimVector(-0.85f, -0.53f) * BodyPose.CoverWay(BodyPose.CoverSeconds);
        return new(_session.Map, number, _uniform, [new(-2, x - way.X, z - way.Y), new(at + BodyPose.CoverSeconds, x, z, 0, Stance.Kneeling)])
        {
            Way = t => BodyPose.CoverWay(Mathf.Min(t - at, BodyPose.CoverSeconds)),
            Acting = (t, _) => BodyPose.TakingCover(t - at),
        };
    }

    /// <summary>He comes from the south at a run, slides on his knee from that second on and fires from there.</summary>
    private IntroMan SlidingIn(int number, float at, float x, float z, float[] shots)
    {
        var way = BodyPose.SlideWay(BodyPose.SlideSeconds);
        return new(_session.Map, number, _uniform, [new(-2, x, z + way), new(at + 0.45f, x, z, 0, Stance.Kneeling)])
        {
            Way = t => BodyPose.SlideWay(t - at),
            Acting = (t, pose) => BodyPose.Blend(BodyPose.SlidingToKnee(t - at), pose, Mathf.SmoothStep(1.18f, 1.4f, t - at)),
            Shots = shots,
            Target = Enemy,
        };
    }

    /// <summary>On his knee with the weapon in front of his chest.</summary>
    private static BodyPose Lowered(in BodyPose pose) => pose with
    {
        Chest = BodyPose.Turned(16, -8),
        Head = BodyPose.Turned(4),
        WeaponAt = new(-0.1f, -0.2f, 0.24f),
        Weapon = BodyPose.Turned(42, 42),
        LeftElbow = BodyPose.Ready.LeftElbow,
        RightElbow = BodyPose.Ready.RightElbow,
    };
}
