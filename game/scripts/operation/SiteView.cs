using System.Collections.Generic;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>A flag on every site in the colour of whoever holds it, as far as the player knows.</summary>
public partial class SiteView(IGameSession session) : Node3D
{
    public static readonly Color OwnCloth = new("f4f1e8");
    public static readonly Color FreeCloth = new("8f8b7f");

    private readonly List<(MeshInstance3D Flag, Color Cloth)> _flags = [];

    public override void _Process(double delta)
    {
        if (session.Current.Operation is not { } operation) return;
        for (var i = 0; i < operation.Sites.Length; i++)
        {
            var site = operation.Sites[i];
            var cloth = site.Owner < 0 ? FreeCloth : site.Owner == session.Player ? OwnCloth : SideColors.EnemyCloth;
            if (i < _flags.Count && _flags[i].Cloth == cloth) continue;
            var flag = FlagModel.Create(cloth);
            flag.Position = session.Map.ToWorld(site.Position);
            AddChild(flag);
            if (i < _flags.Count)
            {
                _flags[i].Flag.QueueFree();
                _flags[i] = (flag, cloth);
            }
            else _flags.Add((flag, cloth));
        }
    }
}
