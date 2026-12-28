using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>The marksman team: it sees and hits farther than others, and is no match for a squad close by.</summary>
public class MarksmanTests
{
    private const int Runs = 60;

    /// <summary>Losses of a squad of riflemen that lies in the open so many metres away, and of the two men who fire at it.</summary>
    private static (float Enemy, float Own) Fight(SquadType type, float distance, float seconds)
    {
        int enemies = 0, own = 0, men = 0;
        Parallel.For(1, Runs + 1, seed =>
        {
            var map = new GameMap(500, 80);
            for (var z = 20; z < 60; z++) map.Set(52, z, Terrain.LowWall);
            var simulation = new Simulation(map, (uint)seed);
            var squad = simulation.AddSquad(0, type, new(50, 40), 0);
            var enemy = simulation.AddSquad(1, SquadType.Rifle, new(50 + distance, 40), MathF.PI);
            // As many men as a team of marksmen has.
            foreach (var man in squad.Members.Skip(2).ToList()) simulation.World.Combat.Strike(man, Wound.Dead);
            for (var i = 0; i < seconds * Simulation.TicksPerSecond; i++) simulation.Step();
            Interlocked.Add(ref enemies, enemy.Members.Count(man => !man.Condition.IsConscious));
            Interlocked.Add(ref own, squad.Members.Take(2).Count(man => !man.Condition.IsConscious));
            Interlocked.Add(ref men, enemy.Members.Count);
        });
        return ((float)enemies / men, own / (2f * Runs));
    }

    [Fact]
    public void Far_away_two_marksmen_do_what_two_riflemen_cannot()
    {
        var marksmen = Fight(SquadType.Marksman, 300, 120);
        var riflemen = Fight(SquadType.Rifle, 300, 120);
        Assert.True(marksmen.Enemy > riflemen.Enemy + 0.1f, $"Gegner: {marksmen.Enemy:P0} statt {riflemen.Enemy:P0}, eigene {marksmen.Own:P0}");
        Assert.True(marksmen.Own < 0.3f, $"Eigene: {marksmen.Own:P0}");
    }

    [Fact]
    public void Close_by_a_squad_beats_them()
    {
        var marksmen = Fight(SquadType.Marksman, 60, 120);
        Assert.True(marksmen.Own > 0.4f, $"Eigene: {marksmen.Own:P0}, Gegner: {marksmen.Enemy:P0}");
    }
}
