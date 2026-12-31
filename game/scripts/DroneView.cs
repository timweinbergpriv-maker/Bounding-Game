using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// Drones in the air as far as the player knows of them, and the field of his jammers. What a scout looks at
/// and how far a jammer reaches is shown while a squad is selected that it concerns.
/// </summary>
public partial class DroneView(IGameSession session, ArmyView army) : Node3D
{
    private const float LeanAtFullSpeed = 0.5f;
    private const float FullSpeed = 18;
    private const int MostRings = 32;

    private static readonly DroneRules Rules = Balance.Default.Drones;

    private readonly Dictionary<int, Flier> _fliers = [];
    private readonly List<MeshInstance3D> _rings = [];
    private readonly StandardMaterial3D _watched = WorldSpace.Marker(new Color(MenuStyle.Light, 0.8f));
    private readonly StandardMaterial3D _jammed = WorldSpace.Marker(SideColors.Enemy);

    private sealed record Flier(DroneModel Model, Label3D Sign, DroneSound Sound);

    /// <summary>What a team has left, in a few words, or null when it is no drone team.</summary>
    public static string? StockOf(AirState air, int squad)
    {
        var team = Array.Find(air.Teams, team => team.SquadId == squad);
        return team == default ? null : Words.Of($"Aufklärer {team.Scouts}, Angriff {team.Strikes}");
    }

    public override void _Process(double delta)
    {
        var air = session.Current.Air;
        var before = session.Previous.Air.Drones.ToDictionary(drone => drone.Id);
        var seen = new HashSet<int>();
        foreach (var now in air.Drones)
        {
            seen.Add(now.Id);
            try
            {
                // One that has just been launched or noticed has no earlier place to blend from.
                Place(now, before.GetValueOrDefault(now.Id, now), (float)delta);
            }
            catch (Exception problem)
            {
                Faults.Note(problem);
            }
        }
        foreach (var id in _fliers.Keys.Where(id => !seen.Contains(id)).ToList())
        {
            _fliers[id].Sound.FadeOut(this);
            _fliers[id].Model.QueueFree();
            _fliers[id].Sign.QueueFree();
            _fliers.Remove(id);
        }
        _jammed.AlbedoColor = new Color(SideColors.Enemy, 0.85f);
        ShowRings();
    }

    private void Place(in DroneState now, in DroneState last, float seconds)
    {
        if (!_fliers.TryGetValue(now.Id, out var flier))
        {
            flier = new Flier(new DroneModel(now.Kind == DroneKind.Strike), WorldSpace.Sign(15), new DroneSound(now.Kind));
            _fliers[now.Id] = flier;
            if (now.Phase == DronePhase.Outbound && now.Position.Y - session.Map.SurfaceAt(new(now.Position.X, now.Position.Z)) < 4) flier.Model.StartFromHand();
            AddChild(flier.Model);
            AddChild(flier.Sign);
            flier.Model.AddChild(flier.Sound);
        }
        Vector3 from = new(last.Position.X, last.Position.Y, last.Position.Z), to = new(now.Position.X, now.Position.Y, now.Position.Z);
        var place = from.Lerp(to, session.Blend);
        var speed = from.DistanceTo(to) / Simulation.TickSeconds;
        var facing = Mathf.LerpAngle(last.Facing, now.Facing, session.Blend);
        var isFalling = now.Phase == DronePhase.Falling;
        // It leans into the way it flies, and tumbles when it falls.
        var lean = Mathf.Min(1, speed / FullSpeed) * LeanAtFullSpeed;
        flier.Model.Position = place;
        if (isFalling) flier.Model.RotateObjectLocal(new Vector3(1, 0.3f, 0.5f).Normalized(), 7 * seconds);
        else flier.Model.Rotation = new Vector3(Mathf.LerpAngle(flier.Model.Rotation.X, -lean, Mathf.Min(1, 5 * seconds)), WorldSpace.ToYaw(facing), 0);
        flier.Model.IsRunning = !isFalling;
        flier.Sound.IsRunning = !isFalling;
        flier.Sound.Speed = speed / FullSpeed;

        var isOwn = now.Player == session.Player;
        flier.Sign.Visible = !isFalling;
        flier.Sign.Position = place + Vector3.Up * 1.2f;
        flier.Sign.Text = !isOwn ? now.Kind == DroneKind.Strike ? "Angriffsdrohne!" : "Feindliche Drohne"
            : now.Kind == DroneKind.Strike ? "Angriffsdrohne" : Words.Of($"Aufklärungsdrohne, Akku {now.Battery * 100:0} %");
        flier.Sign.Modulate = WorldSpace.Bright(isOwn ? MenuStyle.Light : SideColors.Enemy);
        if (GetViewport().GetCamera3D() is { } eye)
            flier.Sign.PixelSize = WorldSpace.SignPixel * SignLayer.Share(eye.GlobalPosition.DistanceTo(place));
    }

