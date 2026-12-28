using System.Numerics;
using Bounding.Sim;
using Bounding.Tests.Lab;

namespace Bounding.Tests;

/// <summary>All-round security: a squad at a halt is not surprised from behind.</summary>
public class SecurityTests
{
    private static float Apart(float a, float b) => MathF.Abs(MathF.IEEERemainder(a - b, MathF.Tau));

    private static Squad Halted(SquadType type, float front, Formation formation = Formation.Wedge)
    {
        var simulation = new Simulation(new GameMap(80, 80), 1);
        var squad = simulation.AddSquad(0, type, new(40, 40), front);
        simulation.Submit(0, new MoveCommand([squad.Id], new Order(new(44, 40), front, formation)));
        for (var i = 0; i < 20 * Simulation.TicksPerSecond; i++) simulation.Step();
        return squad;
    }

    [Theory]
    [InlineData(Formation.Line, 0f)]
    [InlineData(Formation.Wedge, 2.2f)]
    [InlineData(Formation.Column, -1f)]
    public void A_halted_rifle_squad_watches_all_round_and_mostly_to_the_front(Formation formation, float front)
    {
        var squad = Halted(SquadType.Rifle, front, formation);

        // Whichever way an enemy comes from, somebody has him well within his field of view.
        for (var step = 0; step < 16; step++)
        {
            var direction = step * MathF.Tau / 16;
            Assert.Contains(squad.Members, m => Apart(m.Facing, direction) <= float.DegreesToRadians(60));
        }
        Assert.True(squad.Members.Count(m => Apart(m.Facing, front) <= float.DegreesToRadians(35)) >= squad.Members.Count / 2);
        Assert.Equal(1, squad.Members.Count(m => Apart(m.Facing, front + MathF.PI) < 0.1f));
        Assert.True(Apart(squad.Leader!.Facing, front) < MathF.PI / 2);
    }

    [Fact]
    public void A_machine_gun_team_keeps_the_gun_to_the_front()
    {
        var squad = Halted(SquadType.MachineGun, 0);

        var gunner = squad.Members.Single(m => m.Weapon.Type == WeaponType.MachineGun);
        Assert.True(Apart(gunner.Facing, 0) <= float.DegreesToRadians(75) + 0.05f);
        Assert.Contains(squad.Members, m => Apart(m.Facing, 0) < 0.1f);
    }

    [Fact]
    public void With_an_enemy_known_everyone_turns_to_him()
    {
        var simulation = new Simulation(new GameMap(160, 60), 2);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(30, 30), 0);
        simulation.AddSquad(1, SquadType.Rifle, new(110, 30), MathF.PI);
        for (var i = 0; i < 25 * Simulation.TicksPerSecond; i++) simulation.Step();

        // Whoever drags a wounded man away looks where he goes.
        Assert.All(squad.Fit.Where(m => m.Knowledge.Contacts.Count > 0 && m.Action is not RescueAction), m => Assert.True(Apart(m.Facing, 0) < MathF.PI / 2));
    }

    [Fact]
    public void A_squad_that_walks_past_behind_a_halted_one_is_noticed_early()
    {
        const int runs = 40;
        var logs = new BattleLog[runs];
        Parallel.For(0, runs, i => logs[i] = Scenarios.PassingBehind((uint)i + 1).Play());

        Assert.All(logs, log => Assert.True(log.FirstKnown[0] >= 0));
        var metres = logs.Average(log => log.KnownAtMetres[0]);
        // Where the enemy never got close in plain view, there was nothing to miss.
        var unaware = logs.Sum(l => l.Unaware[0]) / MathF.Max(1, logs.Sum(l => l.NearEnemy[0]));
        Assert.True(metres > 20, $"They were noticed at {metres:0} m on average.");
        Assert.True(unaware < 0.1f, $"With an enemy close by in plain view, the men knew nothing of him for {unaware:P0} of the time.");
    }
}
