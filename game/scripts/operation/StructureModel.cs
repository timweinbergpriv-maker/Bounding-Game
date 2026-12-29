using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// A building of a base: tents, containers and sandbags instead of factories. It stands on its
/// cells with the long side along the longer one, and grows out of the ground while it is built.
/// Explosions leave it charred and leaning, and in the end only its remains lie there.
/// </summary>
public partial class StructureModel : Node3D
{
    private const float Overhang = 0.18f;
    private const float BagHeight = 0.55f;

    private static readonly Color Bags = new("a99a78");
    private static readonly Color Earth = new("6b6557");
    private static readonly Color Timber = new("6d5a45");
    private static readonly Color Metal = new("5b5f5c");
    private static readonly Color Cross = new("a5342c");

    private readonly MeshInstance3D _body = new();
    private readonly MeshInstance3D _stakes = new();
    private readonly MeshInstance3D _debris = new() { Visible = false };
    private readonly MeshInstance3D _site;
    private readonly ShaderMaterial _scorch = WorldMaterials.Scorch();
    private readonly float _length;
    private float _built = -1;
    private bool _isDamaged;

    public StructureModel(StructureKind kind, float width, float depth, float height, bool isOwn)
    {
        var alongX = width >= depth;
        float length = Mathf.Max(width, depth), span = Mathf.Min(width, depth);
        var turn = new Transform3D(new Basis(Vector3.Up, alongX ? 0 : Mathf.Pi / 2), Vector3.Zero);
        var canvas = isOwn ? new Color("5d6048") : new Color("6a5a48");
        var paint = isOwn ? new Color("4c5347") : new Color("5a5046");

        var site = new MeshSketch { Place = turn, Paint = Earth };
        site.Box(new Vector3(0, -0.8f, 0), new Vector3(length, 1.6f, span));
        AddBags(site, length, span);
        _length = length;
        _site = new MeshInstance3D { Mesh = site.Build(WorldMaterials.Surface(0.3f, 0.7f)) };
        AddChild(_site);

        var stakes = new MeshSketch { Place = turn, Paint = Timber };
        foreach (var x in new[] { -1, 1 })
            foreach (var z in new[] { -1, 1 })
                stakes.Rod(new Vector3(x * (length / 2 - 0.9f), 0, z * (span / 2 - 0.9f)), new Vector3(x * (length / 2 - 0.9f), 1.5f, z * (span / 2 - 0.9f)), 0.04f, 6);
        _stakes.Mesh = stakes.Build(WorldMaterials.Surface(0.2f, 0.5f));
        AddChild(_stakes);

        var body = new MeshSketch { Place = turn };
        switch (kind)
        {
            case StructureKind.Barracks:
                AddTent(body, canvas, length - 1.4f, span - 1.4f, 1.8f, height);
                break;
            case StructureKind.AidStation:
                AddTent(body, new Color("c8c3ae"), length - 1.4f, span - 1.4f, 1.7f, height, hasCross: true);
                // Two folded stretchers lie ready on the sandbags.
                foreach (var x in new[] { -1.65f, 1.7f })
                {
                    body.Place = turn * new Transform3D(new Basis(Vector3.Up, x * 0.04f) * new Basis(Vector3.Back, Mathf.Pi / 2), new Vector3(x, BagHeight + 0.06f, span / 2 - 0.28f));
                    StretcherModel.AddFolded(body);
                }
                body.Place = turn;
                break;
            case StructureKind.Armoury:
                AddContainer(body, paint, Vector3.Zero, length - 1.6f, 2.4f, 2.6f);
                body.Paint = Timber;
                body.Box(new Vector3(length / 2 - 1.6f, 0.5f, span / 2 - 1.3f), new Vector3(1.2f, 1, 1.2f));
                body.Box(new Vector3(length / 2 - 2.9f, 0.35f, span / 2 - 1.3f), new Vector3(1.1f, 0.7f, 1));
                break;
            case StructureKind.Outpost:
                AddStores(body, canvas, paint, length - 1.6f, span - 1.6f, height);
                AddMast(body, new Vector3(-length / 2 + 1.1f, 0, -span / 2 + 1.1f));
                break;
            default:
                AddContainer(body, paint, new Vector3(0, 0, -span / 2 + 2), length - 1.8f, 2.4f, 2.6f);
                AddShelter(body, canvas, length - 2.6f, -span / 2 + 3.2f, span / 2 - 0.9f);
                AddMast(body, new Vector3(-length / 2 + 1.6f, 2.6f, -span / 2 + 2));
                break;
        }
        _body.Mesh = body.Build(WorldMaterials.Surface(0.22f, 1.1f, openToSky: 0.9f));
        AddChild(_body);

        var debris = new MeshSketch { Place = turn };
        AddDebris(debris, canvas, length, span);
        _debris.Mesh = debris.Build(WorldMaterials.Surface(0.5f, 0.6f));
        AddChild(_debris);
        Show(0, isDamaged: false);
    }

