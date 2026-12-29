using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Bounding.Sim;
using Godot;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

/// <summary>
/// Makes the battle audible: shots, passing bullets, impacts, explosions, reloading, steps, digging
/// and shouts. It only hears what the snapshot tells, so no sound betrays more than the player may
/// know.
/// </summary>
public partial class BattleSound(IGameSession session) : Node3D
{
    private const float SpeedOfSound = 343;

    /// <summary>Between these distances one layer of a shot takes over from the one before.</summary>
    private static readonly (float From, float To) CloseToMid = (12, 45);
    private static readonly (float From, float To) MidToFar = (70, 150);

    /// <summary>Between these distances a shout loses its clear part to the air.</summary>
    private static readonly (float From, float To) NearToFarCall = (20, 80);

    /// <summary>In decibels. From above, a shout would otherwise be lost altogether.</summary>
    private const float FarCallLift = 2;

    /// <summary>Two men with the same voice who shout the same at once would sound like one machine.</summary>
    private const float SecondsBetweenSameCalls = 0.8f;

    /// <summary>How far away an enemy is assumed who shoots without being seen.</summary>
    private const float UnseenShooter = 130;

    private const float CrackDistance = 30;
    private const float RicochetChance = 0.15f;

    private const float CasingDistance = 14;

    /// <summary>So long after the strike the picture may still take to show a house falling in.</summary>
    private const float SecondsToCollapse = 2.5f;
    private const float StrikeRange = 30;

    /// <summary>Explosions press everything else down, like shots nearby, but shots never cut them short.</summary>
    private readonly Voices _blasts = new(12, "CloseShots", direction: 0.6f);
    private readonly Voices _rubble = new(12, "Bullets", direction: 0.6f);
    private readonly Voices _closeShots = new(24, "CloseShots");
    private readonly Voices _shots = new(40, "Shots");
    private readonly Voices _tails = new(20, "Shots", direction: 0.4f);
    private readonly Voices _bullets = new(28, "Bullets");
    private readonly Voices _men = new(20, "Men");
    private readonly Voices _calls = new(10, "Calls");
    private readonly Voices _farCalls = new(10, "FarCalls", direction: 0.7f);
    private readonly AudioListener3D _ear = new();
    private readonly List<Pending> _pending = [];
    private readonly Dictionary<int, float> _strides = [];
    private readonly Dictionary<Sound, double> _lastCalls = [];
    private readonly Dictionary<int, double> _strokes = [];
    private readonly List<(SimVector Place, double Time)> _strikes = [];
    private double _time;
    private Task _loading = Task.CompletedTask;

    /// <summary>A sound that is still on its way to the ear.</summary>
    private sealed record Pending(Voices Voices, Sound Sound, Vector3 Place, float Volume, float Pitch)
    {
        public float Wait { get; set; }
    }

    public override void _Ready()
    {
        AddChild(_blasts);
        AddChild(_rubble);
        AddChild(_closeShots);
        AddChild(_shots);
        AddChild(_tails);
        AddChild(_bullets);
        AddChild(_men);
        AddChild(_calls);
        AddChild(_farCalls);
        AddChild(_ear);
        _ear.MakeCurrent();
        MoveEar();
        session.Ticked += Listen;
        _loading = Task.Run(Sounds.LoadForBattle);
    }

    public override void _ExitTree()
    {
        session.Ticked -= Listen;
        // Nothing may still be loading when the game itself goes.
        _loading.Wait();
    }

    public override void _Process(double delta)
    {
        _time += delta;
        MoveEar();
        foreach (var sound in _pending)
        {
            sound.Wait -= (float)delta;
            if (sound.Wait <= 0) sound.Voices.Play(sound.Sound, sound.Place, sound.Volume, sound.Pitch);
        }
        _pending.RemoveAll(sound => sound.Wait <= 0);
    }

    /// <summary>
    /// At the camera itself a fight would always be faint and in the middle, so the ear hangs
    /// closer to the ground. Zoomed in it is right among the men, zoomed out it stays far above
    /// and hears the rumble of the whole battlefield.
    /// </summary>
    private void MoveEar()
    {
        if (GetViewport().GetCamera3D() is not { } camera) return;
        var ahead = -camera.GlobalBasis.Z;
        var drop = camera.GlobalPosition.Y - session.Map.HeightAt(camera.GlobalPosition.ToSim());
        var distance = drop / Mathf.Max(0.2f, -ahead.Y);
        var share = Mathf.Lerp(0.7f, 0.3f, Mathf.Clamp(distance / 130, 0, 1));
        _ear.GlobalTransform = new Transform3D(camera.GlobalBasis, camera.GlobalPosition + ahead * distance * share);
    }

