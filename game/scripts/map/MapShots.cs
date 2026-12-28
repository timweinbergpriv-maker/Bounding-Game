using System.Collections.Generic;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Shots on a map: dashes that fly from the rifle to where the bullet ends.</summary>
public sealed class MapShots
{
    private const float ShotSeconds = 0.22f;
    private const float FireLength = 5;

    private readonly List<(Vector2 From, Vector2 To, Color Color, float Age)> _shots = [];

    public void Add(ShotEvent shot, Color color) => _shots.Add((new(shot.From.X, shot.From.Z), new(shot.To.X, shot.To.Z), color, 0));

    public void Advance(float seconds)
    {
        for (var i = _shots.Count - 1; i >= 0; i--)
        {
            _shots[i] = _shots[i] with { Age = _shots[i].Age + seconds };
            if (_shots[i].Age > ShotSeconds) _shots.RemoveAt(i);
        }
    }

    public void Draw(CanvasItem canvas, Transform2D view, float width)
    {
        foreach (var (from, to, color, age) in _shots)
        {
            var length = from.DistanceTo(to);
            var head = Mathf.Min(length, age / ShotSeconds * (length + FireLength));
            var tail = Mathf.Max(0, age / ShotSeconds * (length + FireLength) - FireLength);
            if (tail < head) canvas.DrawLine(view * from.MoveToward(to, tail), view * from.MoveToward(to, head), color, width, true);
        }
    }
}
