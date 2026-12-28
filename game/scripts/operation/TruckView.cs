using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

/// <summary>The lorries that bring the supply along the roads, as far as the player sees them.</summary>
public partial class TruckView(IGameSession session) : Node3D
{
    private readonly Dictionary<int, TruckModel> _models = [];
    private readonly Dictionary<int, EngineSound> _engines = [];

    public override void _Process(double delta)
    {
        if (session.Current.Operation is not { } operation) return;
        var before = session.Previous.Operation?.Trucks.ToDictionary(truck => truck.Id) ?? [];
        var seen = new HashSet<int>();
        foreach (var now in operation.Trucks)
        {
            // A lorry that has just set out or come into view has no earlier place to blend from.
            var last = before.GetValueOrDefault(now.Id, now);
            var position = SimVector.Lerp(last.Position, now.Position, session.Blend);
            var facing = Mathf.LerpAngle(last.Facing, now.Facing, session.Blend);
            if (!_models.TryGetValue(now.Id, out var model))
            {
                model = new TruckModel(now.Player == session.Player);
                _models[now.Id] = model;
                AddChild(model);
                _engines[now.Id] = new EngineSound { Position = Vector3.Up };
                model.AddChild(_engines[now.Id]);
                model.Position = session.Map.ToWorld(position);
            }
            seen.Add(now.Id);
            if (now.IsWreck && _engines.Remove(now.Id, out var engine))
            {
                engine.FadeOut(this);
                model.BurnOut();
            }

            // It lies on the road as the ground rises and falls under its axles.
            var ahead = new SimVector(Mathf.Cos(facing), Mathf.Sin(facing)) * (TruckModel.Length / 2 - 0.8f);
            Vector3 front = session.Map.ToWorld(position + ahead), back = session.Map.ToWorld(position - ahead);
            var along = (front - back).Normalized();
            var side = Vector3.Up.Cross(along).Normalized();
            // Taken from the picture, so that the engine idles as well while the battle is held.
            if (delta > 0 && _engines.TryGetValue(now.Id, out var running)) running.Speed = model.Position.DistanceTo((front + back) / 2) / (float)delta;
            model.Transform = new Transform3D(new Basis(along, side.Cross(along) * -1, side * -1).Orthonormalized(), (front + back) / 2);
        }
        foreach (var id in _models.Keys.Where(id => !seen.Contains(id)).ToList())
        {
            if (_engines.Remove(id, out var engine)) engine.FadeOut(this);
            _models[id].QueueFree();
            _models.Remove(id);
        }
    }
}
