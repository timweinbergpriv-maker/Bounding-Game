using System.Numerics;

namespace Bounding.Sim;

/// <summary>
/// Giving up. A man whose nerve is gone, with an enemy a few steps in front of him, or a little further
/// off if he cannot run, and nobody steady of his own side near, puts his hands up. From then on he takes no part in the fight: nobody shoots at
/// him, and he walks to the rear of the side that took him, where he leaves the match.
/// Until he is there his own side can get him back: a steady man of theirs who reaches him while no steady
/// enemy has him in view frees him. So whoever wants to keep his prisoners keeps a man by them.
/// </summary>
internal static class Captives
{
    /// <summary>An enemy this near who sees him is one he cannot get away from.</summary>
    private const float GiveUpMetres = 12;

    /// <summary>The same for a man who cannot run: pinned, badly wounded, or in a house or a trench he would have to leave across the open.</summary>
    private const float StuckMetres = 25;

    /// <summary>A steady man of his own side this near keeps him in the fight.</summary>
    private const float ComradeMetres = 25;

    /// <summary>This near the rear of his captors he is taken off the field.</summary>
    private const float CustodyMetres = 8;

    /// <summary>A steady man of his own side this near who sees him has got to him.</summary>
    private const float FreeMetres = 12;

    /// <summary>A steady enemy this near who sees him guards him: nobody is freed under his eyes.</summary>
    private const float GuardMetres = 25;

    /// <summary>How much of him a man has to see for either.</summary>
    private const float InView = 0.3f;
    private const float SecondsBetweenTries = 10;
    private const string OnHisWay = "Geht in Gefangenschaft";

    /// <summary>How many men of other sides the player has taken.</summary>
    public static int TakenBy(World world, int player) => world.Soldiers.Count(soldier => soldier.Captor == player);

    /// <summary>Once a second: who has no way out any more gives himself up, and whom his own have reached is free again.</summary>
    public static void Update(World world)
    {
        if (world.Tick % Simulation.TicksPerSecond != 0) return;
        foreach (var soldier in world.Soldiers)
        {
            if (soldier.Condition is { IsCaptive: true, IsAlive: true, IsEvacuated: false })
            {
                if (RescuerOf(world, soldier) is { } rescuer) Free(world, soldier, rescuer);
                continue;
            }
            if (soldier.Condition is not { IsConscious: true, Spirit: Spirit.Broken } || soldier.Vehicle is not null || soldier.IsCarried) continue;
            if (CaptorOf(world, soldier) is { } captor) GiveUp(world, soldier, captor.Squad.Player);
        }
    }

    /// <summary>The nearest enemy on foot who has him in front of his rifle, unless one of his own still stands by him.</summary>
    private static Soldier? CaptorOf(World world, Soldier soldier)
    {
        Soldier? captor = null;
        var isStuck = soldier.Condition.Pressure >= Pressure.Pinned || soldier.Condition.Wound == Wound.Severe || world.IsSheltered(soldier.Position);
        var nearest = isStuck ? StuckMetres : GiveUpMetres;
        foreach (var other in world.Soldiers)
        {
            if (other == soldier || !IsSteady(other)) continue;
            var distance = Vector2.Distance(other.Position, soldier.Position);
            if (other.Squad.Player == soldier.Squad.Player)
            {
                if (distance <= ComradeMetres) return null;
                continue;
            }
            if (distance > nearest || other.Vehicle is not null || other.Knowledge.About(soldier.Id) is not { IsVisible: true }) continue;
            (captor, nearest) = (other, distance);
        }
        return captor;
    }

    /// <summary>True for a prisoner who is still on the field, where his own side can get him back.</summary>
    public static bool IsStillThere(Soldier man) => man.Condition is { IsCaptive: true, IsAlive: true, IsEvacuated: false };

