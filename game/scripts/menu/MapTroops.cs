using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Plays a skirmish and draws its men and shots as signs on the map. It makes no sound.</summary>
public partial class MapTroops(Skirmish skirmish) : Node2D
{
    private const double LongestFrame = 0.1;
    private const float ShotSeconds = 0.22f;
    private const float FireLength = 5;
    private const float LineWidth = 1.8f;

    private static readonly Color Enemy = new("a5342c");

    private readonly List<(Vector2 From, Vector2 To, bool IsEnemy, float Age)> _shots = [];
    private Vector2[] _before = [];
    private double _elapsed;
    private Transform2D _view = Transform2D.Identity;
    private float _scale = 1;

    public override void _Ready() => _before = Positions();

    /// <summary>Takes the way from metres to the screen.</summary>
    public void Show(Transform2D view)
    {
        // Drawn in pixels, because Godot blurs the edges of thick lines on a scaled canvas.
        _view = view;
        _scale = view.Scale.X;
    }

    public override void _Process(double delta)
    {
        for (var i = _shots.Count - 1; i >= 0; i--)
        {
            _shots[i] = _shots[i] with { Age = _shots[i].Age + (float)delta };
            if (_shots[i].Age > ShotSeconds) _shots.RemoveAt(i);
        }
        _elapsed += Mathf.Min(delta, LongestFrame);
        while (_elapsed >= Simulation.TickSeconds)
        {
            _elapsed -= Simulation.TickSeconds;
            _before = Positions();
            skirmish.Step();
            foreach (var shot in skirmish.Simulation.Events.OfType<ShotEvent>())
            {
                var isEnemy = skirmish.Simulation.Soldiers[shot.SoldierId].Squad.Player != 0;
                _shots.Add((new(shot.From.X, shot.From.Z), new(shot.To.X, shot.To.Z), isEnemy, 0));
            }
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        foreach (var (from, to, isEnemy, age) in _shots)
        {
            // A dash that flies from the rifle to where the bullet ends.
            var length = from.DistanceTo(to);
            var head = Mathf.Min(length, age / ShotSeconds * (length + FireLength));
            var tail = Mathf.Max(0, age / ShotSeconds * (length + FireLength) - FireLength);
            if (tail < head) DrawLine(_view * from.MoveToward(to, tail), _view * from.MoveToward(to, head), ColorOf(isEnemy), LineWidth, true);
        }
        var soldiers = skirmish.Simulation.Soldiers;
        var share = (float)(_elapsed / Simulation.TickSeconds);
        foreach (var soldier in soldiers.OrderBy(soldier => soldier.Condition.IsConscious))
        {
            var now = new Vector2(soldier.Position.X, soldier.Position.Y);
            DrawMan(soldier, _view * _before[soldier.Id].Lerp(now, share), ColorOf(soldier.Squad.Player != 0));
        }
    }

    private void DrawMan(Soldier man, Vector2 place, Color color)
    {
        if (!man.Condition.IsConscious)
        {
            var arm = 0.45f * _scale;
            var faint = new Color(color, 0.55f);
            DrawLine(place + new Vector2(-arm, -arm), place + new Vector2(arm, arm), faint, LineWidth, true);
            DrawLine(place + new Vector2(-arm, arm), place + new Vector2(arm, -arm), faint, LineWidth, true);
            return;
        }
        var forward = _view.BasisXform(Vector2.FromAngle(man.Facing));
        if (man.Stance == Stance.Prone) DrawLine(place, place - forward * 1.5f, color, 0.5f * _scale, true);
        DrawLine(place, place + forward * 1.25f, color, LineWidth, true);
        DrawCircle(place, (man.Stance == Stance.Prone ? 0.36f : 0.5f) * _scale, color, true, -1, true);
    }

    private static Color ColorOf(bool isEnemy) => isEnemy ? Enemy : MenuStyle.Ink;

    private Vector2[] Positions() =>
        [.. skirmish.Simulation.Soldiers.Select(soldier => new Vector2(soldier.Position.X, soldier.Position.Y))];
}