    private void ShowRings()
    {
        var count = 0;
        foreach (var (place, radius, isJammer) in Fields(session, army))
        {
            if (count == MostRings) break;
            if (count == _rings.Count)
            {
                var ring = new MeshInstance3D { CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
                _rings.Add(ring);
                AddChild(ring);
            }
            _rings[count].Mesh = GroundRing(place, radius);
            _rings[count].MaterialOverride = isJammer ? _jammed : _watched;
            _rings[count++].Visible = true;
        }
        for (; count < _rings.Count; count++) _rings[count].Visible = false;
    }

    /// <summary>A band that follows the ground, so that it does not vanish in a slope.</summary>
    private ArrayMesh GroundRing(System.Numerics.Vector2 middle, float radius)
    {
        const int parts = 72;
        // A wide ring is looked at from far above.
        var width = 0.4f + radius * 0.01f;
        var points = new Vector3[2 * (parts + 1)];
        for (var i = 0; i <= parts; i++)
        {
            var way = Formations.Direction(MathF.Tau * i / parts);
            for (var side = 0; side < 2; side++)
            {
                var point = middle + way * (radius + (side - 0.5f) * width);
                var land = System.Numerics.Vector2.Clamp(point, System.Numerics.Vector2.Zero, new(session.Map.Width - 0.01f, session.Map.Depth - 0.01f));
                points[2 * i + side] = new Vector3(point.X, session.Map.SurfaceAt(land) + 0.25f, point.Y);
            }
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = points;
        var mesh = new ArrayMesh();
        mesh.AddSurface(Mesh.PrimitiveType.TriangleStrip, arrays);
        return mesh;
    }

    /// <summary>What a scout of a selected team sees, and the jammers as long as a team is selected for which they matter.</summary>
    private static IEnumerable<(System.Numerics.Vector2 Place, float Radius, bool IsJammer)> Fields(IGameSession session, ArmyView army)
    {
        var air = session.Current.Air;
        if (air.Drones.Length + air.Jammers.Length == 0) yield break;
        var isFlierSelected = air.Teams.Any(team => army.Selected.Contains(team.SquadId));
        foreach (var jammer in air.Jammers)
            if (isFlierSelected || army.Selected.Contains(jammer.SquadId)) yield return (jammer.Position, jammer.Radius, true);
        if (!isFlierSelected) yield break;
        foreach (var drone in air.Drones)
            if (drone.Player == session.Player && drone is { Kind: DroneKind.Scout, Phase: DronePhase.OnStation })
                yield return (new(drone.Position.X, drone.Position.Z), Rules.ViewRadius, false);
    }

    /// <summary>Draws the same on a map.</summary>
    /// <param name="scale">Pixels for one metre.</param>
    /// <param name="size">Half the width of a drone in pixels.</param>
    public static void DrawOn(CanvasItem canvas, IGameSession session, ArmyView army, Func<System.Numerics.Vector2, Vector2> onScreen, float scale, float size)
    {
        foreach (var (place, radius, isJammer) in Fields(session, army))
        {
            var color = isJammer ? SideColors.EnemyInk : MenuStyle.Ink;
            Vector2[] edge = [.. Enumerable.Range(0, 128).Select(i => onScreen(place) + Vector2.FromAngle(Mathf.Tau * i / 128) * radius * scale)];
            canvas.DrawColoredPolygon(edge, new Color(color, 0.08f));
            canvas.DrawPolyline([.. edge, edge[0]], new Color(color, 0.7f), 1.3f, true);
        }
        foreach (var drone in session.Current.Air.Drones)
        {
            if (drone.Phase == DronePhase.Falling) continue;
            var middle = onScreen(new(drone.Position.X, drone.Position.Z));
            var color = drone.Player == session.Player ? SideColors.Own : SideColors.Enemy;
            Vector2[] wing = [.. WingShape.Select(point => middle + point * size)];
            canvas.DrawPolyline([.. wing, wing[0]], MenuStyle.Ink, 3, true);
            canvas.DrawColoredPolygon(wing, color);
            // A strike drone has its charge under the wing.
            if (drone.Kind == DroneKind.Strike) canvas.DrawCircle(middle + Vector2.Down * size * 0.75f, Mathf.Max(1.5f, size * 0.25f), MenuStyle.Ink, true, -1, true);
        }
    }

    private static readonly Vector2[] WingShape = [new(-1, -0.6f), new(0, -0.1f), new(1, -0.6f), new(1, -0.15f), new(0, 0.4f), new(-1, -0.15f)];
}