    /// <summary>The nearest steady man of his own side on foot who has got to him, unless a steady enemy watches him.</summary>
    private static Soldier? RescuerOf(World world, Soldier captive)
    {
        Soldier? rescuer = null;
        var nearest = FreeMetres;
        foreach (var other in world.Soldiers)
        {
            if (other == captive || !IsSteady(other) || Perception.IsHidden(other)) continue;
            var isOwn = other.Squad.Player == captive.Squad.Player;
            var distance = Vector2.Distance(other.Position, captive.Position);
            if (distance > (isOwn ? nearest : GuardMetres) || isOwn && other.Vehicle is not null) continue;
            if (Trace.Visibility(world.Map, other.Eyes, captive.Above(captive.TopHeight / 2)) < InView) continue;
            if (!isOwn) return null;
            (rescuer, nearest) = (other, distance);
        }
        return rescuer;
    }

    private static void Free(World world, Soldier captive, Soldier rescuer)
    {
        var captor = captive.Captor;
        captive.Free();
        // Whoever cannot walk lies where he is, and from now on his own medics see to him.
        if (captive.Condition.Wound == Wound.Severe) world.Places.Reserve(captive, captive.Position, storey: captive.Storey);
        if (captive.Squad != rescuer.Squad) captive.Squad.Tactics.Reconsider();
        world.Report(rescuer.Squad, "Eigenen Mann befreit.");
        world.Events.Add(new NewsEvent(captive.Squad.Player, News.Freed, captive.Position));
        world.Events.Add(new NewsEvent(captor, News.CaptiveLost, captive.Position));
    }

    private static bool IsSteady(Soldier man) =>
        man.Condition is { IsConscious: true, Spirit: not Spirit.Broken, Wound: < Wound.Severe, Pressure: < Pressure.Paralysed } && !man.IsCarried;

    /// <summary>He puts his hands up and is from now on in the hands of that player.</summary>
    public static void GiveUp(World world, Soldier soldier, int captor)
    {
        var wasLeader = soldier == soldier.Squad.Leader;
        soldier.GiveUp(captor);
        world.Places.Release(soldier);
        // His own take it as they take a man wounded, and whoever sees it from the other side takes heart.
        foreach (var other in world.Soldiers)
        {
            if (other == soldier || !other.Condition.IsConscious) continue;
            if (other.Squad.Player != soldier.Squad.Player)
            {
                if (other.Knowledge.About(soldier.Id) is { IsVisible: true }) other.Condition.ChangeMorale(Balance.Default.Morale.EnemyDown);
            }
            else if (other.Squad == soldier.Squad)
            {
                other.Condition.ChangeMorale(wasLeader ? Balance.Default.Morale.LeaderLost : Balance.Default.Morale.ComradeWounded);
            }
        }
        soldier.Squad.LosesLeader(soldier);
        soldier.Squad.Tactics.Reconsider();
        world.Events.Add(new NewsEvent(soldier.Squad.Player, News.GaveUp, soldier.Position));
        world.Events.Add(new NewsEvent(captor, News.Captured, soldier.Position));
    }

    /// <summary>
    /// What a captive does instead of thinking: he sets out for where his captors collect their prisoners,
    /// their base or where they came onto the map, and is gone there.
    /// </summary>
    public static void Lead(World world, Soldier captive)
    {
        // Badly wounded he cannot walk: he stays where he lies.
        if (captive.Condition.Wound == Wound.Severe) return;
        var home = world.Operation?.Sides.FirstOrDefault(side => side.Player == captive.Captor) is { HasBase: true } side ? side.Base : null;
        var rear = home is null ? Armies.Start(world.Map, captive.Captor) : new Vector2(home.X + home.Width / 2f, home.Z + home.Depth / 2f);
        if ((home?.DistanceTo(captive.Position) ?? Vector2.Distance(captive.Position, rear)) <= CustodyMetres)
        {
            world.Places.Release(captive);
            captive.Evacuate();
            return;
        }
        // A way that does not open yet is tried again after a while: until then he stands where he is.
        if (captive.Action is null && (world.Tick + captive.Id) % World.Ticks(SecondsBetweenTries) == 0)
        {
            world.Places.Reserve(captive, rear);
            captive.Begin(new MoveAction(world, ActionKind.FallBack, Approach.Careful, Formations.Facing(rear - captive.Position + new Vector2(0.01f, 0)), OnHisWay));
        }
    }
}
