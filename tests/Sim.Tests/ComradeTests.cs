using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>What one man does for the man next to him without being told, whichever squad that one is from.</summary>
public class ComradeTests
{
    private static readonly Vector2 Place = new(88, 30);

    /// <summary>
    /// A man who has ended up far from his own squad, on open ground, and another squad of his
    /// side: right beside him, or as far away as his own.
    /// </summary>
    private static Simulation TwoSquads(out Soldier man, out Squad others, bool isBeside = true)
    {
        var simulation = new Simulation(new GameMap(120, 60), 3);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(20, 20), 0);
        others = simulation.AddSquad(0, SquadType.Rifle, isBeside ? Place + new Vector2(8, 0) : new(20, 40), 0);
        man = squad.Members[^1];
        man.Position = Place;
        man.Receive(Place, 0);
        return simulation;
    }

    private static List<(int Soldier, string Text)> Run(Simulation simulation, float seconds, Func<bool>? until = null)
    {
        var said = new List<(int, string)>();
        for (var i = 0; i < seconds * Simulation.TicksPerSecond && until?.Invoke() != true; i++)
        {
            simulation.Step();
            said.AddRange(simulation.TakeSnapshot(0).Events.OfType<CallEvent>().Select(call => (call.SoldierId, call.Text)));
        }
        return said;
    }

    [Fact]
    public void The_nearest_free_man_stops_the_bleeding_of_one_from_another_squad()
    {
        var simulation = TwoSquads(out var victim, out var others);
        simulation.World.Combat.Strike(victim, Wound.Critical);
        Assert.True(victim.Condition is { IsConscious: false, IsBleeding: true });

        var said = Run(simulation, 60, () => !victim.Condition.IsBleeding);

        Assert.True(victim.Condition is { IsAlive: true, IsBleeding: false }, "Nobody stopped the bleeding.");
        var helper = Assert.Single(said, call => call.Text == "Ich hole ihn!").Soldier;
        Assert.Same(others, simulation.Soldiers[helper].Squad);
        // One goes. The others stay where they are.
        Assert.All(others.Members.Where(man => man.Id != helper), man => Assert.True(Vector2.Distance(man.Position, victim.Position) > 2));
    }

    [Fact]
    public void Nobody_goes_on_his_own_to_a_man_who_lies_in_view_of_the_enemy()
    {
        var simulation = TwoSquads(out var victim, out var others);
        // The enemy stands in the open and looks at the place. Nobody shoots, so that only the rule counts.
        var enemy = simulation.AddSquad(1, SquadType.Rifle, new(100, 30), MathF.PI);
        simulation.Submit(1, new ConductCommand([enemy.Id], Freedom: Freedom.Tight, FireRule: FireRule.Hold));
        simulation.Submit(0, new ConductCommand([others.Id], Freedom: Freedom.Tight, FireRule: FireRule.Hold));
        Run(simulation, 60, () => others.Fit.All(man => man.Knowledge.Contacts.Count > 0));
        Assert.All(others.Fit, man => Assert.NotEmpty(man.Knowledge.Contacts));
        simulation.World.Combat.Strike(victim, Wound.Critical);

        Run(simulation, 20, () => simulation.Soldiers.Any(man => man.Duty?.Patient == victim));

        Assert.DoesNotContain(simulation.Soldiers, man => man.Duty?.Patient == victim);
    }

    [Fact]
    public void A_steady_man_talks_to_the_one_next_to_him_who_has_lost_his_nerve()
    {
        var simulation = TwoSquads(out var shaken, out var others);
        shaken.Condition.ChangeMorale(-60);
        Assert.Equal(Spirit.Broken, shaken.Condition.Spirit);
        var before = shaken.Condition.Morale;

        var said = Run(simulation, 3);

        var speaker = Assert.Single(said, call => call.Text == "Bleib bei mir!").Soldier;
        Assert.Same(others, simulation.Soldiers[speaker].Squad);
        // In three seconds nothing else gives a man his nerve back.
        Assert.True(shaken.Condition.Morale >= before + 4, $"Morale went from {before} to {shaken.Condition.Morale}.");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Beside_men_of_another_squad_a_man_far_from_his_own_does_not_feel_alone(bool isBeside)
    {
        var simulation = TwoSquads(out var last, out _, isBeside);
        var before = last.Condition.Morale;

        // Bullets keep coming near him for a while, too few to pin him down.
        for (var second = 0; second < 30; second++)
        {
            last.Condition.Suppress(1, fromFlank: false);
            Run(simulation, 1);
        }

        Assert.True(Vector2.Distance(last.Position, Place) < 3, "He did not stay where he was.");
        if (isBeside) Assert.True(last.Condition.Morale >= before - 1, $"Morale went from {before} to {last.Condition.Morale}.");
        else Assert.True(last.Condition.Morale < before - 5, $"Morale went from {before} to {last.Condition.Morale}.");
    }

    [Fact]
    public void A_man_on_his_last_magazine_calls_and_the_man_next_to_him_throws_one_over()
    {
        var simulation = new Simulation(new GameMap(120, 60), 3);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(30, 30), 0);
        var man = squad.Members.First(member => member != squad.Leader && member.Weapon.Type == WeaponType.Rifle);
        man.Weapon.SpareMagazines = 0;
        var all = squad.Members.Where(member => member.Weapon.Type == WeaponType.Rifle).Sum(member => member.Weapon.SpareMagazines);

        var said = Run(simulation, 15, () => man.Weapon.SpareMagazines > 0);

        Assert.Equal(1, man.Weapon.SpareMagazines);
        Assert.Equal(all, squad.Members.Where(member => member.Weapon.Type == WeaponType.Rifle).Sum(member => member.Weapon.SpareMagazines));
        Assert.Contains(said, call => call.Text == "Munition!" && call.Soldier == man.Id);
        // One answers, not everybody who heard him.
        Assert.Single(said, call => call.Text == "Magazin kommt!");
    }

    [Fact]
    public void When_it_is_quiet_a_man_who_is_short_takes_the_magazines_of_one_who_is_down()
    {
        var simulation = new Simulation(new GameMap(120, 60), 3);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(30, 30), 0);
        var rifles = squad.Members.Where(member => member.Weapon.Type == WeaponType.Rifle).ToList();
        var fallen = rifles[^1];
        fallen.Position = new(38, 36);
        simulation.World.Combat.Strike(fallen, Wound.Dead);
        // Nobody has one to spare, so nobody can simply be asked.
        foreach (var member in rifles.Where(member => member != fallen)) member.Weapon.SpareMagazines = 1;
        var had = fallen.Weapon.SpareMagazines;
        Assert.True(had > 0);
        var all = rifles.Sum(member => member.Weapon.SpareMagazines);

        Run(simulation, 60, () => fallen.Weapon.SpareMagazines == 0);

        Assert.Equal(0, fallen.Weapon.SpareMagazines);
        Assert.Equal(all, rifles.Sum(member => member.Weapon.SpareMagazines));
        Assert.Contains(rifles, member => member != fallen && member.Weapon.SpareMagazines > 1);
    }
}
