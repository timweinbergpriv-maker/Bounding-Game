using System.Numerics;

namespace Bounding.Sim;

/// <summary>Orders that wait until a squad is done with the ones before.</summary>
public sealed partial class Simulation
{
    /// <summary>An order that counts at once ends the mission of the squad and whatever was to come later.</summary>
    private void TakeOver(Squad squad)
    {
        _world.Missions.Release(squad);
        squad.Queue.Clear();
    }

    /// <summary>Puts an order at the end of what each of the squads has to do. False when it is not possible at all.</summary>
    private bool PutOff(int player, List<Squad> squads, Command command)
    {
        Structure? building = null;
        if (command is BuildCommand build)
        {
            // The site is marked out and paid for right away, only the work waits.
            building = _world.Operation?.Order(player, build with { SquadIds = [] });
            if (building is null) return false;
            squads = [.. squads.Where(squad => squad.Type == SquadType.Engineer)];
            if (squads.Count == 0) return true;
        }
        // The place of each squad is remembered as its distance from the target, so both have to lie on the map.
        command = command switch
        {
            MoveCommand move => move with { Order = move.Order with { Target = Clamp(move.Order.Target) } },
            AttackCommand attack => attack with { Order = attack.Order with { Target = Clamp(attack.Order.Target) } },
            _ => command,
        };
        WorkPlan? plan = null;
        if (command is FortifyCommand { Joins: true } help)
        {
            plan = _world.Works.PlanAt(player, help.From);
            if (plan is null)
            {
                foreach (var squad in squads) squad.Reasons.Refuse(NothingToBuild);
                return true;
            }
            command = help with { Kind = plan.Kind };
        }
        // Sent on together with a vehicle, whoever sits in it by then drives along.
        if (command is MoveCommand or AttackCommand && squads.Exists(squad => squad.Vehicle is not null)) squads.RemoveAll(squad => squad.Queue.EndsAboard);
        var able = squads.Where(squad => WhyNever(squad, command) is null).ToList();
        if (able.Count == 0)
        {
            foreach (var squad in squads) squad.Reasons.Refuse(WhyNever(squad, command)!);
            return true;
        }

        var places = able.Select(squad => new SquadPlace(squad.Id, squad.Queue.End, squad.Fit.Count(), squad.Conduct.Formation)).ToList();
        var shares = command is FortifyCommand { Joins: false } line ? SharesOf(line, places) : [];
        // What is to be built is marked out right away as well, only the work waits.
        var works = new Dictionary<int, (WorkPlan Plan, List<int> Own)>();
        foreach (var (id, share) in shares)
        {
            var order = (FortifyCommand)command;
            Vector2[] path = [.. order.Path.Select(Clamp)];
            if (_world.Squads[id].Tactics.LayOut(order.Kind, path, order.Facing, order.HasCoveredWay, share, plan) is not { } work) continue;
            works[id] = work;
            if (WorkLayout.Length(path) >= WorkLayout.ShortestLine) plan = work.Plan;
        }
        foreach (var (id, place, facing) in QueuedSteps.Places(command, places, able[0].Leader!.Facing).ToList())
        {
            var squad = _world.Squads[id];
            if (command is FortifyCommand { Joins: false } && !works.ContainsKey(id)) continue;
            // A mission goes on for ever, so nothing would ever come after it.
            _world.Missions.Release(squad);
            var order = new QueuedOrder(command, place is { } there ? Clamp(there) : null, facing, shares.GetValueOrDefault(id), building,
                works.TryGetValue(id, out var own) ? own.Plan : plan, works.TryGetValue(id, out own) ? own.Own : null);
            if (squad.Queue.RepeatsPresent(order)) Begin(squad, order);
            else squad.Queue.Add(order);
        }
        _world.Acknowledge(able[0], "Verstanden.");
        return true;
    }

