using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

/// <summary>The armoured vehicles the player sees, own ones and enemies.</summary>
public partial class VehicleView(IGameSession session, ArmyView army) : Node3D
{
    private const float MostSteering = 0.5f;
    private const float RampRange = 9;

    /// <summary>For so long the gun stays raised as it was for the last shot, and so fast it moves.</summary>
    private const float HoldsAimSeconds = 2.5f;
    private const float RiseSpeed = 8;
    private const float Lowest = -0.14f, Highest = 0.35f, HighestAtDrones = 1.4f;

    /// <summary>Metres between the axles that steer and those that do not.</summary>
    private const float Wheelbase = 3.4f;

    private sealed class Shown(VehicleType type, VehicleModel model, VehicleSound? sound, MeshInstance3D ring)
    {
        public VehicleType Type { get; } = type;
        public VehicleModel Model { get; } = model;
        public VehicleSound? Sound { get; } = sound;
        public MeshInstance3D Ring { get; } = ring;
        public float Facing { get; set; }
        public float Aim { get; set; }
        public float Steering { get; set; }

        /// <summary>How far the gun is raised, in radians, how far it was for the last shot, and how long ago that was.</summary>
        public float Rise { get; set; }
        public float ShotRise { get; set; }
        public float SinceShot { get; set; } = 100;
    }

    private readonly Dictionary<int, Shown> _vehicles = [];
    private readonly Material _selected = WorldSpace.OutlinedMarker(Colors.White);

    /// <summary>What to say about the vehicle of a squad in its line of the list, or null when it has none.</summary>
    public static string? StateOf(Snapshot snapshot, int squad) => Of(snapshot, squad) is { Damage: > 0 } vehicle ? Words.Of($"Beschädigt, {Percent(vehicle)} %") : null;

    /// <summary>The vehicle and its crew in one line, or null when the squad is on foot. Passengers only hear that they ride along.</summary>
    public static string? Describe(Snapshot snapshot, IReadOnlyList<SoldierState> crew)
    {
        if (crew.Count == 0) return null;
        if (Of(snapshot, crew[0].SquadId) is not { } vehicle) return !crew.All(man => man.IsAboard) ? null
            : snapshot.Vehicles.Any(ride => ride.Type == VehicleType.FightingVehicle && ride.Aboard > 0 && SimVector.Distance(ride.Position, crew[0].Position) < 1) ? "Fährt im Schützenpanzer mit." : "Fährt im Transportpanzer mit.";
        var doing = MathF.Abs(vehicle.Speed) > 0.3f ? "Fährt" : "Steht";
        var state = vehicle.Damage > 0 ? Words.Of($"zu {Percent(vehicle)} % beschädigt") : "unbeschädigt";
        var riders = vehicle.Aboard > 0 ? Words.Of($", {vehicle.Aboard} fahren mit") : "";
        var rounds = crew[0].Details is { } gunner ? Words.Of($" {gunner.Rounds} Schuss geladen, {gunner.SpareMagazines} Gurte in Reserve{crew[0].Gear switch
        {
            GearType.Cannon => Words.Of($", {gunner.GearLeft} Panzergranaten"),
            GearType.Autocannon or GearType.AirGun => Words.Of($", {gunner.GearLeft} Sprenggranaten"),
            _ => "",
        }}.") : "";
        return Words.Of($"{ArmyView.TypeName(SquadOf(vehicle.Type))}, {crew.Count} Mann Besatzung{riders}. {doing}, {state}.{rounds}");
    }

    private static SquadType SquadOf(VehicleType type) => type switch
    {
        VehicleType.Tank => SquadType.Tank,
        VehicleType.FightingVehicle => SquadType.FightingVehicle,
        VehicleType.AntiAir => SquadType.AntiAir,
        _ => SquadType.Carrier,
    };

    private static int Percent(in VehicleState vehicle) => Mathf.Max(1, Mathf.RoundToInt(vehicle.Damage * 100));

