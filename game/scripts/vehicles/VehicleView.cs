using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

/// <summary>The armoured vehicles the player sees, own ones and enemies, with smoke over those that are hit.</summary>
public partial class VehicleView(IGameSession session, ArmyView army) : Node3D
{
    private const int MostPuffs = 512;
    private const float PuffSeconds = 5;
    private const float BurnsFor = 120;

    private sealed class Shown(VehicleModel model, EngineSound? engine, MeshInstance3D ring)
    {
        public VehicleModel Model { get; } = model;
        public EngineSound? Engine { get; set; } = engine;
        public MeshInstance3D Ring { get; } = ring;
        public bool IsWreck { get; set; }

        /// <summary>Since when it burns, in seconds of the match.</summary>
        public float BurntAt { get; set; }
    }

    private readonly Dictionary<int, Shown> _vehicles = [];
    private readonly Material _selected = WorldSpace.OutlinedMarker(Colors.White);
    private readonly MultiMesh _smoke = new()
    {
        TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
        UseColors = true,
        Mesh = new QuadMesh { Size = Vector2.One * 2, Material = WorldMaterials.Smoke() },
        InstanceCount = MostPuffs,
        VisibleInstanceCount = 0,
    };

    /// <summary>What to say about the vehicle of a squad in its line of the list, or null when it has none.</summary>
    public static string? StateOf(Snapshot snapshot, int squad) => Of(snapshot, squad) is { Damage: > 0 } vehicle ? $"Beschädigt, {Percent(vehicle)} %" : null;

    /// <summary>The vehicle and its crew in one line, or null when the squad is on foot.</summary>
    public static string? Describe(Snapshot snapshot, IReadOnlyList<SoldierState> crew)
    {
        if (crew.Count == 0 || Of(snapshot, crew[0].SquadId) is not { } vehicle) return null;
        var doing = MathF.Abs(vehicle.Speed) > 0.3f ? "Fährt" : "Steht";
        var state = vehicle.Damage > 0 ? $"zu {Percent(vehicle)} % beschädigt" : "unbeschädigt";
        var rounds = crew[0].Details is { } gunner ? $" {gunner.Rounds} Schuss geladen, {gunner.SpareMagazines} Gurte in Reserve." : "";
        return $"{ArmyView.TypeName(SquadType.Carrier)}, {crew.Count} Mann an Bord. {doing}, {state}.{rounds}";
    }

    private static int Percent(in VehicleState vehicle) => Mathf.Max(1, Mathf.RoundToInt(vehicle.Damage * 100));

    private static VehicleState? Of(Snapshot snapshot, int squad)
    {
        foreach (var vehicle in snapshot.Vehicles)
            if (vehicle.SquadId == squad && !vehicle.IsWreck) return vehicle;
        return null;
    }

    public override void _Ready() => AddChild(new MultiMeshInstance3D
    {
        Multimesh = _smoke,
        CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        CustomAabb = new Aabb(new Vector3(0, -20, 0), new Vector3(session.Map.Width, 80, session.Map.Depth)),
    });

    /// <summary>The muzzle of the gun that the man fires who commands the vehicle, or null when he is in none.</summary>
    public Vector3? MuzzleOf(int soldier)
    {
        foreach (var man in session.Current.Soldiers)
        {
            if (man.Id != soldier) continue;
            if (!man.IsAboard || Of(session.Current, man.SquadId) is not { } vehicle) return null;
            return _vehicles.TryGetValue(vehicle.Id, out var shown) ? shown.Model.Muzzle : null;
        }
        return null;
    }

