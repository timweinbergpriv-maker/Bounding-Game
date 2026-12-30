using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// Tells which places an enemy at a certain spot overlooks. Measured in blocks of 2 m and only
/// when somebody asks, because most of the map never matters.
/// </summary>
internal sealed class Exposure
{
    private const int Block = 2;
    private const int MostViews = 64;
    private const float Range = 200;
    /// <summary>An enemy behind a wall is expected to look over it.</summary>
    private const float EnemyEyes = 1.5f;
    private const float OwnHeight = 1.3f;

    private readonly GameMap _map;
    private readonly int _columns;
    private readonly int _rows;
    private readonly Dictionary<int, float[]> _views = [];

    /// <summary>Views no longer in use. On a large map they are too big to leave to the garbage collection every time.</summary>
    [NotSaved] private readonly Stack<float[]> _spare = [];

    public Exposure(GameMap map)
    {
        _map = map;
        _columns = (map.Width + Block - 1) / Block;
        _rows = (map.Depth + Block - 1) / Block;
        map.Changed += (_, _) => Forget();
    }

    /// <summary>0 for hidden from all of the given spots up to 1 for in plain view.</summary>
    public float At(Vector2 place, IReadOnlyList<Vector2> enemies)
    {
        // Asked thousands of times in a step, and counting up takes no memory as an enumerator would.
        var worst = 0f;
        for (var i = 0; i < enemies.Count; i++) worst = MathF.Max(worst, FromBlock(place, enemies[i]));
        return worst;
    }

    public float At(Vector2 place, Vector2 enemy) => FromBlock(place, enemy);

    /// <summary>The same for one place at any distance, looked up afresh: for a question asked once and not for a whole way.</summary>
    public float AtAnyRange(Vector2 place, Vector2 enemy) => Trace.Visibility(_map,
        new Vector3(enemy.X, _map.HeightAt(enemy) + EnemyEyes, enemy.Y),
        new Vector3(place.X, _map.HeightAt(place) + OwnHeight, place.Y));

    private float FromBlock(Vector2 place, Vector2 enemy)
    {
        var from = BlockOf(enemy);
        if (!_views.TryGetValue(from, out var view))
        {
            if (_views.Count >= MostViews) Forget();
            view = _views[from] = _spare.TryPop(out var spare) ? spare : new float[_columns * _rows];
            Array.Fill(view, -1);
        }
        var block = BlockOf(place);
        if (view[block] >= 0) return view[block];
        Vector2 target = Centre(block), origin = Centre(from);
        return view[block] = Vector2.Distance(target, origin) > Range ? 0 : Trace.Visibility(_map,
            new Vector3(origin.X, _map.HeightAt(origin) + EnemyEyes, origin.Y),
            new Vector3(target.X, _map.HeightAt(target) + OwnHeight, target.Y));
    }

    private void Forget()
    {
        foreach (var view in _views.Values) _spare.Push(view);
        _views.Clear();
    }

    private int BlockOf(Vector2 p) =>
        Math.Clamp((int)p.Y / Block, 0, _rows - 1) * _columns + Math.Clamp((int)p.X / Block, 0, _columns - 1);

    private Vector2 Centre(int block) => new((block % _columns + 0.5f) * Block, (block / _columns + 0.5f) * Block);
}
