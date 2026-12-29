using System.Numerics;

namespace Bounding.Sim;

public enum ContactKind : byte
{
    Unknown,
    Infantry,
    MachineGun,

    /// <summary>An armoured vehicle.</summary>
    Vehicle,
}

/// <summary>An enemy as one soldier knows him. It may be old, vague or wrong.</summary>
public sealed class Contact
{
    public required int EnemyId { get; init; }
    public required ContactKind Kind { get; set; }
    public required Vector2 Position { get; set; }

    /// <summary>Radius in metres in which the enemy may be.</summary>
    public required float Uncertainty { get; set; }

    public required int Tick { get; set; }

    /// <summary>Height above the ground of what can be seen of him.</summary>
    public float Height { get; set; } = 1;

    /// <summary>How high above the ground of his place he stands: more than 0 upstairs in a house.</summary>
    public float Lift { get; internal set; }

    /// <summary>The floor that belongs to it.</summary>
    internal int Storey => Lift > Building.StoreyHeight / 2 ? 1 : 0;

    public bool IsVisible { get; set; }

    /// <summary>
    /// Metres per second by which his place gets less certain while he is out of view: little
    /// for a man last seen settled in a position, much for one on the move.
    /// </summary>
    internal float Drift { get; set; } = Balance.Default.Perception.UncertaintyGrowth;

    /// <summary>How fast it goes and where to, as long as it is in view.</summary>
    internal Vector2 Velocity { get; set; }

    /// <summary>True for what bullets and splinters do nothing to.</summary>
    public bool IsArmoured => Kind == ContactKind.Vehicle;

    public float Danger => Kind switch { ContactKind.Vehicle => 6, ContactKind.MachineGun => 4, _ => 1 };
}

/// <summary>
/// Everything a soldier knows about the enemy. <see cref="Perception"/> writes it, decisions
/// read only this and never the true state of the enemy.
/// </summary>
public sealed class Knowledge
{
    private readonly SortedDictionary<int, Contact> _contacts = [];

    /// <summary>The same as a plain list. Everyone goes through his contacts many times in each step, while they seldom come and go.</summary>
    [NotSaved] private readonly List<Contact> _list = [];
    [NotSaved] private bool _isListed;

    public IReadOnlyList<Contact> Contacts => All;

    /// <summary>For the many loops of one step: <c>foreach</c> runs through a list without making anything.</summary>
    internal List<Contact> All
    {
        get
        {
            if (_isListed) return _list;
            _isListed = true;
            _list.Clear();
            _list.AddRange(_contacts.Values);
            return _list;
        }
    }

    public Contact? About(int enemyId) => _contacts.GetValueOrDefault(enemyId);

    internal void Forget(int enemyId)
    {
        if (_contacts.Remove(enemyId)) _isListed = false;
    }

    private readonly HashSet<int> _down = [];

    /// <summary>True for an enemy he has seen lying there, out of the fight.</summary>
    public bool HasSeenDown(int enemyId) => _down.Contains(enemyId);

    /// <summary>He sees this enemy lie there: no danger from him any more.</summary>
    internal void SeeDown(int enemyId)
    {
        Forget(enemyId);
        _down.Add(enemyId);
    }

    /// <summary>Takes in a report, unless he knows better already.</summary>
    internal bool Learn(int enemyId, ContactKind kind, Vector2 position, float uncertainty, int tick, float lift = 0)
    {
        _down.Remove(enemyId);
        if (_contacts.TryGetValue(enemyId, out var known))
        {
            if (known.IsVisible || known.Uncertainty <= uncertainty) return false;
            known.Position = position;
            known.Lift = lift;
            known.Uncertainty = uncertainty;
            known.Tick = tick;
            if (kind != ContactKind.Unknown) known.Kind = kind;
            return true;
        }
        _contacts[enemyId] = new Contact
        {
            EnemyId = enemyId,
            Kind = kind,
            Position = position,
            Lift = lift,
            Uncertainty = uncertainty,
            Tick = tick,
        };
        _isListed = false;
        return true;
    }

    internal void Age(int tick, float seconds)
    {
        var rules = Balance.Default.Perception;
        List<int>? expired = null;
        foreach (var contact in All)
        {
            if (contact.IsVisible) continue;
            contact.Uncertainty = MathF.Max(contact.Uncertainty,
                MathF.Min(rules.MaxUncertainty, contact.Uncertainty + contact.Drift * seconds));
            var limit = contact.Kind != ContactKind.Infantry && contact.Kind != ContactKind.Unknown ? rules.ForgetMachineGunSeconds : rules.ForgetSeconds;
            if ((tick - contact.Tick) * Simulation.TickSeconds > limit) (expired ??= []).Add(contact.EnemyId);
        }
        if (expired is null) return;
        foreach (var id in expired) Forget(id);
    }
}
