using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// Hold a line: the squads take their stretches side by side and look to the front, the
/// machine guns where they see furthest. Squads that do not fit wait behind the middle and move
/// up when one in front is spent. With fewer squads the others close the gap.
/// </summary>
internal sealed class LineMission(World world, int player, int key) : DrawnMission(world, player, key)
{
    private const float FrontagePerSquad = 28;
    private const float NarrowestSquad = 6;
    private const float ReserveDepth = 30;
    private const float Crowding = 1.15f;
    private const float AidDepth = 25;
    private const int MostSquads = 8;

    private bool _hasFront;
    private int _plannedFor = -1;

    public override MissionKind Kind => MissionKind.HoldLine;
    public override Vector2 Anchor => At(Length / 2).Place;
    protected override int WantedFighters => Math.Clamp((int)MathF.Ceiling(Length / FrontagePerSquad), 1, MostSquads);

    private float Length => LengthOf(Points);

    protected override float DistanceTo(Vector2 place) => Vector2.Distance(place, At(Along(place)).Place);

    public static float LengthOf(Vector2[] points)
    {
        var length = 0f;
        for (var i = 1; i < points.Length; i++) length += Vector2.Distance(points[i - 1], points[i]);
        return length;
    }

    protected override void Reshape(float radius, float? facing)
    {
        Radius = 0;
        var along = Points[^1] - Points[0];
        if (along.Length() < 1) along = Points[1] - Points[0];
        var normal = Vector2.Normalize(new Vector2(-along.Y, along.X) + new Vector2(0, 0.0001f));
        // Asked for, as it was, towards the enemy, or else away from where the own squads are.
        var middle = Anchor;
        var wanted = facing is { } asked ? Formations.Direction(asked)
            : _hasFront ? Formations.Direction(Facing)
            : Formations.Direction(TowardsEnemy(middle, Formations.Facing(middle - OwnSide() + new Vector2(0.01f, 0))));
        Facing = Formations.Facing(Vector2.Dot(normal, wanted) >= 0 ? normal : -normal);
        _hasFront = true;
    }

    protected override void Plan()
    {
        var fighters = Assignments.Where(assignment => IsFighter(assignment) && IsEffective(assignment.Squad)).ToList();
        // The line is laid out anew only when the marking or the squads that can hold it change.
        var fingerprint = Revision;
        foreach (var assignment in fighters) fingerprint = fingerprint * 31 + assignment.Squad.Id + 1;
        if (fingerprint != _plannedFor)
        {
            _plannedFor = fingerprint;
            Distribute(fighters);
        }
        foreach (var assignment in fighters)
            Send(assignment, assignment.Place, assignment.Facing, assignment.Role == MissionRole.Reserve ? Formation.Wedge : Formation.Line);
        foreach (var assignment in Assignments)
            if (IsFighter(assignment) && !fighters.Contains(assignment)) assignment.Role = MissionRole.Reserve;

        var (behind, front) = BehindTheWounded();
        PlaceAid(behind, front);
        Status = Describe(fighters);
    }

    private void Distribute(List<Assignment> fighters)
    {
        if (fighters.Count == 0) return;
        var length = Length;
        var values = Balance.Default.Formations;
        float Width(Assignment assignment) =>
            MathF.Max(NarrowestSquad, (assignment.Squad.Fit.Count() - 1) * values.LineSpacing) + values.SquadGap;

        // The machine guns hold the line first, then whoever is nearest. The rest waits behind it.
        var holders = new List<Assignment>();
        var reserve = new List<Assignment>();
        var used = 0f;
        foreach (var assignment in fighters.OrderBy(a => a.Squad.Type == SquadType.MachineGun ? 0 : 1)
            .ThenBy(a => DistanceTo(CentreOf(a.Squad))).ThenBy(a => a.Squad.Id))
        {
            // A little too close together is better than a squad left out.
            if (holders.Count > 0 && used + Width(assignment) > length * Crowding)
            {
                reserve.Add(assignment);
                continue;
            }
            holders.Add(assignment);
            used += Width(assignment);
        }

        // Side by side as they stand now, so that nobody has to cross another on the way.
        holders = [.. holders.OrderBy(a => Along(CentreOf(a.Squad))).ThenBy(a => a.Squad.Id)];
        GiveGunsTheView(holders);

        var slack = MathF.Max(0, length - used) / holders.Count;
        var squeeze = MathF.Min(1, length / used);
        var from = 0f;
        foreach (var assignment in holders)
        {
            var stretch = Width(assignment) * squeeze + slack;
            var (place, tangent) = At(MathF.Min(length, from + stretch / 2));
            assignment.Role = MissionRole.Hold;
            (assignment.Place, assignment.Facing) = (place, Front(tangent));
            from += stretch;
        }

        if (reserve.Count == 0) return;
        var (middle, across) = At(length / 2);
        var facing = Front(across);
        var places = Formations.Spread(Formation.Wedge,
            reserve.Select(a => new SquadPlace(a.Squad.Id, CentreOf(a.Squad), a.Squad.Fit.Count())),
            OnMap(middle - Formations.Direction(facing) * ReserveDepth), facing);
        foreach (var assignment in reserve)
        {
            assignment.Role = MissionRole.Reserve;
            (assignment.Place, assignment.Facing) = (places.First(place => place.Id == assignment.Squad.Id).Centre, facing);
        }
    }

