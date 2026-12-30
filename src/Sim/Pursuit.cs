using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// Keeps a squad on the enemy it was told to attack: when he moves, so does the place it goes to.
/// How it fights its way there is up to its leader, as with any other order. A machine gun does
/// not close in but goes where it can fire at him.
/// </summary>
internal sealed class Pursuit(World world, Squad squad)
{
    /// <summary>An enemy this close to where the last one was is taken for the same one.</summary>
    internal const float SameEnemyMetres = 25;

    /// <summary>Smaller steps of the enemy are not worth new places for everyone.</summary>
    private const float WorthFollowingMetres = 8;
    private const float ArrivedMetres = 15;
    private const float ClosestFire = 40;
    private const float FarthestFire = 180;
    private const float ClearView = 0.3f;

    private Vector2? _enemy;
    private Vector2 _beside;
    [IfMissing(false)] private bool _keepsOff;

    /// <summary>Begins after the squad was given its order. It then stays as far beside the enemy as it was sent.</summary>
    /// <param name="keepsOff">True for riflemen who are to do as the machine guns do: fire from where they see him.</param>
    public void Begin(Vector2 enemy, bool keepsOff = false) => (_enemy, _beside, _keepsOff) = (enemy, squad.OrderCentre - enemy, keepsOff);

    /// <summary>True for riflemen who were told to fight the enemy they are after by fire and to stay where they can see him.</summary>
    public bool KeepsOff => _enemy is not null && _keepsOff;

    /// <summary>The place of the enemy it is after, or null.</summary>
    public Vector2? Enemy => _enemy;

    public void End() => _enemy = null;

    /// <param name="isFree">False while the squad is in the middle of something that hands out its own places.</param>
    public void Update(bool isFree)
    {
        if (_enemy is not { } last) return;
        if (!squad.HasDestination || squad.Leader is not { } leader)
        {
            End();
            return;
        }
        var now = leader.Knowledge.Contacts
            .Where(contact => contact.Uncertainty <= Balance.Default.Tactics.CertainContact && Vector2.Distance(contact.Position, last) <= SameEnemyMetres)
            .MinBy(contact => Vector2.Distance(contact.Position, last));
        if (now is null)
        {
            // Nobody there any more: the squad stays where it was sent and does not chase the next one who comes by.
            // A badly wounded man who crawls after the others from far away does not keep it from being there.
            if (Vector2.Distance(DrawnMission.CentreOf(squad), squad.OrderCentre) < ArrivedMetres) End();
            return;
        }
        if (!isFree || Vector2.Distance(now.Position, last) < WorthFollowingMetres) return;

        _enemy = now.Position;
        var isGun = _keepsOff || squad.Type.Part() == SquadPart.Support;
        if (isGun && Overlooks(world, squad.Centre, now.Position)) return;
        var centre = isGun ? FirePlace(world, squad, now.Position)
            : world.Map.HouseAt(now.Position) is not null ? now.Position : OnMap(world.Map, now.Position + _beside);
        var facing = Formations.Facing(now.Position - squad.Centre + new Vector2(0.01f, 0));
        squad.Head(centre, facing);
        squad.Assign([.. squad.Fit], centre, facing, squad.Formation);
    }

    /// <summary>A place that overlooks the enemy, behind cover if there is any, and not far to go. Where the squad is now, if that will do.</summary>
    public static Vector2 FirePlace(World world, Squad squad, Vector2 enemy)
    {
        var from = squad.Centre;
        if (Overlooks(world, from, enemy)) return from;
        var here = world.Map.CellOf(squad.Leader?.Position ?? from);
        var back = Formations.Facing(from - enemy + new Vector2(0.01f, 0));
        var best = enemy;
        var most = float.MinValue;
        foreach (var distance in (ReadOnlySpan<int>)[60, 80, 100, 120, 140])
        {
            foreach (var degrees in (ReadOnlySpan<int>)[0, -20, 20, -40, 40, -60, 60])
            {
                var place = enemy + Formations.Direction(back + float.DegreesToRadians(degrees)) * distance;
                if (OnMap(world.Map, place) != place || !world.Places.CanStandAt((int)place.X, (int)place.Y)) continue;
                var cell = world.Map.CellOf(place);
                if (!world.Map.AreConnected(here, cell) || !Overlooks(world, place, enemy)) continue;
                var cover = world.Cover.Protection(cell, enemy - place, Stance.Kneeling) / 100f;
                var points = 2 * world.Exposure.At(place, enemy) + 0.6f * cover - Vector2.Distance(place, from) / 100;
                if (points > most) (best, most) = (place, points);
            }
        }
        // Without such a place the gun goes towards the enemy and opens fire as soon as it sees him.
        return best;
    }

    private static bool Overlooks(World world, Vector2 place, Vector2 enemy) =>
        Vector2.Distance(place, enemy) is >= ClosestFire and <= FarthestFire && world.Exposure.At(place, enemy) >= ClearView;

    public static Vector2 OnMap(GameMap map, Vector2 place) =>
        Vector2.Clamp(place, new Vector2(3, 3), new Vector2(map.Width - 3, map.Depth - 3));
}
