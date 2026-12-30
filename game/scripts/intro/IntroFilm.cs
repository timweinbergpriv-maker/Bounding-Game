using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

/// <summary>
/// The pictures of the intro, staged by hand. A squad marches on a village and a machine gun in the tall house bars the road. The men
/// bound from wall to wall, one covering while the other runs, always by turns, until a hand grenade silences the gun. Then they come
/// back on the road and march on, and seen from above the long shadows of the men are the dashes below the name of the game.
/// In every picture each man does one thing only, and the cut comes before he would go over into the next.
/// The sound is one recording, mixed for these times by tools/audio/build_intro.py.
/// </summary>
public partial class IntroFilm : Node3D
{
    /// <summary>The seconds at which the pictures begin. The sound is made for them.</summary>
    private const float March = 0, Contact = 5, Sign = 8, Cover = 10.5f, Swap = 14, Squad = 17.5f, Throw = 22, Window = 24, Blast = 25, Clear = 27.5f, Onward = 31;

    /// <summary>From here on the title draws over the last picture, until nothing is left of it.</summary>
    public const float TitleAt = Onward + 4.4f;

    /// <summary>The name of the game appears.</summary>
    public const float NameAt = TitleAt + 2.6f;

    /// <summary>The hand grenade leaves his hand, and it goes off in the house.</summary>
    private const float LetsGo = 1.8f, GoesOff = 0.35f;

    private const float CloseUp = 3;

    /// <summary>The flash of the machine gun is to be seen from the far end of the road.</summary>
    private const float GunFlash = 2.6f, GunGlow = 0.9f;

    /// <summary>From below the window the same flash would blind and draw the eye away from the thrower.</summary>
    private const float NearFlash = 1.1f, NearGlow = 0.35f;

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
        /// <summary>Rounds of the machine gun: when and to where.</summary>
        public (float At, Vector3 To)[] Incoming { get; init; } = [];

        /// <summary>What else happens once, and when.</summary>
        public (float At, Action Happens)[] Events { get; init; } = [];

