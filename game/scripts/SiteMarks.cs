using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>
/// Marks out on the ground what is planned and not built yet: white tape between small pegs on both sides
/// of its course. Piece by piece the tape makes way for the real thing. Where nobody works any more the tape is red and white.
/// </summary>
public partial class SiteMarks(IGameSession session, Planning planning) : MeshInstance3D
{
    /// <summary>Half as wide as what will be there.</summary>
    private const float HalfWidth = 0.55f;
    private const float TapeHeight = 0.45f;

    /// <summary>Tape and pegs are larger than life, so that they can be seen from the usual height of the camera.</summary>
    private const float TapeWidth = 0.2f;
    private const float EdgeShare = 1.7f;
    private const float PegWidth = 0.09f;
    private const float PegHeight = 0.62f;
    private const float FillHeight = 0.07f;

    private static readonly Color Tape = new(0.95f, 0.93f, 0.85f, 0.95f);
    private static readonly Color IdleTape = new(0.85f, 0.16f, 0.12f, 0.95f);
    private static readonly Color Edge = new(0.1f, 0.09f, 0.07f, 0.6f);
    private static readonly Color Peg = new(0.62f, 0.45f, 0.26f);
    private static readonly Color Fill = new(0.95f, 0.93f, 0.85f, 0.2f);
    private static readonly Color RoofFill = new(0.95f, 0.93f, 0.85f, 0.42f);

    private readonly List<Vector3> _points = [];
    private readonly List<Color> _colors = [];
    private PlannedWork[] _shown = [];
    private WorkState[] _works = [];
    private bool _isIdle;

    public override void _Ready()
    {
        CastShadow = ShadowCastingSetting.Off;
        MaterialOverride = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
    }

    public override void _Process(double delta)
    {
        var planned = SiteCourse.Known(session, planning);
        // How far a piece has got does not matter here, only which there are.
        if (planned.AsSpan().SequenceEqual(_shown) && (planned.Length == 0 || ReferenceEquals(session.Current.Works, _works))) return;
        var isSame = planned.AsSpan().SequenceEqual(_shown) && Places(session.Current.Works).SequenceEqual(Places(_works));
        (_shown, _works) = (planned, session.Current.Works);
        if (isSame) return;
        _points.Clear();
        _colors.Clear();
        foreach (var isIdle in new[] { false, true })
        {
            _isIdle = isIdle;
            Add(SiteCourse.Of([.. planned.Where(work => work.IsIdle == isIdle)], _works));
        }
        Finish();

        static IEnumerable<(int, int, WorkKind)> Places(WorkState[] works) => works.Select(work => (work.X, work.Z, work.Kind));
    }

    private void Add(SiteCourse course)
    {
        foreach (var (row, kind) in course.Rows)
        {
            var along = (row.To - row.From).Normalized();
            var aside = along.Orthogonal() * HalfWidth;
            Quad(row.From - aside, row.To - aside, row.To + aside, row.From + aside, FillHeight, kind == WorkKind.Dugout ? RoofFill : Fill);
            Stretch(row.From - aside, row.To - aside);
            Stretch(row.From + aside, row.To + aside);
            if (!row.GoesOnBefore) Stretch(row.From - aside, row.From + aside);
            if (!row.GoesOnAfter) Stretch(row.To - aside, row.To + aside);
            // Every second piece has its pegs, and the ends have theirs.
            if (((int)Mathf.Floor(row.From.X + row.To.X) + (int)Mathf.Floor(row.From.Y + row.To.Y)) % 4 == 0)
            {
                PegAt((row.From + row.To) / 2 - aside);
                PegAt((row.From + row.To) / 2 + aside);
            }
            foreach (var end in new[] { (row.GoesOnBefore, row.From), (row.GoesOnAfter, row.To) }.Where(end => !end.Item1))
            {
                PegAt(end.Item2 - aside);
                PegAt(end.Item2 + aside);
            }
        }
        foreach (var (middle, half, turn, _) in course.Squares)
        {
            var corners = SiteCourse.Corners(middle, half, turn);
            Quad(corners[0], corners[1], corners[2], corners[3], FillHeight, Fill);
            for (var i = 0; i < 4; i++)
            {
                Stretch(corners[i], corners[(i + 1) % 4]);
                PegAt(corners[i]);
            }
        }
    }

    private void Finish()
    {
        if (_points.Count == 0)
        {
            Mesh = null;
            return;
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = _points.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = _colors.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        Mesh = mesh;
    }

    private Vector3 Ground(Vector2 place, float height) => session.Map.ToWorld(new System.Numerics.Vector2(place.X, place.Y)) + Vector3.Up * height;

    /// <summary>Tape from one place to the other, lying so that it can be seen from above, and following the ground.</summary>
    private void Stretch(Vector2 from, Vector2 to)
    {
        var parts = Math.Max(1, Mathf.CeilToInt(from.DistanceTo(to) * (_isIdle ? 2 : 0.5f)));
        var aside = (to - from).Normalized().Orthogonal() * TapeWidth / 2;
        for (var i = 0; i < parts; i++)
        {
            Vector2 a = from.Lerp(to, i / (float)parts), b = from.Lerp(to, (i + 1) / (float)parts);
            // A dark edge, so that it shows on snow and sand as well.
            Quad(a - aside * EdgeShare, b - aside * EdgeShare, b + aside * EdgeShare, a + aside * EdgeShare, TapeHeight - 0.03f, Edge);
            // The colours take turns by the place, so that they also do where one piece meets the next.
            var middle = (a + b) / 2;
            var isRed = _isIdle && ((int)Mathf.Floor(middle.X * 2) + (int)Mathf.Floor(middle.Y * 2)) % 2 == 0;
            Quad(a - aside, b - aside, b + aside, a + aside, TapeHeight, isRed ? IdleTape : Tape);
        }
    }

    private void PegAt(Vector2 place)
    {
        foreach (var way in new[] { new Vector2(PegWidth, 0), new Vector2(0, PegWidth) })
            Triangles(Ground(place - way, 0), Ground(place + way, 0), Ground(place + way, PegHeight), Ground(place - way, PegHeight), Peg);
    }

    private void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float height, Color color) =>
        Triangles(Ground(a, height), Ground(b, height), Ground(c, height), Ground(d, height), color);

    private void Triangles(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
    {
        _points.AddRange([a, b, c, a, c, d]);
        for (var i = 0; i < 6; i++) _colors.Add(color);
    }
}
