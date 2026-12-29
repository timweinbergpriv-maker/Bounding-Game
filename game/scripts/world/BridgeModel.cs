using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>An old stone bridge on low arches. Its parapets are walls of the map and built with those.</summary>
public static class BridgeModel
{
    private const float ArchSpan = 5;
    private const float PierWidth = 1.1f;
    private const float Crown = 0.32f;
    private const float Cut = 0.25f;

    private static readonly Color Stone = new("a39a87");
    private static readonly Color Shade = new("80786a");

    public static MeshInstance3D Create(GameMap map, Bridge bridge)
    {
        float length = bridge.RunsAlongX ? bridge.Width : bridge.Depth;
        const float half = (Bridge.DeckWidth + 2) / 2f - 0.15f;
        var top = map.WaterLevel + Bridge.DeckHeight;
        var sketch = new MeshSketch
        {
            Place = new Transform3D(new Basis(Vector3.Up, bridge.RunsAlongX ? 0 : -Mathf.Pi / 2), new Vector3(bridge.Centre.X, top, bridge.Centre.Y)),
        };

        sketch.Paint = new Color("9c8a6e");
        sketch.Quad(new(-length / 2, 0.02f, -half), new(length / 2, 0.02f, -half), new(length / 2, 0.02f, half), new(-length / 2, 0.02f, half));

        // The ends stand on the banks, the arches share what is between them.
        var open = length - 4;
        var arches = Mathf.Max(1, Mathf.RoundToInt(open / (ArchSpan + PierWidth)));
        var bay = open / arches;
        for (var x = -length / 2; x < length / 2 - 0.01f; x += Cut)
        {
            float left = Underside(x), right = Underside(x + Cut);
            sketch.Paint = Stone.Lerp(Shade, 0.5f + 0.5f * Mathf.Sin(x * 7.3f) * Mathf.Sin(x * 2.9f));
            sketch.Quad(new(x, 0.02f, half), new(x + Cut, 0.02f, half), new(x + Cut, right, half), new(x, left, half));
            sketch.Quad(new(x + Cut, 0.02f, -half), new(x, 0.02f, -half), new(x, left, -half), new(x + Cut, right, -half));
            sketch.Paint = Shade.Darkened(0.35f);
            sketch.Quad(new(x, left, half), new(x + Cut, right, half), new(x + Cut, right, -half), new(x, left, -half));
        }
        return new MeshInstance3D { Mesh = sketch.Build(WorldMaterials.Surface(0.45f, 0.9f, openToSky: 0.7f)) };

        // From the top of the deck down to the arch, or into the ground at a pier.
        float Underside(float x)
        {
            const float ground = -4;
            var inside = x + open / 2;
            if (inside < 0 || inside > open) return ground;
            var fromMiddle = Mathf.Abs(Mathf.PosMod(inside, bay) - bay / 2) / ((bay - PierWidth) / 2);
            if (fromMiddle >= 1) return ground;
            // Springs from just above the water.
            var rise = Bridge.DeckHeight - Crown;
            return -Crown - rise * (1 - Mathf.Sqrt(1 - fromMiddle * fromMiddle));
        }
    }
}
