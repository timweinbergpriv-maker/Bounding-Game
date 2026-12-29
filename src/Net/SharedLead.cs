using Bounding.Sim;

namespace Bounding.Net;

/// <summary>
/// Two people who lead one side together share out its squads: each squad follows one of them, and
/// he can hand it to the other. What belongs to the side as a whole, such as supply, buildings and
/// missions drawn on the map, stays open to both.
/// </summary>
public interface ISharedLead
{
    /// <summary>
    /// True while the squads of the side are shared out between two people. False in a match against
    /// each other and while one of the two plays on alone, who then leads every squad.
    /// </summary>
    bool IsShared { get; }

    /// <summary>Whether this player may give orders to the squad.</summary>
    bool Leads(int squad);

    /// <summary>Gives squads of his own to the other player. Squads he does not lead are left out.</summary>
    void HandOver(int[] squads);

    /// <summary>Squads have changed hands, or the sharing has begun or ended.</summary>
    event Action? LeadChanged;
}

/// <summary>
/// Who leads which squad of a side that two people lead together. The host keeps it, one for each
/// such side. Seat 0 is who came first to the side, on his own side the host, and seat 1 who joined him.
/// </summary>
internal sealed class LeadBook(int side)
{
    /// <summary>How long a wish for a new squad may wait for its turn in the simulation before it counts as refused.</summary>
    private const int PatienceTicks = 20;

    private readonly Dictionary<int, int> _seats = [];
    private readonly Dictionary<int, int> _men = [];

    /// <summary>For every building, who ordered the squads that wait in its queue, in their order.</summary>
    private readonly Dictionary<int, List<int>> _ordered = [];
    private readonly Dictionary<int, SquadQueue> _queues = [];
    private readonly List<(int Structure, int Seat, int Tick)> _asked = [];
    private int _tick;

    /// <summary>The squads a seat leads, the fallen ones included.</summary>
    public int[] Of(int seat) => [.. _seats.Where(entry => entry.Value == seat).Select(entry => entry.Key).Order()];

    public bool Leads(int seat, int squad) => _seats.GetValueOrDefault(squad) == seat;

    /// <summary>True if the seat leads a squad that still has men.</summary>
    public bool HasAny(int seat) => _seats.Any(entry => entry.Value == seat && _men.GetValueOrDefault(entry.Key) > 0);

    /// <summary>
    /// What is left of a command for the squads its sender leads, or null if nothing is. A command
    /// that names no squads, or that also stands for something of the whole side, always goes on.
    /// </summary>
    public Command? Allow(int seat, Command command)
    {
        if (command is RecruitCommand recruit) _asked.Add((recruit.StructureId, seat, _tick));
        if (command.SquadIds.Length == 0) return command;
        int[] led = [.. command.SquadIds.Where(squad => Leads(seat, squad))];
        if (led.Length == command.SquadIds.Length) return command;
        // A building site and a mission on the map are there for both, with or without squads of one's own.
        return led.Length == 0 && command is not (BuildCommand or SetMissionCommand or QueueCommand { Next: BuildCommand }) ? null : command with { SquadIds = led };
    }

    /// <summary>Moves squads from one seat to the other. True if any changed hands.</summary>
    public bool HandOver(int from, IEnumerable<int> squads)
    {
        var changed = false;
        foreach (var squad in squads.Distinct())
        {
            if (!_seats.TryGetValue(squad, out var seat) || seat != from) continue;
            _seats[squad] = 1 - from;
            changed = true;
        }
        return changed;
    }

    /// <summary>
    /// Deals out every squad anew, so that both get about as many men. For the moment the other
    /// player comes in and has nothing to lead yet.
    /// </summary>
    public void ShareOut()
    {
        int[] men = [0, 0];
        foreach (var squad in _seats.Keys.Order().ToList())
        {
            // The guest gets the first one: in an operation that is the riflemen, and the engineers stay with who set up the match.
            var seat = men[1] <= men[0] ? 1 : 0;
            _seats[squad] = seat;
            men[seat] += _men.GetValueOrDefault(squad);
        }
    }

    /// <summary>
    /// Takes in the state after a tick. A new squad goes to who ordered it, and one that nobody
    /// ordered to who has fewer men, or to the one who is there while he is alone. True if a squad came.
    /// </summary>
    /// <param name="present">The seat that is taken while only one of the two is there.</param>
    public bool Update(Snapshot snapshot, bool isShared, int present = 0)
    {
        _tick = snapshot.Tick;
        _men.Clear();
        foreach (var soldier in snapshot.Soldiers)
            if (soldier.Player == side && soldier.Wound < Wound.Critical) _men[soldier.SquadId] = _men.GetValueOrDefault(soldier.SquadId) + 1;

        var structures = snapshot.Operation?.Structures.Where(structure => structure.Player == side).ToList() ?? [];
        var changed = false;
        foreach (var squad in snapshot.Squads)
        {
            if (squad.Player != side || _seats.ContainsKey(squad.Id)) continue;
            // On a tie the guest comes first, as when everything is dealt out at once.
            var seat = Deliver(squad.Type) ?? (!isShared ? present : MenOf(1) <= MenOf(0) ? 1 : 0);
            _seats[squad.Id] = seat;
            changed = true;
        }

        // What is new at the end of a queue was ordered by who asked for it last.
        foreach (var structure in structures)
        {
            var orders = _ordered.GetValueOrDefault(structure.Id) ?? (_ordered[structure.Id] = []);
            if (orders.Count > structure.Queue.Count) orders.RemoveRange(structure.Queue.Count, orders.Count - structure.Queue.Count);
            while (orders.Count < structure.Queue.Count)
            {
                var asked = _asked.FindIndex(wish => wish.Structure == structure.Id);
                orders.Add(asked < 0 ? present : _asked[asked].Seat);
                if (asked >= 0) _asked.RemoveAt(asked);
            }
            _queues[structure.Id] = structure.Queue;
        }
        foreach (var gone in _ordered.Keys.Where(id => !structures.Exists(structure => structure.Id == id)).ToList())
        {
            _ordered.Remove(gone);
            _queues.Remove(gone);
        }
        _asked.RemoveAll(wish => _tick - wish.Tick > PatienceTicks);
        return changed;

        int MenOf(int seat) => _seats.Where(entry => entry.Value == seat).Sum(entry => _men.GetValueOrDefault(entry.Key));

        // The squad that has just come out of a building: the first of its queue, as it stood before this tick.
        // A queue that looks the same as before may still have given one and taken the same kind in at its end.
        int? Deliver(SquadType type)
        {
            foreach (var mustHaveMoved in new[] { true, false })
            {
                foreach (var structure in structures)
                {
                    if (!_queues.TryGetValue(structure.Id, out var before) || before.First != type) continue;
                    var stands = structure.Queue.Count >= before.Count && structure.Queue.Types.Take(before.Count).SequenceEqual(before.Types);
                    if (mustHaveMoved && stands) continue;
                    if (!_ordered.TryGetValue(structure.Id, out var orders) || orders.Count == 0) continue;
                    var seat = orders[0];
                    orders.RemoveAt(0);
                    _queues[structure.Id] = new SquadQueue([.. before.Types.Skip(1)]);
                    return seat;
                }
            }
            return null;
        }
    }
}