    /// <summary>
    /// Built runs from 0, only the marked out ground, to 1, when it stands. A building that is
    /// going up grows; a damaged one keeps most of its height, but leans and is black with soot.
    /// </summary>
    public void Show(float built, bool isDamaged)
    {
        if (Mathf.IsEqualApprox(built, _built) && isDamaged == _isDamaged) return;
        (_built, _isDamaged) = (built, isDamaged);
        _stakes.Visible = built < 1 && !isDamaged;
        _debris.Visible = isDamaged;
        _body.Visible = built > 0.02f;
        var loss = isDamaged ? 1 - built : 0;
        var height = isDamaged ? Mathf.Lerp(0.4f, 1, built) : Mathf.Clamp(built, 0.05f, 1);
        // One end sinks, along whichever side is the longer one.
        var lean = new Basis(Vector3.Back, loss * 2.2f / _length) * new Basis(Vector3.Right, loss * 0.16f);
        _body.Transform = new Transform3D(lean * Basis.FromScale(new Vector3(1, height, 1)), Vector3.Zero);
        _scorch.SetShaderParameter("damage", loss);
        _body.MaterialOverlay = isDamaged ? _scorch : null;
    }

    /// <summary>Leaves only what lies on the ground, which is so much lower than the level place of the building.</summary>
    public void Destroy(float drop)
    {
        _debris.Position = Vector3.Down * drop;
        _body.Visible = _stakes.Visible = _site.Visible = false;
        _debris.Visible = true;
    }

    /// <summary>Burnt boards, scraps of canvas and burst sandbags, in and around the building.</summary>
    private static void AddDebris(MeshSketch sketch, Color canvas, float length, float span)
    {
        var random = new System.Random((int)(length * 100 + span));
        var before = sketch.Place;
        for (var i = 0; i < 90; i++)
        {
            var at = new Vector3((random.NextSingle() - 0.5f) * (length + 1.6f), 0.03f + random.NextSingle() * 0.12f, (random.NextSingle() - 0.5f) * (span + 1.6f));
            var turn = Basis.FromEuler(new Vector3((random.NextSingle() - 0.5f) * 0.5f, random.NextSingle() * Mathf.Tau, (random.NextSingle() - 0.5f) * 0.5f));
            sketch.Place = before * new Transform3D(turn, at);
            var (paint, size) = (i % 3) switch
            {
                0 => (Timber.Darkened(0.35f), new Vector3(0.5f + random.NextSingle() * 1.3f, 0.06f, 0.14f)),
                1 => (canvas.Darkened(0.3f), new Vector3(0.4f + random.NextSingle() * 0.8f, 0.03f, 0.3f + random.NextSingle() * 0.5f)),
                _ => (Bags.Darkened(random.NextSingle() * 0.3f), new Vector3(0.45f, 0.16f, 0.28f)),
            };
            sketch.Paint = paint;
            sketch.Box(Vector3.Zero, size);
        }
        sketch.Place = before;
    }

    /// <summary>A low wall of sandbags around the building, open at the front.</summary>
    private static void AddBags(MeshSketch sketch, float length, float span)
    {
        const float thick = 0.45f, door = 1.8f;
        sketch.Paint = Bags;
        float x = length / 2 - thick / 2, z = span / 2 - thick / 2;
        sketch.Box(new Vector3(0, BagHeight / 2, -z), new Vector3(length, BagHeight, thick), 0.8f);
        sketch.Box(new Vector3(-x, BagHeight / 2, 0), new Vector3(thick, BagHeight, span), 0.8f);
        sketch.Box(new Vector3(x, BagHeight / 2, 0), new Vector3(thick, BagHeight, span), 0.8f);
        var side = (length - door) / 2;
        sketch.Box(new Vector3(-(door + side) / 2, BagHeight / 2, z), new Vector3(side, BagHeight, thick), 0.8f);
        sketch.Box(new Vector3((door + side) / 2, BagHeight / 2, z), new Vector3(side, BagHeight, thick), 0.8f);
    }

    private static void AddTent(MeshSketch sketch, Color canvas, float length, float span, float wall, float ridge, bool hasCross = false)
    {
        sketch.Paint = canvas.Darkened(0.12f);
        sketch.Box(new Vector3(0, wall / 2, 0), new Vector3(length, wall, span));
        sketch.Paint = canvas;
        float x = length / 2 + Overhang, eave = span / 2 + Overhang;
        foreach (var side in new[] { -1, 1 })
        {
            Both(sketch, new Vector3(-x, ridge, 0), new Vector3(x, ridge, 0), new Vector3(x, wall, side * eave), new Vector3(-x, wall, side * eave));
            // The gable under the roof.
            var end = side * length / 2;
            sketch.Triangle(new Vector3(end, wall, -span / 2), new Vector3(end, ridge - 0.05f, 0), new Vector3(end, wall, span / 2));
            sketch.Triangle(new Vector3(end, wall, span / 2), new Vector3(end, ridge - 0.05f, 0), new Vector3(end, wall, -span / 2));
        }
        if (!hasCross) return;
        sketch.Paint = Cross;
        foreach (var side in new[] { -1, 1 })
        {
            // Two bars on the slope, lifted a little so that they do not flicker in the canvas.
            Vector3 On(float along, float down) => new(along, ridge - down * (ridge - wall) + 0.04f, side * down * eave);
            Both(sketch, On(-0.9f, 0.42f), On(0.9f, 0.42f), On(0.9f, 0.6f), On(-0.9f, 0.6f));
            Both(sketch, On(-0.25f, 0.2f), On(0.25f, 0.2f), On(0.25f, 0.82f), On(-0.25f, 0.82f));
        }
    }

