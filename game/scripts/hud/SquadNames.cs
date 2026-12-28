using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Bounding.Sim;

namespace Bounding.Game;

/// <summary>The names of the own squads on the radio, also of those that join in the course of a match.</summary>
public sealed class SquadNames(IGameSession session)
{
    private IReadOnlyDictionary<int, string> _names = CallSigns.Of(session.Current, session.Player);

    public string this[int squad] => TryGetValue(squad, out var name) ? name : "";

    public bool TryGetValue(int squad, [MaybeNullWhen(false)] out string name)
    {
        // A squad that is not known yet has come since the names were last looked up.
        if (!_names.ContainsKey(squad)) _names = CallSigns.Of(session.Current, session.Player);
        return _names.TryGetValue(squad, out name);
    }
}
