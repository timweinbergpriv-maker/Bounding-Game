using System.Collections.Generic;
using System.Linq;
using Bounding.Net;
using Godot;

namespace Bounding.Game;

/// <summary>How the people of a network match are called on the screen, and in which colour they write.</summary>
public static class PlayerNames
{
    /// <summary>The colour of who leads the own side together with this player, as on the rings of his men.</summary>
    public static readonly Color Partner = new("7fc4e8");

    /// <summary>The name he chose, or a plain one if he chose none.</summary>
    public static string Of(Member member, IReadOnlyList<Member> members)
    {
        if (member.Name.Length > 0) return member.Name;
        if (member.IsHost) return Words.Of("Host");
        var number = 1 + members.TakeWhile(other => (other.Side, other.Seat) != (member.Side, member.Seat)).Count();
        return Words.Of($"Spieler {number}");
    }

    /// <summary>The names of a side in a row, or nothing if nobody leads it.</summary>
    public static string OnSide(IReadOnlyList<Member> members, int side) =>
        string.Join(", ", members.Where(member => member.Side == side).Select(member => Of(member, members)));

    /// <summary>White for this player, blue for his own side, the colour of an alarm for the others.</summary>
    public static Color ColourOf(Member member, Member self) =>
        (member.Side, member.Seat) == (self.Side, self.Seat) ? MenuStyle.Light : member.Side == self.Side ? Partner : MenuStyle.Alarm;
}
