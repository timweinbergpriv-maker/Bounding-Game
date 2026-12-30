using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

/// <summary>The stretchers in the field, carried or put down. The men on and around them are shown by <see cref="ArmyView"/>.</summary>
public partial class StretcherView(IGameSession session, Earthworks earthworks) : Node3D
{
    private readonly Dictionary<int, StretcherModel> _models = [];
    private readonly Dictionary<int, float> _heights = [];

    public override void _Process(double delta)
    {
        if (session.Current.Operation is not { } operation) return;
        // Down the stairs of a house it goes with the man on it.
        var lifts = session.Current.Soldiers.Where(man => man.Lift > 0).ToDictionary(man => man.Id, man => man.Lift);
        var before = session.Previous.Operation?.Stretchers.ToDictionary(stretcher => stretcher.Id) ?? [];
        foreach (var now in operation.Stretchers)
        {
            try
            {
                Show(now, before.GetValueOrDefault(now.Id, now), lifts.GetValueOrDefault(now.PatientId), (float)delta);
            }
            catch (Exception problem)
            {
                Faults.Note(problem);
            }
        }
        foreach (var id in _models.Keys.Except(operation.Stretchers.Select(stretcher => stretcher.Id)).ToList())
        {
            _models[id].QueueFree();
            _models.Remove(id);
            _heights.Remove(id);
        }
    }

    private void Show(in StretcherState now, in StretcherState last, float lift, float delta)
    {
        var position = SimVector.Lerp(last.Position, now.Position, session.Blend);
        var facing = Mathf.LerpAngle(last.Facing, now.Facing, session.Blend);
        var wanted = now.IsCarried ? StretcherModel.CarriedHeight : 0;
        if (!_models.TryGetValue(now.Id, out var model))
        {
            _models[now.Id] = model = new StretcherModel();
            _heights[now.Id] = wanted;
            AddChild(model);
        }
        // As quickly as the man on it is lifted.
        _heights[now.Id] = Mathf.Lerp(_heights[now.Id], wanted, 1 - Mathf.Exp(-5 * delta));
        var place = session.Map.ToWorld(position);
        model.Position = place + Vector3.Up * (_heights[now.Id] + earthworks.OffsetAt(place) + lift);
        model.Rotation = new Vector3(0, -facing, 0);
        model.HasPatient = now.PatientId >= 0;
    }
}