    private void Listen(Snapshot snapshot)
    {
        var before = session.Previous.Soldiers.ToDictionary(soldier => soldier.Id);
        foreach (var soldier in snapshot.Soldiers)
        {
            if (!before.TryGetValue(soldier.Id, out var last)) continue;
            if (!soldier.IsAboard) HearSteps(last, soldier);
            if (soldier.Gesture == Gesture.Digging) HearWork(snapshot, soldier);
            if (soldier.Details?.SpareMagazines < last.Details?.SpareMagazines)
                Send(_men, soldier.Weapon == WeaponType.MachineGun ? Sounds.MachineGunReload : Sounds.Reload, session.Map.ToWorld(soldier.Position) + Vector3.Up);
        }
        foreach (var cloud in snapshot.Smoke)
            if (session.Previous.Smoke.All(known => known.Centre != cloud.Centre))
                Send(_bullets, Sounds.Smoke, new Vector3(cloud.Centre.X, cloud.Centre.Y, cloud.Centre.Z));
        foreach (var simEvent in snapshot.Events)
        {
            if (simEvent is ShotEvent shot) HearShot(shot);
            if (simEvent is CasualtyEvent { Wound: >= Wound.Critical } casualty) HearFall(snapshot, casualty.SoldierId);
            if (simEvent is CallEvent call) HearCall(snapshot, call);
            if (simEvent is BlastEvent blast) HearBlast(blast);
            if (simEvent is IncomingEvent coming) Send(_blasts, Sounds.Incoming, new Vector3(coming.Position.X, coming.Position.Y + 12, coming.Position.Z));
            // Steel tells a hit from one beside the vehicle, and whether it went through.
            if (simEvent is ArmourEvent hit) Send(_blasts, hit.IsThrough ? Sounds.ArmourHit : Sounds.ArmourBounce, new Vector3(hit.Position.X, hit.Position.Y, hit.Position.Z));
            if (simEvent is RocketEvent { SoldierId: >= 0 } rocket) HearLaunch(rocket.From);
            if (simEvent is MortarEvent bomb) HearLaunch(bomb.From);
            if (simEvent is CannonEvent { SoldierId: >= 0 } shell) SendBlast(Sounds.Cannon, new Vector3(shell.From.X, shell.From.Y, shell.From.Z));
        }
        HearHouses(snapshot);
    }

    /// <summary>A launcher or a mortar goes off with a bang like that of a small charge. Out of sight only the hit is heard.</summary>
    private void HearLaunch(System.Numerics.Vector3 from)
    {
        var place = new Vector3(from.X, from.Y, from.Z);
        SendBlast(Sounds.Grenade, place, -5);
    }

    private void HearBlast(BlastEvent blast)
    {
        var place = new Vector3(blast.Position.X, blast.Position.Y, blast.Position.Z);
        _strikes.Add((place.ToSim(), _time));
        var isHeavy = blast.Explosive is Explosive.Shell or Explosive.TankShell or Explosive.TankMine;
        var sound = isHeavy ? Sounds.Shell : Sounds.Grenade;
        SendBlast(sound, place, blast.Explosive is Explosive.TankShell or Explosive.TankMine ? -5 : 0);
        // Earth and stones take their time to come down again, and not all in the same place.
        for (var i = 0; i < (blast.Explosive == Explosive.Shell ? 4 : isHeavy ? 2 : 1); i++)
        {
            var angle = GD.Randf() * Mathf.Tau;
            var spread = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * (isHeavy ? 3 + i * 3 : 1);
            Send(_rubble, sound.Debris, place + spread, -2 * i, wait: (isHeavy ? 0.7f : 0.35f) + i * 0.45f);
        }
    }

    /// <summary>The blend of what is heard of an explosion nearby and from afar.</summary>
    private void SendBlast(BlastSound sound, Vector3 place, float volume = 0)
    {
        var far = Progress(_ear.GlobalPosition.DistanceTo(place), (sound.From, sound.To));
        if (far < 1) Send(_blasts, sound.Close, place, Mathf.LinearToDb(Mathf.Sqrt(1 - far)) + volume);
        if (far > 0) Send(_blasts, sound.Far, place, Mathf.LinearToDb(Mathf.Sqrt(far)) + volume);
    }

