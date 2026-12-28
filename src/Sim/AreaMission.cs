using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// Secure an area or take an objective. Both end the same way, with the squads guarding the
/// place to all sides. The way there differs: into an area the squads simply move, and only an
/// enemy found inside it is attacked. An objective is attacked in any case, because the player
/// says that there is something to take.
/// </summary>
internal sealed class AreaMission(World world, int player, int key, MissionKind kind) : DrawnMission(world, player, key)
{
    private const float RingShare = 0.7f;
    private const float SmallestRing = 6;
    private const float FrontagePerSquad = 26;
    private const float InsideMargin = 5;
    private const float PocketRadius = 10;
    private const float ContactRange = 250;
    private const int SquadsToAttack = 3;
    private const int ManyEnemies = 5;

    private AttackPlan? _attack;
    private bool _isTaken;
    private int _plannedFor = -1;

    public override MissionKind Kind => kind;
    public override Vector2 Anchor => Points[0];

    protected override int WantedFighters => kind == MissionKind.Attack
        ? SquadsToAttack + (Known().Count(contact => Vector2.Distance(contact.Position, Anchor) < Radius + 40) >= ManyEnemies ? 1 : 0)
        : Math.Clamp((int)MathF.Round(MathF.Tau * Ring / FrontagePerSquad), 2, 6);

    protected override float DistanceTo(Vector2 place) => MathF.Max(0, Vector2.Distance(place, Anchor) - Radius);

    /// <summary>The squads stand on a circle inside the area, so that they see beyond its edge.</summary>
    private float Ring => MathF.Max(SmallestRing, Radius * RingShare);

    private bool IsAttack => kind == MissionKind.Attack && !_isTaken;

    protected override void Reshape(float radius, float? facing)
    {
        Radius = kind == MissionKind.Attack
            ? Math.Clamp(radius <= 0 ? 12 : radius, 6, 40)
            : Math.Clamp(radius <= 0 ? 25 : radius, 10, 80);
        var centre = Anchor;
        Facing = facing ?? TowardsEnemy(centre, Formations.Facing(centre - OwnSide() + new Vector2(0.01f, 0)));
        _attack = null;
        _isTaken = false;
        _plannedFor = -1;
    }

    protected override void Plan()
    {
        var fighters = Assignments.Where(assignment => IsFighter(assignment) && IsEffective(assignment.Squad)).ToList();
        var centre = Anchor;
        var known = Known();

        if (_attack is null)
        {
            var inside = known.Where(contact => IsFresh(contact) && Vector2.Distance(contact.Position, centre) <= Radius + InsideMargin).ToList();
            if (IsAttack) _attack = new AttackPlan(this, centre, Radius);
            else if (inside.Count > 0 && fighters.Count > 0)
            {
                // Somebody is in there: he is thrown out before anyone settles down.
                var own = Middle(fighters);
                var nearest = inside.MinBy(contact => Vector2.Distance(contact.Position, own))!;
                _attack = new AttackPlan(this, nearest.Position, PocketRadius);
            }
        }
        if (_attack is not null)
        {
            Status = _attack.Update(fighters, known);
            if (_attack.Stage != AttackStage.Done) return;
            _attack = null;
            _isTaken = true;
            _plannedFor = -1;
        }

        var fingerprint = Revision;
        foreach (var assignment in fighters) fingerprint = fingerprint * 31 + assignment.Squad.Id + 1;
        var threat = known.Count == 0 ? Facing
            : Formations.Facing(known.Where(contact => Vector2.Distance(contact.Position, centre) < ContactRange)
                .Aggregate(Vector2.Zero, (sum, contact) => sum + contact.Position - centre) + Formations.Direction(Facing) * 0.01f);
        if (fingerprint != _plannedFor)
        {
            _plannedFor = fingerprint;
            Surround(fighters, threat);
        }
        foreach (var assignment in fighters)
            Send(assignment, assignment.Place, assignment.Facing, assignment.Role == MissionRole.Reserve ? Formation.Wedge : Formation.Line);
        foreach (var assignment in Assignments)
            if (IsFighter(assignment) && !fighters.Contains(assignment)) assignment.Role = MissionRole.Reserve;
        PlaceAid(centre, threat);
        Status = Describe(fighters);
    }

    /// <summary>Places the squads evenly round the middle, the first towards the enemy.</summary>
    private void Surround(List<Assignment> fighters, float threat)
    {
        if (fighters.Count == 0) return;
        var centre = Anchor;
        var ring = Ring;
        var room = Math.Max(1, (int)(MathF.Tau * ring / FrontagePerSquad));
        var ordered = fighters.OrderBy(a => a.Squad.Type == SquadType.MachineGun ? 0 : 1)
            .ThenBy(a => Vector2.Distance(CentreOf(a.Squad), centre)).ThenBy(a => a.Squad.Id).ToList();
        var holders = ordered.Take(room).ToList();

        // Whoever finds no room on the circle waits in the middle, side by side.
        var reserve = ordered.Skip(room).ToList();
        var waiting = Formations.Spread(Formation.Wedge,
            reserve.Select(a => new SquadPlace(a.Squad.Id, CentreOf(a.Squad), a.Squad.Fit.Count())), centre, threat);
        foreach (var assignment in reserve)
        {
            assignment.Role = MissionRole.Reserve;
            (assignment.Place, assignment.Facing) = (OnMap(waiting.First(place => place.Id == assignment.Squad.Id).Centre), threat);
        }
        if (holders.Count == 1)
        {
            holders[0].Role = MissionRole.Hold;
            (holders[0].Place, holders[0].Facing) = (centre, threat);
            return;
        }

        var taken = new bool[holders.Count];
        for (var i = 0; i < holders.Count; i++)
        {
            var assignment = holders[i];
            // The first machine gun looks at the enemy. Everyone else takes the nearest place that is left.
            var best = -1;
            if (i > 0 || assignment.Squad.Type != SquadType.MachineGun)
            {
                for (var slot = 0; slot < holders.Count; slot++)
                {
                    if (taken[slot]) continue;
                    if (best < 0 || Vector2.Distance(CentreOf(assignment.Squad), Slot(slot)) < Vector2.Distance(CentreOf(assignment.Squad), Slot(best))) best = slot;
                }
            }
            else best = 0;
            taken[best] = true;
            assignment.Role = MissionRole.Hold;
            (assignment.Place, assignment.Facing) = (OnMap(Slot(best)), threat + best * MathF.Tau / holders.Count);
        }

        Vector2 Slot(int number) => centre + Formations.Direction(threat + number * MathF.Tau / holders.Count) * ring;
    }

    private string Describe(List<Assignment> fighters)
    {
        var holders = fighters.Where(assignment => assignment.Role == MissionRole.Hold).ToList();
        if (holders.Count == 0) return "Kein Trupp ist mehr einsatzfähig";
        var pressed = holders.Count(assignment => IsPressed(assignment.Squad));
        if (pressed * 2 >= holders.Count) return kind == MissionKind.Attack ? "Ziel unter Druck" : "Bereich unter Druck";
        if (holders.Any(assignment => assignment.Squad.IsInCombat)) return "Im Gefecht";
        var isSettled = holders.All(IsInPlace);
        if (kind == MissionKind.Attack) return isSettled ? "Ziel genommen" : "Ziel genommen, wird gesichert";
        return isSettled ? "Bereich gesichert" : "Auf dem Weg in den Bereich";
    }
}
