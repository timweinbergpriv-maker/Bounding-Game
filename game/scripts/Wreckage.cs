using System;
using System.Collections.Generic;
using System.Diagnostics;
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

    /// <summary>
    /// What still has to be built anew in the picture. A shell can change many things at once, and all of them in one
    /// picture would be felt as a jolt, so each picture takes on no more than fits into this time.
    /// </summary>
    private const double MostMilliseconds = 2;
    private readonly Queue<(int X, int Z)> _waitingCells = [];
    private readonly Dictionary<BattlefieldView.House, (float Damage, List<(int X, int Z)> Breaches, bool IsNew)> _waitingHouses = [];

    public override void _Ready()
    {
        Show(session.Current, isNew: false);
        while (ShowNext()) { }
        session.Ticked += Follow;
    }

    public override void _ExitTree() => session.Ticked -= Follow;

    public override void _Process(double delta)
    {
        var began = Stopwatch.GetTimestamp();
        while (ShowNext() && Stopwatch.GetElapsedTime(began).TotalMilliseconds < MostMilliseconds) { }
    }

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
            _waitingHouses[house] = (damage, breaches, isNew);
        }
        foreach (var (x, z) in broken)
        {
            if (!_cells.Add((x, z)) || field.Houses.Any(house => house.Building.Contains(x, z))) continue;
            _waitingCells.Enqueue((x, z));
        }
    }

    /// <summary>Builds one more thing anew. False when nothing is left to do.</summary>
    private bool ShowNext()
    {
        if (_waitingHouses.Count > 0)
        {
            var (house, (damage, breaches, isNew)) = _waitingHouses.First();
            _waitingHouses.Remove(house);
            var building = house.Building;
            field.ShowDamage(building, damage, breaches);
            if (damage < 1 || !isNew) return true;
            var middle = new System.Numerics.Vector2(building.X + building.Width / 2f, building.Z + building.Depth / 2f);
            effects.RaiseDust(session.Map.ToWorld(middle) + Vector3.Up, Math.Max(building.Width, building.Depth) * 0.45f);
            return true;
        }
        if (!_waitingCells.TryDequeue(out var cell)) return false;
        field.ShowWreck(cell.X, cell.Z);
        return true;
    }
}
