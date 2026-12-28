using Godot;

namespace Bounding.Game;

/// <summary>A stretcher of two poles with canvas between them. It lies along X, on four short feet.</summary>
public partial class StretcherModel : Node3D
{
    /// <summary>From one bearer to the other.</summary>
    public const float Length = 2.2f;

    /// <summary>The canvas above the ground when it stands.</summary>
    public const float CanvasHeight = 0.16f;

    /// <summary>So much higher it is while two men carry it.</summary>
    public const float CarriedHeight = 0.6f;

    public StretcherModel()
    {
        const float half = Length / 2 + 0.08f, side = 0.27f, bed = 0.92f;
        var sketch = new MeshSketch { Paint = new Color("5b4a36") };
        foreach (var z in new[] { -side, side })
        {
            sketch.Rod(new Vector3(-half, CanvasHeight, z), new Vector3(half, CanvasHeight, z), 0.022f, 8);
            foreach (var x in new[] { -bed + 0.15f, bed - 0.15f }) sketch.Rod(new Vector3(x, 0, z), new Vector3(x, CanvasHeight, z), 0.016f, 6);
        }
        foreach (var x in new[] { -bed + 0.15f, bed - 0.15f }) sketch.Rod(new Vector3(x, CanvasHeight - 0.03f, -side), new Vector3(x, CanvasHeight - 0.03f, side), 0.014f, 6);
        sketch.Paint = new Color("8b8566");
        sketch.Box(new Vector3(0, CanvasHeight - 0.005f, 0), new Vector3(bed * 2, 0.02f, side * 2 + 0.05f));
        AddChild(new MeshInstance3D { Mesh = sketch.Build(WorldMaterials.Surface(0.2f, 0.4f)) });
    }
}