        /// <summary>What is sharp, by the seconds since the cut. Without it everything is.</summary>
        public Func<float, IntroLens>? Lens { get; init; }
    }

    private readonly LocalSession _session;
    private readonly Camera3D _camera = new() { Far = 600, Near = 0.08f };
    private readonly Material _uniform = WorldMaterials.Uniform(new Color("54553f"));
    private readonly List<Shot> _shots = [];
    private FireEffects _fire = null!;
    private GrenadeEffects _blasts = null!;
    private DirectionalLight3D _light = null!;
    private IntroAir _air = null!;
    private BattlefieldView _field = null!;
    private Shot? _now;
    private float _jolt;

    public IntroFilm(Simulation land) => _session = new LocalSession(land, player: 0);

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
        yield return () =>
        {
            _field = field;
            // The camera is close to the ground, so what is far away keeps its details longer.
            Scatter.Closeness = CloseUp;
            AddChild(field);
            Scatter.Closeness = 1;
        };
        yield return () =>
        {
            AddChild(_camera);
            var earthworks = new Earthworks(_session);
            AddChild(earthworks);
            AddChild(_blasts = new GrenadeEffects(_session));
            AddChild(_fire = new FireEffects(_session, new ArmyView(_session, earthworks)));
            _light = field.FindChildren("*", nameof(DirectionalLight3D), owned: false).Cast<DirectionalLight3D>().First();
            AddChild(_air = new IntroAir(_camera, field.FindChildren("*", nameof(WorldEnvironment), owned: false).Cast<WorldEnvironment>().First().Environment));
        };
        foreach (var stage in new Func<Shot>[] { Marching, UnderFire, Signalling, Covering, Swapping, SquadBounds, Throwing, IntoTheWindow, Bursting, RoadIsClear, MarchingOn })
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
                _light.LightEnergy *= LastSunGain;
            }
        }
        var since = Time - shot.From;
        foreach (var man in shot.Men) man.Play(seconds, _fire);
        foreach (var (at, to) in shot.Incoming)
        {
            if (at <= since - seconds || at > since) continue;
            var isNear = shot.From is Throw or Window;
            _fire.ShowShot(Gun, to, isNear ? NearFlash : GunFlash, isNear ? NearGlow : GunGlow, hasDust: false);
            _blasts.RaiseDust(to, 0.2f);
        }
        foreach (var (at, happens) in shot.Events)
            if (at > since - seconds && at <= since) happens();
        _air.Focus(shot.Lens?.Invoke(since));
        var view = shot.Camera(since);
        // A camera that somebody holds is never quite still, and the ground shakes it when something goes off. In the end it floats.
        var hold = shot == _shots[^1] ? 0 : 1;
        var sway = new Vector3(Mathf.Sin(Time * 1.7f), Mathf.Sin(Time * 2.3f + 1), Mathf.Sin(Time * 1.3f + 2)) * 0.012f * hold;
        var turn = new Vector3(Mathf.Sin(Time * 1.9f), Mathf.Sin(Time * 1.1f + 3), 0) * 0.004f * hold + new Vector3(Mathf.Sin(Time * 61), Mathf.Sin(Time * 73 + 1), Mathf.Sin(Time * 67 + 2)) * _jolt * 0.03f;
        _camera.GlobalTransform = new Transform3D(view.Basis * Basis.FromEuler(turn), view.Origin + sway);
    }

    private Vector3 On(float x, float z, float height = 0) => _session.Map.ToWorld(new SimVector(x, z)) + Vector3.Up * height;

    private static Transform3D Look(Vector3 eye, Vector3 target) => new(Basis.LookingAt(target - eye), eye);

    private Vector3 Gun => On(OpeningBattle.WindowAt.X, OpeningBattle.WindowAt.Y, OpeningBattle.WindowHeight);

    /// <summary>Where a man kneels behind a wall: at the end next to the road.</summary>
    private static SimVector Behind(int wall) => OpeningBattle.WallAt(wall) + new SimVector(IsLeft(wall) ? -0.1f : 0.1f, 1.25f);

    private static bool IsLeft(int wall) => wall % 2 == 0;

    private static float TurnToGun(SimVector place) => Mathf.RadToDeg(MathF.Atan2(OpeningBattle.WindowAt.X - place.X, place.Y - OpeningBattle.WindowAt.Y));

    /// <summary>Several bursts of a few rounds each.</summary>
    private static float[] Bursts(int rounds, params float[] starts) => [.. starts.SelectMany(start => Enumerable.Range(0, rounds).Select(i => start + i * 0.09f))];

    /// <summary>A burst of the machine gun that walks along the ground.</summary>
    private IEnumerable<(float At, Vector3 To)> Sweep(float at, int rounds, float x, float z, float toX, float toZ) => Enumerable.Range(0, rounds).Select(i =>
    {
        var share = rounds > 1 ? i / (rounds - 1f) : 0;
        return (at + i * 0.075f, On(Mathf.Lerp(x, toX, share) + 0.35f * Mathf.Sin(i * 91), Mathf.Lerp(z, toZ, share), 0.05f));
    });

    // The pictures, in their order.

    /// <summary>With the last men of the column. First they are sharp, then what they are heading for.</summary>
    private Shot Marching() => new(March, 30, t => Look(On(100.1f, 141.5f - 0.5f * t, 1.45f), On(100.4f, 100, 1.9f)), Column(ColumnAtStart))
    {
        Lens = t => new(Near: Mathf.Lerp(1, 16, Mathf.SmoothStep(1.8f, 3.6f, t)), Far: Mathf.Lerp(16, 400, Mathf.SmoothStep(1.6f, 3.4f, t)), 0.05f),
    };

    private const float ColumnAtStart = 120.5f;

    /// <summary>The gun opens fire from the window, and the column breaks away to both sides of the road.</summary>
    private Shot UnderFire()
    {
        return new(Contact, 32, t => Look(On(99.6f, 132 - 0.3f * t, 0.75f), On(101 - 0.15f * t, 100, 1.75f)),
        [
            BreakingAway(0, 0.8f, Behind(1)),
            BreakingAway(1, 0.95f, Behind(2) + new SimVector(1, 0)),
            BreakingAway(2, 0.88f, Behind(1) + new SimVector(1.4f, 0.2f)),
            Sliding(3, 1),
            BreakingAway(4, 1.15f, Behind(0) + new SimVector(-1.6f, 0.3f)),
        ])
        {
            Incoming = [.. Sweep(0.45f, 7, 100.2f, 108, 99.2f, 117), .. Sweep(1.35f, 8, 99, 113, 100.6f, 122), .. Sweep(2.3f, 8, 98.4f, 116, 99.2f, 125)],
            Lens = _ => new(Near: 2.5f, Far: 0, 0.05f),
        };
    }

    /// <summary>From behind his shoulder, across the road: I cover, you go.</summary>
    private Shot Signalling()
    {
        var (left, right) = (Behind(0), Behind(1));
        return new(Sign, 36, t => Look(On(91.5f + 0.08f * t, 123.1f - 0.05f * t, 1.6f), On(97.4f, 113, 0.95f)),
            [Actor(3, (t, _) => BodyPose.Signalling(t + 0.1f), new IntroMan.Mark(-2, left.X, left.Y, 75, Stance.Kneeling)), Kneeling(2, right, -60)])
        {
            Incoming = [.. Sweep(0.2f, 6, 100.5f, 112, 98.8f, 118), .. Sweep(1.6f, 6, 99, 108, 100.4f, 115)],
        };
    }

    /// <summary>The one fires at the window, and behind him the other is already on his way to the next wall.</summary>
    private Shot Covering() => new(Cover, 34, t => Look(On(92.5f + 0.1f * t, 122.9f - 0.08f * t, 1.55f), On(99.8f, 109, 1.45f)),
        [Firing(3, 0, Bursts(3, 0.45f, 1.05f, 1.6f, 2.2f, 2.8f)), Runner(2, 1, 3, 101.9f, 1.1f)])
    {
        Incoming = [.. Sweep(0.05f, 5, 100.4f, 113.5f, 101, 110)],
        Events = HitsOnTheHouse(0.65f, 1.25f, 1.8f, 2.4f, 3),
    };

    /// <summary>Now the other way round, and the house is much nearer.</summary>
    private Shot Swapping() => new(Swap, 40, t => Look(On(107.4f - 0.1f * t, 105.2f - 0.08f * t, 1.5f), On(100.4f, 90, 1.7f)),
        [Firing(2, 3, Bursts(3, 0.35f, 0.9f, 1.4f, 1.95f, 2.45f, 3)), Runner(3, 2, 4, 97.4f, 2.6f)])
    {
        Incoming = [.. Sweep(0.02f, 4, 98.8f, 102, 98, 99)],
        Events = HitsOnTheHouse(0.5f, 1.05f, 1.55f, 2.1f, 2.6f, 3.15f),
    };

    /// <summary>From above: left, right, left, right, always towards the house.</summary>
    private Shot SquadBounds()
    {
        const float second = 2.15f;
        return new(Squad, 34, t => Look(On(99.3f, 122 - 2 * t, 8.5f), On(100, 95 - 2 * t, 0.3f)),
        [
            Bounding(5, 0, 0, 2), Bounding(3, 2, 0.15f, 4), Bounding(7, 4, 0.3f, 6),
            Bounding(4, 1, second, 3, Bursts(2, 0.1f, 0.6f, 1.2f, 1.7f)), Bounding(2, 3, second + 0.15f, 5, Bursts(2, 0.35f, 0.85f, 1.45f)), Bounding(6, 5, second + 0.3f, 7, Bursts(2, 0.2f, 0.75f, 1.3f, 1.8f)),
        ])
        {
            Incoming = [.. Sweep(0.3f, 7, 99, 106, 97.6f, 112), .. Sweep(1.3f, 7, 98, 92, 97.4f, 98), .. Sweep(2.5f, 7, 101, 96, 102, 102), .. Sweep(3.5f, 6, 101.4f, 84, 102, 90)],
        };
    }

    /// <summary>The last wall, below the window.</summary>
    private Shot Throwing()
    {
        var place = Behind(7);
        return new(Throw, 40, t => Look(On(102.9f, 81.9f - 0.08f * t, 1.45f), On(105.9f, 68, 2.5f)),
            [Actor(6, (t, _) => BodyPose.KneelThrowing(t - LetsGo + BodyPose.KneelThrowRelease), new IntroMan.Mark(-2, place.X - 0.4f, place.Y + 0.1f, 2, Stance.Kneeling)), Kneeling(4, place + new SimVector(1.7f, 0.1f), 0)])
        {
            Incoming = [.. Sweep(0.15f, 7, 100, 92, 99, 99), .. Sweep(1.2f, 6, 99, 96, 100.4f, 90)],
            Lens = _ => new(Near: 2, Far: 0, 0.04f),
            Events = [(LetsGo, () => _blasts.ShowThrow(On(place.X - 0.6f, place.Y - 0.5f, 1.75f), Gun + new Vector3(0, 0, -1), 1.05f))],
        };
    }

    /// <summary>It flies in.</summary>
    private Shot IntoTheWindow() => new(Window, 24, t => Look(On(103.2f, 75.6f, 1.6f), Gun + new Vector3(0.15f, -0.35f, 0)), [])
    {
        Incoming = [.. Sweep(0.05f, 4, 99, 96, 100, 92)],
        Events = [(0.02f, _blasts.ForgetThrown), (0.04f, () => _blasts.ShowThrow(On(106.7f, 73.4f, 2.5f), Gun + new Vector3(0, -0.1f, -1.2f), 0.8f))],
    };

    /// <summary>A dull blow in the house, and the gun is silent.</summary>
    private Shot Bursting()
    {
        var place = Behind(7);
        return new(Blast, 32, t => Look(On(100.2f, 86 - 0.1f * t, 1.35f), On(104.6f, 68, 3.3f)),
        [
            Actor(6, (t, pose) => BodyPose.Ducking(pose, t - GoesOff + 0.12f), new IntroMan.Mark(-2, place.X - 0.4f, place.Y + 0.1f, 2, Stance.Kneeling)),
            Actor(4, (t, pose) => BodyPose.Ducking(pose, t - GoesOff - 0.06f), new IntroMan.Mark(-2, place.X + 1.3f, place.Y + 0.2f, 0, Stance.Kneeling)),
        ])
        {
            Events =
            [
                (0.02f, _blasts.ForgetThrown),
                (GoesOff, () =>
                {
                    var foot = On(OpeningBattle.WindowAt.X, OpeningBattle.WindowAt.Y).Y;
                    AddChild(new WindowBlast(Gun + new Vector3(0, 0, -0.2f), Vector3.Back, 0.9f, 1.25f, foot));
                    var house = _field.Houses.First(house => house.Building.Contains(OpeningBattle.WindowAt - SimVector.UnitY));
                    // It is built beside the film and appears a moment later, behind the dust.
                    _field.ShowBlownWindow(house, Gun);
                    _jolt = 0.6f;
                }),
            ],
        };
    }

    /// <summary>The picture of the beginning again, only nearer: one after the other they come back on the road.</summary>
    private Shot RoadIsClear()
    {
        var riser = Behind(3);
        return new(Clear, 30, t => Look(On(100.1f, 113.5f - 0.35f * t, 1.45f), On(100.4f, 72, 1.9f)),
        [
            Actor(2, (t, _) => BodyPose.RisingFromKnee(t - 0.3f), new IntroMan.Mark(-2, riser.X - 0.6f, riser.Y, -10, Stance.Kneeling)),
            ReturningTo(98.1f, 3, 4, 1.2f), ReturningTo(100.9f, 4, 5, 0.4f), ReturningTo(98.1f, 5, 6, -0.4f), ReturningTo(100.9f, 6, 7, 0.2f),
        ])
        { Lens = t => new(Near: 5, Far: 0, 0.04f) };
    }

    /// <summary>
    /// The column again. The camera rises from behind it until it looks straight down, always at the middle of the column,
    /// and turns until north is to the right.
    /// </summary>
    private Shot MarchingOn()
    {
        const float middle = (ColumnMen - 1) * ColumnGap / 2;
        const float front = 93;
        return new(Onward, 24, t =>
        {
            var centre = On(99.5f, front + middle + 1.6f - WalkSpeed * t, 1);
            var steepness = Mathf.Lerp(9, 90, Mathf.SmoothStep(0.1f, 3.7f, t));
            var roll = Mathf.SmoothStep(1.3f, 4.2f, t) * 90;
            var turn = new Basis(Vector3.Right, -Mathf.DegToRad(steepness)) * new Basis(Vector3.Back, Mathf.DegToRad(roll));
            return new Transform3D(turn, centre + turn.Z * Mathf.Lerp(23, 38, Mathf.SmoothStep(0.3f, 4, t)));
        }, Column(front));
    }

    // The men.

    /// <summary>Eight men on both sides of the road, always by turns. The last one goes on the left.</summary>
    private IntroMan[] Column(float front) =>
    [
        .. Enumerable.Range(0, ColumnMen).Select(i =>
        {
            const float until = 12;
            var z = front + i * ColumnGap;
            return Actor(i, (t, _) => BodyPose.Marching(t, i), new(-2.5f, Lane(i), z + 2.5f * WalkSpeed), new(until, Lane(i), z - until * WalkSpeed));
        }),
    ];

    private static float Lane(int man) => man % 2 == 1 ? 98.1f : 100.9f;

    /// <summary>Where a man of the column is when the gun opens fire.</summary>
    private static SimVector InColumn(int man) => new(Lane(man), ColumnAtStart + man * ColumnGap - WalkSpeed * (Contact - March));

    private IntroMan Actor(int number, Func<float, BodyPose, BodyPose> acting, params IntroMan.Mark[] marks) => new(_session.Map, number, _uniform, marks) { Acting = acting };

    private IntroMan Kneeling(int number, SimVector place, float turn) => new(_session.Map, number, _uniform, [new(-2, place.X, place.Y, turn, Stance.Kneeling)]);

    /// <summary>Over the wall at the window.</summary>
    private IntroMan Firing(int number, int wall, float[] shots)
    {
        var place = Behind(wall);
        return new(_session.Map, number, _uniform, [new(-2, place.X, place.Y, TurnToGun(place), Stance.Kneeling, 1.4f)]) { Effort = 0.6f, Shots = shots, Target = Gun };
    }

    /// <summary>He marches until that second, then runs out of the picture to his cover.</summary>
    private IntroMan BreakingAway(int man, float at, SimVector to)
    {
        var from = InColumn(man) - new SimVector(0, WalkSpeed * at);
        return new(_session.Map, man, _uniform, [new(-2, from.X, from.Y), new(at, from.X, from.Y - 0.5f), new(20, to.X, to.Y)])
        {
            Way = t => BodyPose.BreakingAwayWay(t - at),
            Acting = (t, pose) => BodyPose.Blend(BodyPose.Marching(t + Contact - March, man), pose, Mathf.SmoothStep(at, at + 0.35f, t)),
        };
    }

    /// <summary>The nearest one: he ducks, runs and slides on his side behind the first wall.</summary>
    private IntroMan Sliding(int man, float at)
    {
        const float straight = 0.4f;
        var from = InColumn(man) - new SimVector(0, WalkSpeed * at);
        var cover = Behind(0);
        var (way, back) = (BodyPose.CoverWay(BodyPose.CoverSeconds) - straight, from.Y - straight - cover.Y);
        return new(_session.Map, man, _uniform, [new(-2, from.X, from.Y), new(at, from.X, from.Y - straight), new(20, from.X - MathF.Sqrt(way * way - back * back), cover.Y)])
        {
            Slides = true,
            Way = t => BodyPose.CoverWay(Mathf.Min(t - at, BodyPose.CoverSeconds)),
            Acting = (t, _) => t < at ? BodyPose.Marching(t + Contact - March, man) : BodyPose.Blend(BodyPose.Marching(t + Contact - March, man), BodyPose.TakingCover(t - at), Mathf.SmoothStep(at, at + 0.2f, t)),
        };
    }

    /// <summary>He is already running when the picture begins, so many metres after he left his wall, and goes behind the next one on his side.</summary>
    private IntroMan Runner(int number, int from, int to, float lane, float ahead)
    {
        var (start, end) = (Behind(from), Behind(to));
        return new(_session.Map, number, _uniform, [new(-2, lane, start.Y), new(1, lane, end.Y + 1.6f), new(20, end.X, end.Y, 0, Stance.Kneeling)])
        {
            Way = t => Mathf.Min(BodyPose.RunWay(t) + ahead, start.Y - end.Y - 1.6f + new SimVector(end.X - lane, 1.6f).Length()),
        };
    }

    /// <summary>He leaves his wall at that second, runs along the road and kneels behind the next one on his side.</summary>
    private IntroMan Bounding(int number, int from, float at, int to, float[]? shots = null)
    {
        var (start, end) = (Behind(from), Behind(to));
        var lane = IsLeft(from) ? 97.2f : 101.8f;
        IntroMan.Mark[] marks = [new(-2, start.X, start.Y, TurnToGun(start), Stance.Kneeling, 1.4f), new(0, lane, start.Y - 1.6f), new(0, lane, end.Y + 1.2f), new(20, end.X, end.Y, TurnToGun(end), Stance.Kneeling)];
        var length = marks.Zip(marks.Skip(1), (a, b) => new SimVector(b.X - a.X, b.Z - a.Z).Length()).Sum();
        return new(_session.Map, number, _uniform, marks) { Effort = 0.8f, Way = t => Mathf.Clamp(BodyPose.SetOffWay(t - at + 0.2f), 0, length), Shots = shots ?? [], Target = Gun };
    }

    /// <summary>He comes out from behind a wall at a walk and turns into his lane. So many metres of the way are behind him when the picture begins.</summary>
    private IntroMan ReturningTo(float lane, int man, int wall, float ahead)
    {
        var from = Behind(wall);
        return new(_session.Map, man, _uniform, [new(-2, from.X, from.Y + 0.2f), new(0, lane, from.Y - 1.4f), new(20, lane, from.Y - 30)])
        {
            Way = t => BodyPose.MarchWay(t) + ahead,
            Acting = (t, _) => BodyPose.Marching(t + man, man),
        };
    }

    private (float, Action)[] HitsOnTheHouse(params float[] seconds) =>
        [.. seconds.Select((at, i) => (at, (Action)(() => _blasts.RaiseDust(Gun + new Vector3(0.7f * Mathf.Sin(i * 5 + 1), 0.4f * Mathf.Sin(i * 3), 0.15f), 0.16f))))];
}