    /// <summary>Why this squad will not be able to do that later either. What only depends on where it is then does not count.</summary>
    private static string? WhyNever(Squad squad, Command command) => command switch
    {
        ActCommand { Deed: Deed.Dismount } => null,
        ActCommand act when squad.Ride is null => squad.Reasons.WhyUnable(act.Deed),
        FortifyCommand build when squad.Ride is null => squad.Reasons.WhyUnable(build.HasCoveredWay ? WorkKind.Dugout : build.Kind),
        _ => null,
    };

    /// <summary>Which part of a line each squad builds, in the order in which they come to stand along it.</summary>
    private static Dictionary<int, (int First, int End, int All)> SharesOf(FortifyCommand build, List<SquadPlace> squads)
    {
        var isLine = WorkLayout.Length(build.Path) >= WorkLayout.ShortestLine;
        var along = WorkLayout.Along(build.Path);
        var (all, before) = (squads.Sum(squad => squad.Size), 0);
        var shares = new Dictionary<int, (int, int, int)>();
        foreach (var squad in squads.OrderBy(squad => isLine ? Vector2.Dot(squad.Centre, along) : 0).ThenBy(squad => squad.Id))
        {
            shares[squad.Id] = isLine ? (before, before + squad.Size, all) : (0, squad.Size, squad.Size);
            before += squad.Size;
        }
        return shares;
    }

    /// <summary>Gives a squad its next order when it is done with the one before.</summary>
    private void GoOn(Squad squad)
    {
        if (squad.Queue.IsEmpty) return;
        // Beaten off, a squad does not go on as if the place were its own. What then is up to the player.
        if (squad.Tactics.HasFailedToStorm)
        {
            squad.Queue.Clear();
            squad.Reasons.Refuse("Sturm gescheitert, die weiteren Befehle entfallen");
            return;
        }
        var wasCutOff = squad.Reasons.IsCutOff && squad.HasDestination;
        var refusal = squad.Reasons.Refusal;
        if (squad.Queue.TakeNext() is not { } next) return;
        Begin(squad, next);
        // Why the last order came to nothing is still news, although the squad goes on.
        if (squad.Reasons.Refusal is null && (wasCutOff ? "Kein Weg zum letzten Ziel, macht mit dem nächsten Befehl weiter" : refusal) is { } reason) squad.Reasons.Refuse(reason);
    }

    private void Begin(Squad squad, QueuedOrder next)
    {
        const string answer = "Rücken vor.";
        List<Squad> alone = [squad];
        switch (next.Command)
        {
            case MoveCommand { Order: var order }:
                var place = next.Place ?? order.Target;
                squad.Follow(order.FilledWith(squad.Conduct), place, next.Facing);
                _world.Operation?.Resume(squad, order.Target);
                _world.Drones.TeamOf(squad)?.Forget();
                _world.Acknowledge(squad, answer);
                break;
            case AttackCommand { Order: var order } attack:
                Attack(alone, order with { Facing = next.Facing }, (next.Place ?? order.Target) - order.Target, answer, attack.Way);
                break;
            case ActCommand act:
                if (squad.Reasons.WhyUnable(act.Deed) is { } reason) squad.Reasons.Refuse(reason);
                else Act(squad, act);
                break;
            case FortifyCommand when next.Plan is { } plan:
                if ((!_world.Works.IsPlanned(plan) ? NothingToBuild : squad.Reasons.WhyUnable(plan.Kind)) is { } obstacle) squad.Reasons.Refuse(obstacle);
                else
                {
                    squad.LeaveSites();
                    squad.Tactics.Join(plan, next.Own ?? []);
                }
                break;
            // A match that was saved before works were marked out.
            case FortifyCommand build:
                if (squad.Reasons.WhyUnable(build.HasCoveredWay ? WorkKind.Dugout : build.Kind) is { } problem) squad.Reasons.Refuse(problem);
                else
                {
                    squad.LeaveSites();
                    squad.Tactics.Build(build.Kind, [.. build.Path.Select(Clamp)], build.Facing, build.HasCoveredWay, next.Share);
                }
                break;
            case BuildCommand when next.Building is { IsDone: false } building && _world.Operation?.Structures.Contains(building) == true:
                _world.Operation.SendToWork(squad, building);
                break;
        }
    }
}
