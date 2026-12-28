using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Shows the buildings of the bases that the player knows of, and those he has ordered during a pause.</summary>
public partial class StructureView(IGameSession session) : Node3D
{
    private readonly Dictionary<int, StructureModel> _models = [];
    private readonly List<FootprintGhost> _planned = [];

    public override void _Process(double delta)
    {
        if (session.Current.Operation is not { } operation) return;
        foreach (var structure in operation.Structures)
        {
            if (!_models.TryGetValue(structure.Id, out var model))
            {
                model = new StructureModel(structure.Kind, structure.Width, structure.Depth, Balance.Default.Operation.Structures[structure.Kind].Height,
                    structure.Player == session.Player) { Position = GroundOf(session.Map, structure.X, structure.Z, structure.Width, structure.Depth) };
                _models[structure.Id] = model;
                AddChild(model);
            }
            model.Built = structure.Built;
        }
        // What an explosion has destroyed is gone.
        foreach (var id in _models.Keys.Where(id => !operation.Structures.Any(structure => structure.Id == id)).ToList())
        {
            _models[id].QueueFree();
            _models.Remove(id);
        }

        // What waits for the end of a pause is shown as an outline, so that the click is not lost on the player.
        var waiting = session.Waiting.OfType<BuildCommand>().ToList();
        while (_planned.Count < waiting.Count)
        {
            _planned.Add(new FootprintGhost());
            AddChild(_planned[^1]);
        }
        for (var i = 0; i < _planned.Count; i++)
        {
            _planned[i].Visible = i < waiting.Count;
            if (i >= waiting.Count) continue;
            var (x, z, width, depth) = BuildRules.Footprint(waiting[i].Kind, waiting[i].Position, waiting[i].IsTurned);
            _planned[i].Show(session.Map, x, z, width, depth, Balance.Default.Operation.Structures[waiting[i].Kind].Height, isAllowed: true);
        }
    }

    /// <summary>The middle of the cells, as high as the highest ground under them.</summary>
    public static Vector3 GroundOf(GameMap map, int x, int z, int width, int depth)
    {
        var height = float.MinValue;
        foreach (var cx in new[] { x, x + width })
            foreach (var cz in new[] { z, z + depth })
                height = Mathf.Max(height, GroundModel.Height(map, cx, cz));
        return new Vector3(x + width / 2f, height, z + depth / 2f);
    }
}