    /// <summary>Every machine gun changes places with the squad on the stretch that overlooks the most ground.</summary>
    private void GiveGunsTheView(List<Assignment> holders)
    {
        if (holders.Count < 2 || !holders.Any(a => a.Squad.Type == SquadType.MachineGun)) return;
        var length = Length;
        var views = new float[holders.Count];
        for (var i = 0; i < views.Length; i++) views[i] = ViewFrom(At(length * (i + 0.5f) / views.Length));

        var taken = new bool[holders.Count];
        foreach (var gun in holders.Where(a => a.Squad.Type == SquadType.MachineGun).OrderBy(a => a.Squad.Id).ToList())
        {
            var best = -1;
            for (var i = 0; i < views.Length; i++)
                if (!taken[i] && (best < 0 || views[i] > views[best] + 0.001f)) best = i;
            if (best < 0) break;
            taken[best] = true;
            var now = holders.IndexOf(gun);
            (holders[now], holders[best]) = (holders[best], holders[now]);
        }
    }

    /// <summary>How much of the ground in front of a place can be seen from it, from 0 to 1.</summary>
    private float ViewFrom((Vector2 Place, Vector2 Tangent) stretch)
    {
        var facing = Front(stretch.Tangent);
        var sum = 0f;
        var count = 0;
        foreach (var degrees in (ReadOnlySpan<int>)[-30, 0, 30])
        {
            foreach (var distance in (ReadOnlySpan<int>)[50, 90, 130])
            {
                var probe = stretch.Place + Formations.Direction(facing + float.DegreesToRadians(degrees)) * distance;
                if (probe.X < 0 || probe.Y < 0 || probe.X >= World.Map.Width || probe.Y >= World.Map.Depth) continue;
                sum += World.Exposure.At(probe, [stretch.Place]);
                count++;
            }
        }
        return count == 0 ? 0 : sum / count;
    }

    /// <summary>A place behind the stretch where most men lie wounded, otherwise behind the middle.</summary>
    private (Vector2 Place, float Facing) BehindTheWounded()
    {
        var sum = Vector2.Zero;
        var down = 0;
        foreach (var assignment in Assignments)
        {
            foreach (var man in assignment.Squad.Members)
            {
                if (man.Condition is not { IsConscious: false, IsAlive: true, IsBleeding: true }) continue;
                sum += man.Position;
                down++;
            }
        }
        var (place, tangent) = At(down == 0 ? Length / 2 : Along(sum / down));
        var facing = Front(tangent);
        return (OnMap(place - Formations.Direction(facing) * AidDepth), facing);
    }

    private string Describe(List<Assignment> fighters)
    {
        var holders = fighters.Where(assignment => assignment.Role == MissionRole.Hold).ToList();
        if (holders.Count == 0) return "Kein Trupp ist mehr einsatzfähig";
        var pressed = holders.Count(assignment => IsPressed(assignment.Squad));
        if (pressed * 2 >= holders.Count) return "Linie unter Druck";
        if (holders.Any(assignment => assignment.Squad.IsInCombat)) return "Im Gefecht";
        if (holders.Any(assignment => !IsInPlace(assignment))) return "Auf dem Weg zur Linie";
        return Length > holders.Count * 2 * FrontagePerSquad ? "Linie steht, ist aber dünn besetzt" : "Linie steht";
    }

    /// <summary>The direction across the line that points to the front.</summary>
    private float Front(Vector2 tangent)
    {
        var normal = new Vector2(-tangent.Y, tangent.X);
        return Formations.Facing(Vector2.Dot(normal, Formations.Direction(Facing)) >= 0 ? normal : -normal);
    }

    /// <summary>The place that many metres along the line, and the direction of the line there.</summary>
    private (Vector2 Place, Vector2 Tangent) At(float metres)
    {
        var points = Points;
        for (var i = 1; i < points.Length; i++)
        {
            var stretch = Vector2.Distance(points[i - 1], points[i]);
            if (stretch < 0.001f) continue;
            if (metres <= stretch || i == points.Length - 1)
            {
                var tangent = (points[i] - points[i - 1]) / stretch;
                return (points[i - 1] + tangent * Math.Clamp(metres, 0, stretch), tangent);
            }
            metres -= stretch;
        }
        return (points[0], Vector2.UnitX);
    }

    /// <summary>How far along the line the point of it lies that is nearest to a place.</summary>
    private float Along(Vector2 place)
    {
        var points = Points;
        float best = 0, least = float.MaxValue, before = 0;
        for (var i = 1; i < points.Length; i++)
        {
            var stretch = points[i] - points[i - 1];
            var length = stretch.Length();
            if (length < 0.001f) continue;
            var share = Math.Clamp(Vector2.Dot(place - points[i - 1], stretch) / (length * length), 0, 1);
            var distance = Vector2.Distance(place, points[i - 1] + stretch * share);
            if (distance < least) (least, best) = (distance, before + share * length);
            before += length;
        }
        return best;
    }
}