    private static VehicleState? Of(Snapshot snapshot, int squad)
    {
        foreach (var vehicle in snapshot.Vehicles)
            if (vehicle.SquadId == squad && !vehicle.IsWreck) return vehicle;
        return null;
    }

    public override void _Ready() => session.Ticked += NoticeShots;

    public override void _ExitTree() => session.Ticked -= NoticeShots;

    /// <summary>The muzzle of the gun that the man fires who commands the vehicle, or null when he is in none.</summary>
    public Vector3? MuzzleOf(int soldier) => ManOf(soldier)?.Model.Muzzle.GlobalPosition;

    /// <summary>The carrier somebody at this place gets into or out of, or null.</summary>
    public VehicleModel? CarrierNear(Vector3 place) => _vehicles.Values.Select(shown => shown.Model)
        .Where(model => model is { IsWreck: false, HasRamp: true } && model.Position.DistanceTo(place) < RampRange).MinBy(model => model.Position.DistanceTo(place));

    private Shown? ManOf(int soldier)
    {
        foreach (var man in session.Current.Soldiers)
        {
            if (man.Id != soldier) continue;
            return man.IsAboard && Of(session.Current, man.SquadId) is { } vehicle ? _vehicles.GetValueOrDefault(vehicle.Id) : null;
        }
        return null;
    }

    private void NoticeShots(Snapshot snapshot)
    {
        foreach (var simEvent in snapshot.Events)
        {
            // The machine gun of a tank sits beside the cannon and does not shake it.
            if (simEvent is ShotEvent shot && ManOf(shot.SoldierId) is { Type: VehicleType.Carrier } carrier) carrier.Model.Fire();
            if (simEvent is not CannonEvent shell || ManOf(shell.SoldierId) is not { } shooter) continue;
            shooter.Model.Fire();
            var way = shell.To - shell.From;
            var rise = MathF.Atan2(way.Y, MathF.Sqrt(way.X * way.X + way.Z * way.Z));
            (shooter.ShotRise, shooter.SinceShot) = (Mathf.Clamp(rise, Lowest, shooter.Type == VehicleType.AntiAir ? HighestAtDrones : Highest), 0);
        }
    }

    public override void _Process(double delta)
    {
        var before = session.Previous.Vehicles.ToDictionary(vehicle => vehicle.Id);
        var seen = new HashSet<int>();
        foreach (var vehicle in session.Current.Vehicles)
        {
            seen.Add(vehicle.Id);
            try
            {
                Show(vehicle, before.GetValueOrDefault(vehicle.Id, vehicle), before.ContainsKey(vehicle.Id), (float)delta);
            }
            catch (Exception problem)
            {
                Faults.Note(problem);
            }
        }
        foreach (var id in _vehicles.Keys.Where(id => !seen.Contains(id)).ToList())
        {
            _vehicles[id].Sound?.FadeOut(this);
            _vehicles[id].Model.QueueFree();
            _vehicles.Remove(id);
        }
    }

    /// <param name="isFresh">Whether it was already in view a step before.</param>
    private void Show(in VehicleState vehicle, in VehicleState last, bool isFresh, float delta)
    {
        var position = SimVector.Lerp(last.Position, vehicle.Position, session.Blend);
        var facing = Mathf.LerpAngle(last.Facing, vehicle.Facing, session.Blend);
        if (!_vehicles.TryGetValue(vehicle.Id, out var shown)) _vehicles[vehicle.Id] = shown = Add(vehicle, facing);
        Lay(shown, vehicle, position, facing, delta);
        // Seen from above the simulation counts angles to the right, the model to the left.
        var aim = facing - Mathf.LerpAngle(last.TurretFacing, vehicle.TurretFacing, session.Blend);
        shown.SinceShot += delta;
        shown.Rise = Mathf.Lerp(shown.Rise, shown.SinceShot < HoldsAimSeconds ? shown.ShotRise : 0, 1 - Mathf.Exp(-RiseSpeed * delta));
        shown.Model.Aim(aim, shown.Rise);
        if (delta > 0 && shown.Sound is { } sound) sound.TurretSpeed = Mathf.Abs(Mathf.AngleDifference(shown.Aim, aim)) / delta;
        shown.Aim = aim;
        shown.Model.Damage = vehicle.Damage;
        shown.Model.IsOpen = vehicle.IsOpen;
        shown.Model.Seated = vehicle.Aboard;
        shown.Ring.Visible = !vehicle.IsWreck && vehicle.Player == session.Player && army.Selected.Contains(vehicle.SquadId);
        if (!vehicle.IsWreck || shown.Model.IsWreck) return;
        // One that only now comes into view has burnt out long ago.
        shown.Model.BurnOut(longAgo: !isFresh);
        shown.Sound?.BurnOut(isFresh ? VehicleModel.BurnSeconds : 0);
    }

