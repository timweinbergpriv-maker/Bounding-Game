using System.Collections.Generic;
using System.Linq;
using Bounding.Sim;
using Godot;
using SimVector = System.Numerics.Vector2;

namespace Bounding.Game;

public enum PlanStroke
{
    /// <summary>The way the squad takes now.</summary>
    Way,

    /// <summary>Where it goes on to after that.</summary>
    Later,

    /// <summary>From where it will storm.</summary>
    Storm,

    /// <summary>Where it fires.</summary>
    Fire,
}

public sealed record PlanLine(SimVector[] Points, PlanStroke Stroke);

/// <summary>A few words at a place, such as what the squad does there. Beside the squad itself they need no name.</summary>
public sealed record PlanNote(SimVector Place, string Text, bool IsBesideSquad = false);

/// <summary>
/// The plan of one squad, ready to be drawn on the ground or on the map. Goal is where it is to
/// end up, Men are the places of its men there, Smoke is where smoke is to go.
/// </summary>
public sealed record PlanSketch(int SquadId, bool IsSelected, float Facing)
{
    public List<PlanLine> Lines { get; } = [];
    public List<PlanNote> Notes { get; } = [];

    /// <summary>Where it goes on to after its goal, one after the other.</summary>
    public List<SimVector> Stops { get; } = [];
    public SimVector? Goal { get; set; }
    public SimVector? Smoke { get; set; }
    public SimVector[] Men { get; set; } = [];
}

/// <summary>
/// Works out what is shown of the plans of the own squads: always those of the selection, all of
/// them while the player asks for it, and during the pause every order that is still waiting.
/// </summary>
public sealed class SquadPlans(IGameSession session, ArmyView army, Planning planning)
{
    /// <summary>Shorter ways are not worth a line.</summary>
    private const float ShortestLine = 3;

    /// <summary>Two notes this close to each other say one thing.</summary>
    private const float SamePlace = 6;

    private readonly WayPreview _preview = new(session.Map);
    private readonly Dictionary<(Command Command, int SquadId), SimVector[]?> _previews = [];
    private readonly SquadNames _callSigns = new(session);

    public List<PlanSketch> Sketch(bool all)
    {
        var men = session.Current.Soldiers
            .Where(man => man.Player == session.Player && man.IsFit).ToLookup(man => man.SquadId);
        var squads = session.Current.Squads
            .Where(squad => squad.Player == session.Player && men.Contains(squad.Id)).ToList();
        // The simulation spreads several squads by these. What is drawn begins where most of the men are.
        var centres = squads.ToDictionary(squad => squad.Id,
            squad => men[squad.Id].Aggregate(SimVector.Zero, (sum, man) => sum + man.Position) / men[squad.Id].Count());

        var roles = session.Current.Missions
            .SelectMany(mission => mission.Tasks.Select(task => (task.SquadId, Name: NameOf(mission.Kind, task.Role))))
            .ToLookup(task => task.SquadId, task => task.Name);
        var next = squads.ToDictionary(squad => squad.Id, squad => new List<QueuedStep>(squad.Next ?? []));
        var waiting = WaitingOrders(squads, men, centres, next);
        var sketches = new List<PlanSketch>();
        foreach (var squad in squads)
        {
            var isSelected = army.Selected.Contains(squad.Id);
            var orders = waiting.GetValueOrDefault(squad.Id) ?? [];
            if (!all && !isSelected && orders.Count == 0 && (!planning.IsHolding || next[squad.Id].Count == 0)) continue;
            var sketch = new PlanSketch(squad.Id, isSelected, orders.LastOrDefault(order => order.Target is not null)?.Facing ?? squad.Plan?.Facing ?? 0);
            // A waiting order ends the present plan, unless both can be done together.
            if (orders.All(order => GoesAlong(order.Command))) AddPresent(sketch, squad, army.PlaceOf(squad.Id), roles[squad.Id].FirstOrDefault(), sayWhenIdle: all);
            foreach (var order in orders) AddWaiting(sketch, order, army.PlaceOf(squad.Id));
            AddNext(sketch, next[squad.Id], army.PlaceOf(squad.Id));
            sketches.Add(sketch);
        }

        // As soon as there is more than one plan, every note says whose it is.
        if (sketches.Count(sketch => sketch.Notes.Count > 0) > 1)
            foreach (var sketch in sketches)
                for (var i = 0; i < sketch.Notes.Count; i++)
                    if (sketch.Notes[i] is { IsBesideSquad: false } note) sketch.Notes[i] = note with { Text = Words.Of($"{_callSigns[sketch.SquadId]}: {note.Text}") };
        return sketches;
    }

