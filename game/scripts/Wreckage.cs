using System;
using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Keeps houses, walls, hedges and trees looking the way the player last saw them.</summary>
public partial class Wreckage(IGameSession session, BattlefieldView field, GrenadeEffects effects) : Node
{
    /// <summary>A house is built anew in the picture only when it looks different by about this much.</summary>
    private const float DamageStep = 0.08f;

    private readonly Dictionary<Building, (float Damage, int Breaches)> _houses = [];
    private readonly HashSet<(int X, int Z)> _cells = [];
    private WreckState[] _shown = [];

    public override void _Ready()
    {
        Show(session.Current, isNew: false);
        session.Ticked += Follow;
    }

    public override void _ExitTree() => session.Ticked -= Follow;

    private void Follow(Snapshot snapshot) => Show(snapshot, isNew: true);

    private void Show(Snapshot snapshot, bool isNew)
    {
        if (snapshot.Wrecks == _shown || snapshot.Wrecks.AsSpan().SequenceEqual(_shown)) return;
        _shown = snapshot.Wrecks;

        var damages = new Dictionary<(int, int), float>();
        var broken = new List<(int X, int Z)>();
        foreach (var wreck in _shown)
        {
            if (wreck.Kind == WreckKind.House) damages[(wreck.X, wreck.Z)] = wreck.Damage;
            else broken.Add((wreck.X, wreck.Z));
        }
        foreach (var house in field.Houses)
        {
            var building = house.Building;
            var breaches = broken.Where(cell => building.Contains(cell.X, cell.Z)).ToList();
            var damage = damages.GetValueOrDefault((building.X, building.Z));
            var last = _houses.GetValueOrDefault(building);
            if (last.Damage >= 1 || (breaches.Count == last.Breaches && damage < 1 && damage - last.Damage < DamageStep)) continue;
            _houses[building] = (damage, breaches.Count);
            field.ShowDamage(building, damage, breaches);
            if (damage < 1 || !isNew) continue;
            var middle = new System.Numerics.Vector2(building.X + building.Width / 2f, building.Z + building.Depth / 2f);
            effects.RaiseDust(session.Map.ToWorld(middle) + Vector3.Up, Math.Max(building.Width, building.Depth) * 0.45f);
        }
        foreach (var (x, z) in broken)
        {
            if (!_cells.Add((x, z)) || field.Houses.Any(house => house.Building.Contains(x, z))) continue;
            field.ShowWreck(x, z);
        }
    }
}