    private Shown Add(in VehicleState vehicle, float facing)
    {
        var values = Balance.Default.Vehicles[vehicle.Type];
        var model = new VehicleModel(KindOf(vehicle.Type), vehicle.Player == session.Player);
        AddChild(model);
        VehicleSound? sound = null;
        if (!vehicle.IsWreck) model.AddChild(sound = new VehicleSound(KindOf(vehicle.Type)) { Position = Vector3.Up });
        var ring = new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.97f, OuterRadius = 1, Rings = 48, RingSegments = 6 },
            MaterialOverride = _selected,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Scale = new Vector3(values.Length / 2 + 0.7f, 1, values.Width / 2 + 1),
            Position = Vector3.Up * 0.12f,
            Visible = false,
        };
        model.AddChild(ring);
        model.Position = session.Map.ToWorld(vehicle.Position);
        return new Shown(vehicle.Type, model, sound, ring) { Facing = facing, Aim = facing - vehicle.TurretFacing };
    }

    private static VehicleKind KindOf(VehicleType type) => type switch
    {
        VehicleType.Carrier => VehicleKind.Carrier,
        VehicleType.Tank => VehicleKind.Tank,
        VehicleType.FightingVehicle => VehicleKind.FightingVehicle,
        VehicleType.AntiAir => VehicleKind.AntiAir,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "No model for this vehicle."),
    };

    /// <summary>It lies on the ground as that rises and falls under its axles and under its flanks.</summary>
    private void Lay(Shown shown, in VehicleState vehicle, SimVector position, float facing, float seconds)
    {
        var values = Balance.Default.Vehicles[vehicle.Type];
        var ahead = Formations.Direction(facing);
        var across = new SimVector(-ahead.Y, ahead.X);
        Vector3 At(float along, float aside) => session.Map.ToWorld(position + ahead * along * (values.Length / 2 - 1) + across * aside * (values.Width / 2 - 0.3f));
        Vector3 frontLeft = At(1, -1), frontRight = At(1, 1), backLeft = At(-1, -1), backRight = At(-1, 1);
        var along = (frontLeft + frontRight - backLeft - backRight).Normalized();
        var side = (frontRight + backRight - frontLeft - backLeft).Normalized();
        var middle = (frontLeft + frontRight + backLeft + backRight) / 4;
        // Taken from the picture, so that the engine idles as well while the battle is held.
        var moved = middle - shown.Model.Position;
        if (seconds > 0 && shown.Sound is { } sound) sound.Speed = moved.Length() / seconds;
        if (!shown.Model.IsWreck)
        {
            var driven = moved.Dot(along);
            var turned = Mathf.AngleDifference(shown.Facing, facing);
            // The wheels on the inside of a bend have less ground to cover.
            var steering = Mathf.Abs(driven) > 0.001f ? Mathf.Clamp(-turned * Wheelbase / driven, -MostSteering, MostSteering) : 0;
            shown.Steering = Mathf.Lerp(shown.Steering, steering, 1 - Mathf.Exp(-6 * seconds));
            shown.Model.Drive(driven + turned * values.Width / 2, driven - turned * values.Width / 2, shown.Steering);
        }
        shown.Facing = facing;
        shown.Model.Transform = new Transform3D(new Basis(along, side.Cross(along), side).Orthonormalized(), middle);
    }
}