    private static void AddContainer(MeshSketch sketch, Color paint, Vector3 foot, float length, float width, float height)
    {
        sketch.Paint = paint;
        sketch.Box(foot + Vector3.Up * height / 2, new Vector3(length, height, width));
        sketch.Paint = paint.Darkened(0.18f);
        for (var x = -length / 2 + 0.3f; x < length / 2; x += 0.6f)
            sketch.Box(foot + new Vector3(x, height / 2, 0), new Vector3(0.12f, height - 0.3f, width + 0.08f));
        sketch.Box(foot + Vector3.Up * (height + 0.03f), new Vector3(length + 0.06f, 0.06f, width + 0.06f));
    }

    /// <summary>A canvas roof on posts in front of the container, where the maps lie.</summary>
    private static void AddShelter(MeshSketch sketch, Color canvas, float length, float back, float front)
    {
        sketch.Paint = canvas;
        Both(sketch, new Vector3(-length / 2, 2.55f, back), new Vector3(length / 2, 2.55f, back), new Vector3(length / 2, 2.05f, front), new Vector3(-length / 2, 2.05f, front));
        sketch.Paint = Timber;
        foreach (var x in new[] { -1, 1 })
            sketch.Rod(new Vector3(x * (length / 2 - 0.1f), 0, front - 0.1f), new Vector3(x * (length / 2 - 0.1f), 2.07f, front - 0.1f), 0.05f, 6);
        sketch.Box(new Vector3(0, 0.45f, (back + front) / 2), new Vector3(1.8f, 0.9f, 0.9f));
    }

    /// <summary>Crates, drums and cans stacked under a low canvas roof on posts: what the lorries bring to an outpost.</summary>
    private static void AddStores(MeshSketch sketch, Color canvas, Color paint, float length, float span, float height)
    {
        float x = length / 2, z = span / 2;
        sketch.Paint = Timber;
        foreach (var side in new[] { -1, 1 })
            foreach (var end in new[] { -1, 1 })
                sketch.Rod(new Vector3(end * x, 0, side * z), new Vector3(end * x, side < 0 ? height : height - 0.5f, side * z), 0.05f, 6);
        sketch.Paint = canvas;
        Both(sketch, new Vector3(-x - Overhang, height, -z - Overhang), new Vector3(x + Overhang, height, -z - Overhang),
            new Vector3(x + Overhang, height - 0.5f, z + Overhang), new Vector3(-x - Overhang, height - 0.5f, z + Overhang));

        // Crates in two rows, the back one stacked higher.
        var random = new System.Random(7);
        for (var along = -x + 0.9f; along < x - 0.6f; along += 1.15f)
        {
            sketch.Paint = Timber.Lightened(random.NextSingle() * 0.12f);
            var layers = 1 + random.Next(2);
            for (var layer = 0; layer < layers; layer++)
                sketch.Box(new Vector3(along + (random.NextSingle() - 0.5f) * 0.1f, 0.25f + layer * 0.5f, -z + 0.75f), new Vector3(1, 0.48f, 0.7f));
            sketch.Paint = paint.Lightened(random.NextSingle() * 0.1f);
            sketch.Box(new Vector3(along, 0.2f, -z + 1.75f), new Vector3(0.8f, 0.4f, 0.5f));
        }
        // Fuel drums and a row of cans at the front.
        sketch.Paint = Metal;
        for (var drum = 0; drum < 3; drum++)
            sketch.Rod(new Vector3(x - 0.7f - drum * 0.7f, 0, z - 0.7f), new Vector3(x - 0.7f - drum * 0.7f, 0.9f, z - 0.7f), 0.29f, 10);
        sketch.Paint = paint.Darkened(0.1f);
        for (var can = 0; can < 5; can++)
            sketch.Box(new Vector3(-x + 0.6f + can * 0.26f, 0.23f, z - 0.6f), new Vector3(0.18f, 0.46f, 0.34f));
    }

    /// <summary>The aerial of the radio that reaches the rear.</summary>
    private static void AddMast(MeshSketch sketch, Vector3 foot)
    {
        sketch.Paint = Metal;
        sketch.Rod(foot, foot + Vector3.Up * 4.6f, 0.035f, 6);
        for (var i = 0; i < 3; i++)
            sketch.Rod(foot + new Vector3(-0.5f + i * 0.08f, 3.4f + i * 0.45f, 0), foot + new Vector3(0.5f - i * 0.08f, 3.4f + i * 0.45f, 0), 0.02f, 5);
    }

    /// <summary>Cloth is seen from both sides.</summary>
    private static void Both(MeshSketch sketch, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        sketch.Quad(a, b, c, d);
        sketch.Quad(b, a, d, c);
    }
}
