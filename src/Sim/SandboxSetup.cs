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

    /// <summary>The works that stand on the map just now, and the cells of each by its key.</summary>
    private SandboxWork[] _raised = [];
    private readonly Dictionary<int, List<int>> _cells = [];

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

    /// <summary>
    /// Where the men of a squad on foot will about stand once it is put there: in the trench, the nest or behind the
    /// sandbags at that place, and whoever has no room there in the field behind it.
    /// </summary>
    public List<Vector2> PlacesOf(SandboxSquad squad)
    {
        var (works, world) = (_match.World.Works, _match.World);
        // A squad that is being moved may take its own places again.
        var number = Array.FindIndex(Plan.Squads, one => one.Key == squad.Key);
        var men = number < 0 ? new Squad(world, squad.Player, squad.Type) : world.Squads[number];
        var (centre, left) = (squad.Place, Balance.Default.Squads[squad.Type].Size);
        var places = new List<Vector2>();
        if (Map.HouseAt(centre) is null)
        {
            Take(works.NestAt(centre));
            if (left > 0) Take(works.PostsAt(centre, left, men));
            if (left > 0) Take(works.BreastworkAt(centre, left, squad.Facing, men));
        }
        if (left > 0) places.AddRange(Formations.Slots(men.Formation, left, centre, squad.Facing));
        return places;

        void Take(List<Vector2> found)
        {
            if (found.Count == 0) return;
            places.AddRange(found.Take(left));
            left -= Math.Min(left, found.Count);
            centre -= Formations.Direction(squad.Facing) * 4;
        }
    }

    /// <summary>The cells a work stands on. None where the ground did not allow any of it.</summary>
    public IReadOnlyList<int> CellsOf(int work) => _cells.GetValueOrDefault(work) ?? [];

    /// <summary>The key of the work at a place, or null. Of two that meet there the later one counts, which lies on top.</summary>
    public int? WorkAt(Vector2 place, float within = 1.2f)
    {
        var near = Plan.Works.Select((work, i) => (work.Key, Order: i, Distance: CellsOf(work.Key).Select(cell => Vector2.Distance(Map.Centre(cell), place)).DefaultIfEmpty(float.MaxValue).Min()))
            .Where(work => work.Distance <= within).OrderBy(work => work.Distance).ThenByDescending(work => work.Order).ToList();
        return near.Count == 0 ? null : near[0].Key;
    }

    /// <summary>Digging all of it once more for every squad that is moved would take too long.</summary>
    private void Raise()
    {
        if (ReferenceEquals(Plan.Works, _raised)) return;
        _match.World.Works.Clear();
        _cells.Clear();
        foreach (var work in Plan.Works) _cells[work.Key] = Sandbox.Raise(_match.World, work);
        _raised = Plan.Works;
    }

    private Snapshot Show()
    {
        _match.Clear();
        Raise();
        Sandbox.Deploy(_match, Plan);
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