    public override void _Process(double delta)
    {
        var before = session.Previous.Vehicles.ToDictionary(vehicle => vehicle.Id);
        var now = (session.Current.Tick + session.Blend) * Simulation.TickSeconds;
        var seen = new HashSet<int>();
        var puffs = 0;
        foreach (var vehicle in session.Current.Vehicles)
        {
            seen.Add(vehicle.Id);
            var last = before.GetValueOrDefault(vehicle.Id, vehicle);
            var position = SimVector.Lerp(last.Position, vehicle.Position, session.Blend);
            var facing = Mathf.LerpAngle(last.Facing, vehicle.Facing, session.Blend);
            if (!_vehicles.TryGetValue(vehicle.Id, out var shown)) _vehicles[vehicle.Id] = shown = Add(vehicle, now);
            Lay(shown, vehicle, position, facing, (float)delta);
            shown.Model.TurretTurn = Mathf.LerpAngle(last.TurretFacing, vehicle.TurretFacing, session.Blend) - facing;
            shown.Ring.Visible = !vehicle.IsWreck && vehicle.Player == session.Player && army.Selected.Contains(vehicle.SquadId);
            if (vehicle.IsWreck && !shown.IsWreck)
            {
                shown.IsWreck = true;
                shown.Engine?.FadeOut(this);
                shown.Engine = null;
                shown.Model.BurnOut();
                // Seen only now, it may have burnt for long. Then there is no more than a thin smoke.
                shown.BurntAt = before.TryGetValue(vehicle.Id, out var earlier) && !earlier.IsWreck ? now : now - BurnsFor;
            }
            puffs = Smoke(shown, vehicle, now, puffs);
        }
        _smoke.VisibleInstanceCount = puffs;
        foreach (var id in _vehicles.Keys.Where(id => !seen.Contains(id)).ToList())
        {
            _vehicles[id].Engine?.FadeOut(this);
            _vehicles[id].Model.QueueFree();
            _vehicles.Remove(id);
        }
    }

    private Shown Add(in VehicleState vehicle, float now)
    {
        var values = Balance.Default.Vehicles[vehicle.Type];
        var model = new VehicleModel(vehicle.Type, vehicle.Player == session.Player);
        AddChild(model);
        EngineSound? engine = null;
        if (!vehicle.IsWreck) model.AddChild(engine = new EngineSound { Position = Vector3.Up });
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
        return new Shown(model, engine, ring) { BurntAt = now };
    }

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
        if (seconds > 0 && shown.Engine is { } engine) engine.Speed = shown.Model.Position.DistanceTo(middle) / seconds;
        shown.Model.Transform = new Transform3D(new Basis(along, side.Cross(along), side).Orthonormalized(), middle);
    }

    /// <summary>Puffs that rise one after the other and drift off with the wind: few from a damaged vehicle, black ones from a burning wreck.</summary>
    private int Smoke(Shown shown, in VehicleState vehicle, float now, int count)
    {
        var strength = vehicle.IsWreck ? Mathf.Lerp(1, 0.55f, Mathf.Clamp((now - shown.BurntAt) / BurnsFor, 0, 1)) : vehicle.Damage >= 0.3f ? vehicle.Damage * 0.5f : 0;
        if (strength <= 0) return count;
        var puffs = vehicle.IsWreck ? 16 : 8;
        for (var puff = 0; puff < puffs && count < MostPuffs; puff++)
        {
            var age = Mathf.PosMod(now / PuffSeconds + (float)puff / puffs, 1);
            var sway = Mathf.Sin(puff * 2.4f + vehicle.Id);
            var place = shown.Model.Position + new Vector3(sway * 0.4f + age * 2.6f, 1.7f + age * (vehicle.IsWreck ? 7.5f : 4), Mathf.Cos(puff * 1.7f) * 0.4f + age * 1.1f);
            var size = (0.5f + age * 1.9f) * (vehicle.IsWreck ? 1 : 0.6f);
            var alpha = 0.75f * strength * Mathf.Min(1, age * 8) * (1 - age);
            _smoke.SetInstanceTransform(count, new Transform3D(Basis.FromScale(Vector3.One * size), place));
            _smoke.SetInstanceColor(count++, new Color(vehicle.IsWreck ? new Color("2a2724") : new Color("6a6761"), alpha));
        }
        return count;
    }
}
