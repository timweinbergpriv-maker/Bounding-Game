using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Rain, snow or sand between the camera and the land, as much of it as there is just now. One draw call, whatever the size of the map.</summary>
public partial class Precipitation(GameMap map, Weather weather) : Node3D
{
    private const int Drops = 5000;

    /// <summary>It is drawn unseen for so many pictures, so that nothing has to be prepared when the weather turns.</summary>
    private const int Warming = 5;

    /// <summary>How it moves in metres a second, how far it drifts, its colour and strength, and how large it is.</summary>
    private readonly (Vector3 Fall, float Drift, string Color, float Strength, Vector2 Size) _look = weather switch
    {
        Weather.Snow => (new Vector3(0.7f, -1.3f, 0.35f), 0.5f, "f2f5f8", 0.85f, Vector2.One * 0.075f),
        Weather.Sandstorm => (new Vector3(17, -0.7f, 6), 0, "d9bd92", 0.3f, new Vector2(0.045f, 1.7f)),
        _ => (new Vector3(1.6f, -11, 0.7f), 0, "c3ccd3", 0.34f, new Vector2(0.022f, 0.9f)),
    };

    private readonly ShaderMaterial _material = WorldMaterials.Precipitation();
    private int _pictures;

    /// <summary>All kinds that can come down on the map during the match.</summary>
    public static IEnumerable<Precipitation> For(GameMap map)
    {
        IEnumerable<Weather> kinds = [map.Conditions.Weather, map.Weather.Now, map.Weather.Next];
        if (map.Conditions.IsChanging) kinds = kinds.Append(map.Scenery == Scenery.Desert ? Weather.Sandstorm : map.HasSnow ? Weather.Snow : Weather.Rain);
        return kinds.Where(kind => kind is Weather.Rain or Weather.Snow or Weather.Sandstorm).Distinct().Select(kind => new Precipitation(map, kind));
    }

    public override void _Ready()
    {
        _material.SetShaderParameter("fall", _look.Fall);
        _material.SetShaderParameter("drift", _look.Drift);
        _material.SetShaderParameter("color", new Color(_look.Color));
        var drops = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = new QuadMesh { Size = Vector2.One, Material = _material },
            InstanceCount = Drops,
        };
        for (var i = 0; i < Drops; i++) drops.SetInstanceTransform(i, Transform3D.Identity);
        AddChild(new MultiMeshInstance3D
        {
            Multimesh = drops,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            CustomAabb = new Aabb(new Vector3(-2000, -500, -2000), new Vector3(5000, 2000, 5000)),
        });
    }

    public override void _Process(double delta)
    {
        var share = map.Weather.Of(weather);
        Visible = share > 0 || _pictures++ < Warming;
        if (!Visible) return;
        _material.SetShaderParameter("strength", _look.Strength * share);
        if (GetViewport().GetCamera3D() is not { } camera) return;
        // From high up single drops would be too small to see, so the box and the drops grow with the height.
        var box = Mathf.Clamp(camera.GlobalPosition.Y * 1.1f, 24, 160);
        var scale = box / 40;
        _material.SetShaderParameter("box", box);
        _material.SetShaderParameter("middle", camera.GlobalPosition - camera.GlobalBasis.Z * box * 0.5f);
        _material.SetShaderParameter("size", _look.Size * scale);
    }
}
