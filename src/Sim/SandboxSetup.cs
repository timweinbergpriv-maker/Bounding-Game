using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// The practice ground while the player sets it up. For the view it is a match in which nothing moves:
/// after every change it shows the men exactly where they will stand when the match begins.
/// </summary>
public sealed class SandboxSetup : IGameSession
{
    /// <summary>Numbers of men and vehicles go by the key of their squad, so that everybody else stays the same when one squad goes.</summary>
    private const int MostPerSquad = 32;

    // Measuring a map takes too long to do it again for every change.
    private readonly Simulation _match;
    private readonly Stack<SandboxPlan> _before = new();

    public SandboxSetup(GameMap map, SandboxPlan plan)
    {
        (Map, Plan, _match) = (map, plan, new Simulation(map, seed: 1));
        Previous = Current = Show();
    }

    public event Action<Snapshot>? Ticked;

    public int Player => 0;
    public GameMap Map { get; }
    public Snapshot Previous { get; private set; }
    public Snapshot Current { get; private set; }
    public float Blend => 1;

    public SandboxPlan Plan { get; private set; }
    public bool CanUndo => _before.Count > 0;

    /// <summary>Nobody takes orders before the match begins.</summary>
    public void Send(Command command)
    {
    }

    public void Advance(double seconds)
    {
    }

    public void Change(SandboxPlan plan)
    {
        if (ReferenceEquals(plan, Plan)) return;
        _before.Push(Plan);
        Take(plan);
    }

    public void Undo()
    {
        if (_before.TryPop(out var plan)) Take(plan);
    }

    private void Take(SandboxPlan plan)
    {
        Plan = plan;
        Previous = Current = Show();
        Ticked?.Invoke(Current);
    }

    /// <summary>Whether a squad may be put there at all. Where exactly each man stands is found out when it is.</summary>
    public bool CanPut(SquadType type, Vector2 place)
    {
        if (place.X < 1 || place.Y < 1 || place.X > Map.Width - 1 || place.Y > Map.Depth - 1) return false;
        if (Balance.Default.Squads[type].Vehicle is null) return Map.IsPassable(place) || Map.HouseAt(place) is not null;
        return Map.HouseAt(place) is null && Pathfinder.IsDrivable(Map, (int)place.X, (int)place.Y);
    }

    private Snapshot Show()
    {
        _match.Clear();
        _match.BeginSandbox(Plan);
        var shown = _match.TakePicture(Player);
        int KeyOf(int squad) => Plan.Squads[squad].Key;
        var first = _match.Squads.ToDictionary(squad => squad.Id, squad => squad.Members[0].Id);
        return shown with
        {
            Soldiers = [.. shown.Soldiers.Select(man => man with { Id = KeyOf(man.SquadId) * MostPerSquad + man.Id - first[man.SquadId], SquadId = KeyOf(man.SquadId) })],
            Squads = [.. shown.Squads.Select(squad => squad with { Id = KeyOf(squad.Id) })],
            Vehicles = [.. shown.Vehicles.Select(vehicle => vehicle with { Id = KeyOf(vehicle.SquadId), SquadId = KeyOf(vehicle.SquadId) })],
            Air = AirState.Empty,
        };
    }
}
