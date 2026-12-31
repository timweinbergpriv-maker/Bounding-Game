using Bounding.Sim;
using Godot;

namespace Bounding.Game;

public enum BridgeCondition : byte
{
    Whole,
    Down,

    /// <summary>Engineers have laid a bridge of steel panels across the gap.</summary>
    Mended,
}

/// <summary>An old stone bridge on low arches. Its parapets are walls of the map and built with those.</summary>
public static class BridgeModel
{
    private const float ArchSpan = 5;
    private const float PierWidth = 1.1f;
    private const float Crown = 0.32f;
    private const float Cut = 0.25f;

    private static readonly Color Stone = new("a39a87");
    private static readonly Color Shade = new("80786a");
    private static readonly Color Steel = new("5c6450");
    private static readonly Color Plank = new("9a8263");

    public static MeshInstance3D Create(GameMap map, Bridge bridge, BridgeCondition condition)
    {
        float length = bridge.RunsAlongX ? bridge.Width : bridge.Depth;
        const float half = (Bridge.DeckWidth + 2) / 2f - 0.15f;
        var top = map.WaterLevel + Bridge.DeckHeight;
        var sketch = new MeshSketch
        {
            Place = new Transform3D(new Basis(Vector3.Up, bridge.RunsAlongX ? 0 : -Mathf.Pi / 2), new Vector3(bridge.Centre.X, top, bridge.Centre.Y)),
        };

        var isDown = condition != BridgeCondition.Whole;
        // Of a bridge that has been blown up the ends are left, and the piers up to the water.
        var gap = isDown ? length / 2 - Bridge.EndLength : 0;
        sketch.Paint = new Color("9c8a6e");
        if (isDown)
        {
            sketch.Quad(new(-length / 2, 0.02f, -half), new(-gap, 0.02f, -half), new(-gap, 0.02f, half), new(-length / 2, 0.02f, half));
            sketch.Quad(new(gap, 0.02f, -half), new(length / 2, 0.02f, -half), new(length / 2, 0.02f, half), new(gap, 0.02f, half));
        }
        else sketch.Quad(new(-length / 2, 0.02f, -half), new(length / 2, 0.02f, -half), new(length / 2, 0.02f, half), new(-length / 2, 0.02f, half));

        // The ends stand on the banks, the arches share what is between them.
        var open = length - 4;
        var arches = Mathf.Max(1, Mathf.RoundToInt(open / (ArchSpan + PierWidth)));
        var bay = open / arches;
        if (isDown) AddRubble();
        if (condition == BridgeCondition.Mended) AddPanels();
        for (var x = -length / 2; x < length / 2 - 0.01f; x += Cut)
        {
            if (isDown && x > -gap - 0.01f && x < gap - 0.01f) continue;
            float left = Underside(x), right = Underside(x + Cut);
            sketch.Paint = Stone.Lerp(Shade, 0.5f + 0.5f * Mathf.Sin(x * 7.3f) * Mathf.Sin(x * 2.9f));
            sketch.Quad(new(x, 0.02f, half), new(x + Cut, 0.02f, half), new(x + Cut, right, half), new(x, left, half));
            sketch.Quad(new(x + Cut, 0.02f, -half), new(x, 0.02f, -half), new(x, left, -half), new(x + Cut, right, -half));
            sketch.Paint = Shade.Darkened(0.35f);
            sketch.Quad(new(x, left, half), new(x + Cut, right, half), new(x + Cut, right, -half), new(x, left, -half));
        }
        return new MeshInstance3D { Mesh = sketch.Build(WorldMaterials.Surface(0.45f, 0.9f, openToSky: 0.7f)) };

        // Two rows of braced frames carry a deck of planks from one broken end to the other.
        void AddPanels()
        {
            const float rest = 1.2f, high = 1.25f, side = half - 0.35f;
            var reach = gap + rest;
            var bays = Mathf.Max(2, Mathf.RoundToInt(reach * 2 / 1.6f));
            var step = reach * 2 / bays;
            foreach (var z in new[] { -side, side })
            {
                sketch.Paint = Steel;
                sketch.Beam(new(-reach, 0.12f, z), new(reach, 0.12f, z), 0.14f, 0.16f);
                sketch.Beam(new(-reach, high, z), new(reach, high, z), 0.12f, 0.12f);
                for (var i = 0; i <= bays; i++)
                {
                    var x = -reach + i * step;
                    sketch.Paint = Steel;
                    sketch.Beam(new(x, 0.12f, z), new(x, high, z), 0.09f, 0.09f);
                    if (i == bays) continue;
                    sketch.Paint = Steel.Darkened(0.12f);
                    sketch.Beam(new(x, 0.15f, z), new(x + step, high, z), 0.06f, 0.06f);
                    sketch.Beam(new(x, high, z), new(x + step, 0.15f, z), 0.06f, 0.06f);
                }
            }
            for (var i = 0; i <= bays; i++)
            {
                sketch.Paint = Steel.Darkened(0.25f);
                sketch.Beam(new(-reach + i * step, -0.16f, -side), new(-reach + i * step, -0.16f, side), 0.14f, 0.2f);
            }
            var random = new System.Random(bridge.X * 31 + bridge.Z);
            const float plank = 0.26f;
            for (var x = -reach; x < reach - 0.01f; x += plank)
            {
                sketch.Paint = Plank.Lerp(Plank.Darkened(0.35f), random.NextSingle());
                sketch.Box(new(x + plank / 2, -0.01f, 0), new(plank - 0.02f, 0.08f, side * 2 - 0.12f));
            }
        }

        // What has fallen lies in heaps where the piers stood, and the broken ends are closed off.
        void AddRubble()
        {
            var random = new System.Random(bridge.X * 1009 + bridge.Z);
            foreach (var end in new[] { -gap, gap })
            {
                sketch.Paint = Shade;
                sketch.Quad(new(end, 0.02f, -half), new(end, 0.02f, half), new(end, -4, half), new(end, -4, -half));
                sketch.Quad(new(end, 0.02f, half), new(end, 0.02f, -half), new(end, -4, -half), new(end, -4, half));
            }
            var whole = sketch.Place;
            for (var i = 0; i < arches * 22; i++)
            {
                var pier = -open / 2 + bay * random.Next(arches + 1);
                var at = new Vector3(Mathf.Clamp(pier + Spread(1.6f), -gap, gap), -Bridge.DeckHeight - 0.35f + random.NextSingle() * 0.7f, Spread(half * 0.9f));
                var size = 0.35f + random.NextSingle() * 0.8f;
                sketch.Paint = Stone.Lerp(Shade, random.NextSingle());
                sketch.Place = whole * new Transform3D(new Basis(new Vector3(Spread(1), 1, Spread(1)).Normalized(), random.NextSingle() * 6) * Basis.FromScale(new Vector3(size, size * 0.6f, size * 0.8f)), at);
                sketch.Stone(random);
            }
            sketch.Place = whole;

            float Spread(float reach) => (random.NextSingle() + random.NextSingle() - 1) * reach;
        }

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
