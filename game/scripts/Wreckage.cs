using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Bounding.Sim;
using Godot;

namespace Bounding.Game;

/// <summary>Keeps houses, walls, hedges and trees looking the way the player last saw them.</summary>
public partial class Wreckage(IGameSession session, BattlefieldView field, GrenadeEffects effects, Debris? debris = null) : Node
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

    /// <summary>Plaster, bricks and tiles come off where a house has been hit.</summary>
    private void ThrowBricks(Building building)
    {
        var middle = session.Map.ToWorld(new System.Numerics.Vector2(building.X + building.Width / 2f, building.Z + building.Depth / 2f));
        if (effects.BlastNear(middle) is not { } blast) return;
        var edge = new Vector3(Mathf.Clamp(blast.Place.X, building.X, building.X + building.Width), middle.Y, Mathf.Clamp(blast.Place.Z, building.Z, building.Z + building.Depth));
        debris?.Throw(edge + Vector3.Up * 1.5f, middle, 0.5f + 0.15f * blast.Size, 14, new Color("a4654a"), 0.13f, 1.6f, 1.2f);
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
            if (wreck.Kind == WreckKind.Bridge)
            {
                foreach (var bridge in session.Map.Bridges.Where(bridge => bridge.X == wreck.X && bridge.Z == wreck.Z))
                    field.ShowBridge(bridge, wreck.Damage >= 1 ? BridgeCondition.Down : BridgeCondition.Mended);
            }
            else if (wreck.Kind == WreckKind.House) damages[(wreck.X, wreck.Z)] = wreck.Damage;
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

    /// <summary>What has just been hit is seen flying apart. What was broken before lies there already.</summary>
    private void ShowWreck(int x, int z)
    {
        var place = session.Map.ToWorld(new System.Numerics.Vector2(x + 0.5f, z + 0.5f));
        var blast = effects.BlastNear(place);
        var kind = field.ShowWreck(x, z, blast?.Place, fallen => effects.RaiseDust(fallen, 0.8f));
        if (blast is not { } burst || debris is null) return;
        var force = 0.6f + 0.25f * burst.Size;
        switch (kind)
        {
            case Terrain.LowWall: debris.Throw(place, burst.Place, force, 16, new Color("a39c8b"), 0.17f); break;
            case Terrain.Tree:
                debris.Throw(place, burst.Place, force, 14, new Color("a88c62"), 0.05f, 6);
                debris.Throw(place + Vector3.Up * 2.5f, burst.Place, force, 16, new Color("5f7034"), 0.09f, 1.6f, 1.6f);
                break;
            case Terrain.Hedge: debris.Throw(place, burst.Place, force, 16, new Color("55672f"), 0.07f, 2.5f, 0.6f); break;
        }
    }

    /// <summary>Builds one more thing anew. False when nothing is left to do.</summary>
    private bool ShowNext()
    {
        foreach (var (house, (damage, breaches, isNew)) in _waitingHouses)
        {
            // Hit again before the last hit could be shown.
            if (field.IsBeingBuilt(house)) continue;
            _waitingHouses.Remove(house);
            var building = house.Building;
            field.ShowDamage(house, damage, breaches, isBeside: isNew);
            if (isNew && damage < 1) ThrowBricks(building);
            if (damage < 1 || !isNew) return true;
            var middle = new System.Numerics.Vector2(building.X + building.Width / 2f, building.Z + building.Depth / 2f);
            debris?.Throw(session.Map.ToWorld(middle) + Vector3.Up, session.Map.ToWorld(middle), 1.1f, 60, new Color("9a5d42"), 0.15f, 1.5f, Math.Min(building.Width, building.Depth) * 0.5f);
            effects.RaiseDust(session.Map.ToWorld(middle) + Vector3.Up, Math.Max(building.Width, building.Depth) * 0.45f);
            return true;
        }
        if (!_waitingCells.TryDequeue(out var cell)) return false;
        ShowWreck(cell.X, cell.Z);
        return true;
    }
}