    private void AddPresent(PlanSketch sketch, in SquadState squad, SimVector centre, string? role, bool sayWhenIdle)
    {
        if (squad.Plan is not { } plan) return;
        var end = centre;
        if (plan.Way.Length > 1)
        {
            var rest = Remaining(plan.Way, centre);
            if (Length(rest) >= ShortestLine)
            {
                sketch.Lines.Add(new PlanLine(rest, PlanStroke.Way));
                end = rest[^1];
            }
        }

        if (plan.Aim is { } aim && plan.Deed is { } deed) AddDeed(sketch, deed, end, aim);
        else if (plan.Deed == Deed.BreakAway) sketch.Notes.Add(new PlanNote(end, OrderCard.NameOf(Deed.BreakAway)));

        if (plan.Goal is { } goal)
        {
            sketch.Goal = goal;
            var last = plan.Deed == Deed.Storm ? plan.Aim ?? end : end;
            if (SimVector.Distance(last, goal) > SamePlace) sketch.Lines.Add(new PlanLine([last, goal], PlanStroke.Later));
            if (sketch.Notes.All(note => SimVector.Distance(note.Place, goal) > SamePlace))
                sketch.Notes.Add(new PlanNote(goal, role ?? Planning.NameOf(plan.Approach)));
        }
        else if (sketch.Lines.Count > 0 && plan.Deed != Deed.BreakAway) sketch.Goal = end;

        if (sketch.Notes.Count > 0) return;
        if (role is not null) sketch.Notes.Add(new PlanNote(sketch.Goal ?? centre, role, IsBesideSquad: sketch.Goal is null));
        // What is wrong or special with a squad already stands on its sign.
        else if (sayWhenIdle && sketch.Lines.Count == 0 && squad.Trouble is null && TacticsView.DrillName(squad.Drill) is null)
            sketch.Notes.Add(new PlanNote(centre, "Hält die Stellung", IsBesideSquad: true));
    }

    /// <summary>What a squad does for the mission it has taken on.</summary>
    private static string NameOf(MissionKind mission, MissionRole role) => (mission, role) switch
    {
        (MissionKind.HoldLine, MissionRole.Hold) => "Hält die Linie",
        (MissionKind.HoldLine, MissionRole.Reserve) => "Reserve hinter der Linie",
        (MissionKind.SecureArea, MissionRole.Hold) => "Sichert den Bereich",
        (MissionKind.SecureArea, MissionRole.Reserve) => "Reserve im Bereich",
        (_, MissionRole.Support) => "Gibt Feuerschutz",
        (_, MissionRole.Assault) => "Greift das Ziel an",
        (_, MissionRole.Aid) => "Versorgt Verwundete",
        (_, MissionRole.Hold) => "Hält die Stellung",
        _ => "Reserve",
    };

    private static void AddDeed(PlanSketch sketch, Deed deed, SimVector from, SimVector aim)
    {
        if (deed == Deed.Smoke) sketch.Smoke = aim;
        if (SimVector.Distance(from, aim) >= ShortestLine)
            sketch.Lines.Add(new PlanLine([from, aim], deed switch
            {
                Deed.Storm => PlanStroke.Storm,
                Deed.Suppress or Deed.DroneStrike or Deed.Bombard => PlanStroke.Fire,
                _ => PlanStroke.Later,
            }));
        sketch.Notes.Add(new PlanNote(aim, OrderCard.NameOf(deed)));
    }

    /// <summary>What is to come after that, numbered in the order in which the squad will do it.</summary>
    private static void AddNext(PlanSketch sketch, List<QueuedStep> steps, SimVector centre)
    {
        var from = sketch.Goal ?? (sketch.Lines.Count > 0 ? sketch.Lines[^1].Points[^1] : centre);
        var number = sketch.Lines.Count > 0 || sketch.Goal is not null ? 2 : 1;
        foreach (var step in steps)
        {
            var place = step.Place ?? from;
            if (SimVector.Distance(from, place) >= ShortestLine)
                sketch.Lines.Add(new PlanLine([from, place], PlanStroke.Later));
            if (step.MovesSquad)
            {
                sketch.Stops.Add(place);
                from = place;
            }
            sketch.Notes.Add(new PlanNote(place, Words.Of($"{number++}. {Planning.NameOf(step)}")));
        }
    }

    private void AddWaiting(PlanSketch sketch, WaitingOrder order, SimVector centre)
    {
        if (order.Command is ActCommand { Deed: not Deed.Storm } act && order.Target is { } aim)
        {
            AddDeed(sketch, act.Deed, centre, aim);
            return;
        }
        if (order.Target is { } target)
        {
            if (!_previews.TryGetValue((order.Command, sketch.SquadId), out var way))
                _previews[(order.Command, sketch.SquadId)] = way = _preview.Find(centre, target);
            sketch.Lines.Add(new PlanLine(way ?? [centre, target], PlanStroke.Way));
            sketch.Goal = target;
            sketch.Men = order.Men;
        }
        sketch.Notes.Add(new PlanNote(order.Target ?? centre, Planning.NameOf(order.Command)));
    }

