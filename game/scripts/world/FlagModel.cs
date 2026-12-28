using Godot;

namespace Bounding.Game;

/// <summary>A flag on a pole that marks a place worth holding.</summary>
public static class FlagModel
{
    public const float Height = 7;

    public static readonly Color PlainCloth = new("ddd6c4");

    public static MeshInstance3D Create(Color cloth)
    {
        var sketch = new MeshSketch { Paint = new Color("8c8374") };
        sketch.Rod(Vector3.Down * 0.3f, Vector3.Up * Height, 0.05f);
        sketch.Paint = cloth;
        // The cloth hangs in soft folds. It is seen from both sides.
        const int folds = 10;
        for (var i = 0; i < folds; i++)
        {
            Vector3 a = Cloth(i, 0), b = Cloth(i + 1, 0), c = Cloth(i + 1, 1), d = Cloth(i, 1);
            sketch.Quad(a, b, c, d);
            sketch.Quad(b, a, d, c);
        }
        return new MeshInstance3D { Mesh = sketch.Build(WorldMaterials.Surface(0.15f, 0.8f)) };

        static Vector3 Cloth(int fold, float down)
        {
            var share = (float)fold / folds;
            return new Vector3(0.05f + share * 1.7f, Height - 0.1f - share * share * 0.35f - down * 1.1f, 0.13f * share * Mathf.Sin(share * 9 + down * 0.7f));
        }
    }
}