    /// <summary>
    /// A house is heard falling in when that is seen to happen. One that is only found in ruins later
    /// stays silent, which is why something must have gone off there just before.
    /// </summary>
    private void HearHouses(Snapshot snapshot)
    {
        _strikes.RemoveAll(strike => _time - strike.Time > SecondsToCollapse);
        if (_strikes.Count == 0) return;
        foreach (var wreck in snapshot.Wrecks)
        {
            if (wreck.Kind != WreckKind.House || wreck.Damage < 1 || session.Previous.Wrecks.Contains(wreck)) continue;
            if (session.Map.Buildings.Find(house => house.X == wreck.X && house.Z == wreck.Z) is not { } house) continue;
            var middle = new SimVector(house.X + house.Width / 2f, house.Z + house.Depth / 2f);
            if (_strikes.Any(strike => SimVector.Distance(strike.Place, middle) < StrikeRange))
                Send(_rubble, Sounds.Collapse, session.Map.ToWorld(middle) + Vector3.Up * 2);
        }
    }

    /// <summary>Everyone keeps his own pace, and nobody digs like a machine.</summary>
    private void HearWork(Snapshot snapshot, in SoldierState soldier)
    {
        var place = soldier.Position;
        if (!_strokes.TryGetValue(soldier.Id, out var next)) next = _time + GD.Randf() * 1.5f;
        else if (_time >= next)
        {
            var site = snapshot.Works.Where(work => work.Progress < 1)
                .OrderBy(work => SimVector.DistanceSquared(place, new SimVector(work.X + 0.5f, work.Z + 0.5f))).FirstOrDefault();
            var isStacking = site.Kind is WorkKind.Sandbags or WorkKind.Wire or WorkKind.TankTrap or WorkKind.DroneNet;
            Send(_men, isStacking ? Sounds.Sandbag : Sounds.Dig, session.Map.ToWorld(place));
            next = _time + (isStacking ? 3.2f : 2.1f) + GD.Randf() * 1.1f;
        }
        _strokes[soldier.Id] = next;
    }

    private void HearShot(ShotEvent shot)
    {
        var from = new Vector3(shot.From.X, shot.From.Y, shot.From.Z);
        var to = new Vector3(shot.To.X, shot.To.Y, shot.To.Z);
        // The start of an unseen enemy's shot is not known, only the direction it came from.
        var muzzle = shot.SoldierId >= 0 ? from : to + (from - to).Normalized() * UnseenShooter;
        // Ticks are coarse. Without a little disorder two men would fire at exactly the same time.
        var disorder = shot.Weapon == WeaponType.MachineGun ? 0.008f : 0.045f;
        HearMuzzle(shot.Weapon, muzzle, GD.Randf() * disorder);

        // Seen and heard together with the streak and the dust.
        var flight = from.DistanceTo(to) / FireEffects.BulletSpeed;
        HearBullet(from, to);
        if (shot.HitSomeone)
        {
            Send(_bullets, Sounds.HitBody, to, wait: flight);
            return;
        }
        var impact = ImpactAt(to);
        Send(_bullets, impact, to, wait: flight);
        if (impact == Sounds.HitStone && GD.Randf() < RicochetChance) Send(_bullets, Sounds.Ricochet, to, wait: flight);
    }

    private void HearMuzzle(WeaponType weapon, Vector3 place, float wait)
    {
        var sound = weapon == WeaponType.MachineGun ? Sounds.MachineGun : Sounds.Rifle;
        var distance = _ear.GlobalPosition.DistanceTo(place);
        var pastClose = Progress(distance, CloseToMid);
        var pastMid = Progress(distance, MidToFar);
        SendLayer(_closeShots, sound.Close, 1 - pastClose);
        SendLayer(_shots, sound.Mid, pastClose * (1 - pastMid));
        SendLayer(_shots, sound.Far, pastMid);
        // The far recordings carry their own echo.
        SendLayer(_tails, sound.Tail, 1 - pastMid);
        if (distance < CasingDistance) Send(_men, Sounds.Casing, place + Vector3.Down, wait: wait + 0.45f + GD.Randf() * 0.2f);

        void SendLayer(Voices voices, Sound layer, float share)
        {
            if (share > 0.01f) Send(voices, layer, place, Mathf.LinearToDb(Mathf.Sqrt(share)), wait);
        }
    }

    private static float Progress(float distance, (float From, float To) change) =>
        Mathf.Clamp(Mathf.InverseLerp(change.From, change.To, distance), 0, 1);

    /// <summary>The crack of a bullet comes from the point of its way that is closest to the ear.</summary>
    private void HearBullet(Vector3 from, Vector3 to)
    {
        var closest = Geometry3D.GetClosestPointToSegment(_ear.GlobalPosition, from, to);
        var flown = from.DistanceTo(closest);
        if (flown < 12 || closest.DistanceTo(to) < 3 || closest.DistanceTo(_ear.GlobalPosition) > CrackDistance) return;
        Send(_bullets, Sounds.Crack, closest, wait: flown / FireEffects.BulletSpeed);
    }

