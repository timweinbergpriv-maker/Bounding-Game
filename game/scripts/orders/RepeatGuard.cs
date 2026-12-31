using System;
using System.Linq;
using System.Numerics;
using Bounding.Sim;

namespace Bounding.Game;

/// <summary>
/// Notices when the player gives the very order again that he has just given, because he has not seen yet that it was
/// taken. A second click that says something new, such as the one that makes the squad run, is not a repeat.
/// </summary>
/// <remarks>Free of the engine, so that the tests can use it.</remarks>
public sealed class RepeatGuard
{
    /// <summary>So long after the last click the same order means nothing new, in seconds of the player.</summary>
    public const double Seconds = 1;

    /// <summary>Nobody hits the same spot twice to the centimetre.</summary>
    private const float SamePlace = 2;

    private (Command Command, double Time)? _last;

    /// <summary>True when the order need not be sent. Clicking on and on does not change that.</summary>
    public bool IsRepeat(Command command, double now)
    {
        if (_last is { } last && now - last.Time < Seconds && IsSame(last.Command, command))
        {
            _last = (last.Command, now);
            return true;
        }
        _last = (command, now);
        return false;
    }

    /// <summary>Only for orders that change nothing when they come twice. Two grenades or two new squads may well be meant.</summary>
    private static bool IsSame(Command before, Command now)
    {
        if (!before.SquadIds.Order().SequenceEqual(now.SquadIds.Order())) return false;
        return (before, now) switch
        {
            (StopCommand, StopCommand) => true,
            (MoveCommand a, MoveCommand b) => IsSame(a.Order, b.Order),
            (AttackCommand a, AttackCommand b) => a.Way == b.Way && IsSame(a.Order, b.Order),
            (ActCommand a, ActCommand b) => a.Deed == b.Deed && IsNear(a.Target, b.Target)
                && a.Deed is Deed.Storm or Deed.Recover or Deed.BreakAway or Deed.Board or Deed.Dismount or Deed.Clear or Deed.Entrench or Deed.Demolish or Deed.Mend or Deed.Suppress,
            (BuildCommand a, BuildCommand b) => a.Kind == b.Kind && a.IsTurned == b.IsTurned && IsNear(a.Position, b.Position),
            (FortifyCommand a, FortifyCommand b) => IsNear(a.From, b.From) && IsNear(a.To, b.To)
                && a.Kind == b.Kind && a.Facing == b.Facing && a.HasCoveredWay == b.HasCoveredWay && a.Joins == b.Joins
                && (a.Bends ?? []).SequenceEqual(b.Bends ?? []),
            (JoinMissionCommand a, JoinMissionCommand b) => a.Key == b.Key,
            (QueueCommand a, QueueCommand b) => IsSame(a.Next, b.Next),
            _ => false,
        };
    }

    /// <summary>A click that leaves the pace open does not slow down those who have just been told to run there.</summary>
    private static bool IsSame(Order before, Order now) =>
        IsNear(before.Target, now.Target) && now with { Target = before.Target, Approach = now.Approach ?? before.Approach } == before;

    private static bool IsNear(Vector2 a, Vector2 b) => Vector2.Distance(a, b) < SamePlace;
}
