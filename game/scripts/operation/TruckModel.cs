using Godot;

namespace Bounding.Game;

/// <summary>A lorry with a covered load. Its front looks along +X.</summary>
public partial class TruckModel : Node3D
{
    public const float Length = 6.8f;
    public const float Height = 2.9f;

    private static readonly Color Tyre = new("2b2b29");
    private static readonly Color Frame = new("3a3b37");
    private static readonly Color Glass = new("20262a");

    private readonly MeshInstance3D _body;

    public TruckModel(bool isOwn)
    {
        _body = new MeshInstance3D { Mesh = isOwn
            ? Build(new Color("4c5347"), new Color("5d6048"), Glass, isBurnt: false)
            : Build(new Color("5a5046"), new Color("6a5a48"), Glass, isBurnt: false) };
        AddChild(_body);
    }

    /// <summary>What is left after a hit: black metal on flat tyres, without the cover of the load.</summary>
    public void BurnOut()
    {
        _body.Mesh = Build(new Color("2a2420"), default, new Color("14120f"), isBurnt: true);
        _body.RotationDegrees = new Vector3(4, 0, 0);
        _body.Position = new Vector3(0, -0.2f, 0);
    }

    private static ArrayMesh Build(Color paint, Color canvas, Color glass, bool isBurnt)
    {
        const float half = Length / 2, width = 2.4f, wheel = 0.52f;

        var body = new MeshSketch { Paint = Frame };
        body.Box(new Vector3(-0.1f, 0.85f, 0), new Vector3(Length - 0.4f, 0.28f, 1.1f));
        body.Box(new Vector3(half - 0.08f, 0.75f, 0), new Vector3(0.16f, 0.4f, width));

        body.Paint = paint;
        body.Box(new Vector3(half - 0.95f, 1.75f, 0), new Vector3(1.8f, 1.55f, width), 0.93f);
        body.Box(new Vector3(-0.95f, 1.12f, 0), new Vector3(4.7f, 0.22f, width));
        foreach (var side in new[] { -1, 1 })
            body.Box(new Vector3(-0.95f, 1.5f, side * (width / 2 - 0.04f)), new Vector3(4.7f, 0.55f, 0.08f));

        if (!isBurnt)
        {
            body.Paint = canvas;
            body.Box(new Vector3(-0.95f, 2.25f, 0), new Vector3(4.6f, 1.2f, width - 0.1f), 0.86f);
        }

        body.Paint = glass;
        body.Box(new Vector3(half - 0.07f, 2.05f, 0), new Vector3(0.05f, 0.6f, width - 0.5f));
        foreach (var side in new[] { -1, 1 })
            body.Box(new Vector3(half - 0.85f, 2.05f, side * (width / 2 - 0.05f)), new Vector3(0.9f, 0.55f, 0.05f));

        body.Paint = Tyre;
        foreach (var x in new[] { half - 1.05f, -1.5f, -2.75f })
            foreach (var side in new[] { -1, 1 })
            {
                var z = side * (width / 2 - 0.2f);
                body.Rod(new Vector3(x, wheel, z - 0.17f), new Vector3(x, wheel, z + 0.17f), wheel, 12);
            }
        return body.Build(WorldMaterials.Surface(0.2f, 0.9f));
    }
}