    private Sound ImpactAt(Vector3 place) => IsOnArmour(place) ? Sounds.ArmourPing : session.Map.TerrainAt(place.ToSim()) switch
    {
        Terrain.Building or Terrain.Window or Terrain.Door or Terrain.Breach or Terrain.Rubble or Terrain.Stump
            or Terrain.LowWall or Terrain.Road => Sounds.HitStone,
        Terrain.Tree or Terrain.FallenTree or Terrain.Hedge => Sounds.HitWood,
        _ => Sounds.HitGround,
    };

    private bool IsOnArmour(Vector3 place)
    {
        const float margin = 0.4f;
        foreach (var vehicle in session.Current.Vehicles)
        {
            var values = Balance.Default.Vehicles[vehicle.Type];
            var (ahead, offset) = (Formations.Direction(vehicle.Facing), place.ToSim() - vehicle.Position);
            var (along, aside) = (SimVector.Dot(offset, ahead), SimVector.Dot(offset, new SimVector(-ahead.Y, ahead.X)));
            if (Mathf.Abs(along) < values.Length / 2 + margin && Mathf.Abs(aside) < values.Width / 2 + margin
                && place.Y - session.Map.ToWorld(vehicle.Position).Y is > 0.25f and var height && height < values.Height + margin) return true;
        }
        return false;
    }

    private void HearFall(Snapshot snapshot, int soldierId)
    {
        foreach (var soldier in snapshot.Soldiers)
            if (soldier.Id == soldierId) Send(_men, Sounds.Fall, session.Map.ToWorld(soldier.Position), wait: 0.35f);
    }

    private void HearCall(Snapshot snapshot, CallEvent call)
    {
        if (Shouts.Of(call.Text, call.SoldierId) is not { } shout) return;
        if (_lastCalls.TryGetValue(shout, out var last) && _time - last < SecondsBetweenSameCalls) return;
        _lastCalls[shout] = _time;
        foreach (var soldier in snapshot.Soldiers)
        {
            if (soldier.Id != call.SoldierId) continue;
            var mouth = session.Map.ToWorld(soldier.Position) + Vector3.Up * soldier.Height;
            var far = Progress(_ear.GlobalPosition.DistanceTo(mouth), NearToFarCall);
            var pitch = Shouts.PitchOf(soldier.Id);
            if (far < 1) Send(_calls, shout, mouth, Mathf.LinearToDb(Mathf.Sqrt(1 - far)), pitch: pitch);
            if (far > 0) Send(_farCalls, shout, mouth, Mathf.LinearToDb(Mathf.Sqrt(far)) + FarCallLift, pitch: pitch);
        }
    }

    /// <summary>One sound for every step on the ground covered, so that the pace is right by itself.</summary>
    private void HearSteps(in SoldierState last, in SoldierState now)
    {
        if (now.Activity == Activity.Idle) return;
        var isCrawling = now.Stance == Stance.Prone;
        var length = isCrawling ? 0.6f : now.Activity == Activity.Running ? 1.25f : 0.75f;
        var stride = _strides.GetValueOrDefault(now.Id, now.Id % 5 * 0.2f * length) + SimVector.Distance(last.Position, now.Position);
        if (stride >= length)
        {
            stride %= length;
            var quiet = now.Activity == Activity.Running || isCrawling ? 0 : now.Stance == Stance.Standing ? -5 : -9;
            Send(_men, isCrawling || now.Activity == Activity.Climbing ? Sounds.Rustle : StepOn(now.Position),
                session.Map.ToWorld(now.Position), quiet, GD.Randf() * 0.04f);
            // Whoever runs is heard by his gear as well.
            if (now.Activity == Activity.Running && !isCrawling && GD.Randf() < 0.4f)
                Send(_men, Sounds.Rustle, session.Map.ToWorld(now.Position) + Vector3.Up, -3);
        }
        _strides[now.Id] = stride;
    }

    private Sound StepOn(SimVector place) => session.Map.TerrainAt(place) switch
    {
        Terrain.Road => Sounds.StepRoad,
        Terrain.Field => Sounds.StepDirt,
        _ => Sounds.StepGrass,
    };

    /// <summary>Sound needs its time: a shot 100 metres away is heard 0.3 seconds after the flash.</summary>
    private void Send(Voices voices, Sound sound, Vector3 place, float volume = 0, float wait = 0, float pitch = 1)
    {
        var distance = _ear.GlobalPosition.DistanceTo(place);
        if (distance > sound.Range) return;
        _pending.Add(new Pending(voices, sound, place, volume, pitch) { Wait = wait + distance / SpeedOfSound });
    }
}