    /// <summary>What one squad is told to do once the match goes on. The target is missing when the deed has no place.</summary>
    private sealed record WaitingOrder(Command Command, SimVector? Target, float Facing, SimVector[] Men);

    private Dictionary<int, List<WaitingOrder>> WaitingOrders(List<SquadState> squads, ILookup<int, SoldierState> men, Dictionary<int, SimVector> centres, Dictionary<int, List<QueuedStep>> next)
    {
        var orders = new Dictionary<int, List<WaitingOrder>>();
        if (!planning.IsHolding)
        {
            _previews.Clear();
            return orders;
        }
        foreach (var command in session.Waiting)
        {
            if (command is ConductCommand) continue;
            var places = squads.Where(squad => command.SquadIds.Contains(squad.Id))
                .Select(squad => new SquadPlace(squad.Id, centres[squad.Id], men[squad.Id].Count(), session.ConductOf(squad.Id).Formation)).ToList();
            if (places.Count == 0) continue;
            if (command is QueueCommand { Next: var later })
            {
                var ends = places.Select(place => place with { Centre = EndOf(place.Id) }).ToList();
                foreach (var (id, place, _) in QueuedSteps.Places(later, ends, 0)) next[id].Add(QueuedSteps.Of(later, place));
                continue;
            }
            foreach (var (id, order) in OrdersOf(command, places, men[places[0].Id].First().Facing))
            {
                if (!orders.TryGetValue(id, out var list)) orders[id] = list = [];
                list.RemoveAll(earlier => Replaces(command, earlier.Command));
                list.Add(order);
                if (!GoesAlong(command)) next[id].Clear();
            }
        }
        return orders;

        // Where a squad will be once it has done all it has been told so far.
        SimVector EndOf(int id)
        {
            if (next[id].FindLast(step => step.MovesSquad) is { Place: { } last }) return last;
            if (orders.TryGetValue(id, out var given) && given.FindLast(order => !GoesAlong(order.Command))?.Target is { } target) return target;
            return squads.Find(squad => squad.Id == id).Plan?.Goal ?? centres[id];
        }
    }

    private IEnumerable<(int SquadId, WaitingOrder Order)> OrdersOf(Command command, List<SquadPlace> squads, float presentFacing)
    {
        if (command is MoveCommand { Order: var order })
        {
            var facing = order.Facing ?? Formations.TravelFacing(squads, order.Target, presentFacing);
            return Formations.Spread(order.Formation, squads, order.Target, facing)
                .Select(squad => (squad.Id, new WaitingOrder(new MoveCommand([squad.Id], order.FilledWith(session.ConductOf(squad.Id))), squad.Centre, facing,
                    [.. Formations.Slots(squad.Formation, squad.Size, squad.Centre, facing)])));
        }
        SimVector? target = command switch
        {
            ActCommand { Deed: not Deed.BreakAway } act when act.Target != default => act.Target,
            FortifyCommand fortify => (fortify.From + fortify.To) / 2,
            BuildCommand build => build.Position,
            AttackCommand attack => attack.Order.Target,
            _ => null,
        };
        return squads.Select(squad => (squad.Id, new WaitingOrder(command, target,
            target is { } place && place != squad.Centre ? Formations.Facing(place - squad.Centre) : presentFacing, [])));
    }

    /// <summary>Firing, smoke and rescue go along with a movement; everything else starts anew.</summary>
    private static bool GoesAlong(Command command) => command is ActCommand { Deed: Deed.Suppress or Deed.Smoke or Deed.Recover or Deed.Grenade or Deed.Scout or Deed.DroneStrike or Deed.Bombard };

    private static bool Replaces(Command next, Command earlier) => !GoesAlong(next)
        || (next is ActCommand act && act.Deed != Deed.Smoke && earlier is ActCommand other && other.Deed == act.Deed);

    /// <summary>The part of a way that still lies ahead, beginning where the squad is now.</summary>
    private static SimVector[] Remaining(SimVector[] way, SimVector here)
    {
        var next = 1;
        var least = float.MaxValue;
        for (var i = 1; i < way.Length; i++)
        {
            var along = way[i] - way[i - 1];
            var share = Mathf.Clamp(SimVector.Dot(here - way[i - 1], along) / Mathf.Max(along.LengthSquared(), 0.01f), 0, 1);
            var distance = SimVector.Distance(here, way[i - 1] + along * share);
            if (distance >= least) continue;
            (least, next) = (distance, i);
        }
        return [here, .. way[next..]];
    }

    private static float Length(SimVector[] way) => way.Zip(way.Skip(1), SimVector.Distance).Sum();
}
