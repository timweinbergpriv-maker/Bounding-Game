using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>Dugouts and trenches: what a roof keeps away, who goes under it and when he comes out again.</summary>
public class DugoutTests
{
    private static void Run(Simulation simulation, float seconds)
    {
        for (var i = 0; i < seconds * Simulation.TicksPerSecond; i++) simulation.Step();
    }

    /// <summary>A trench from north to south at x = 60, with a roof over the given rows.</summary>
    private static void Dig(Simulation simulation, int player, int from, int to, int roofFrom = 0, int roofTo = -1)
    {
        for (var z = from; z <= to; z++)
            simulation.World.Works.Raise(player, z >= roofFrom && z <= roofTo ? WorkKind.Dugout : WorkKind.Trench, new(60.5f, z + 0.5f));
    }

    private static bool IsUnderRoof(Simulation simulation, Soldier man) => simulation.World.Works.IsDugout(man.Position);

    [Fact]
    public void Engineers_build_a_dugout_and_riflemen_do_not()
    {
        var simulation = new Simulation(new GameMap(120, 60), 2);
        var engineers = simulation.AddSquad(0, SquadType.Engineer, new(40, 30), 0);
        var rifles = simulation.AddSquad(0, SquadType.Rifle, new(40, 45), 0);
        simulation.Submit(0, new FortifyCommand([rifles.Id], WorkKind.Dugout, new(60, 45), new(60, 45)));
        simulation.Submit(0, new FortifyCommand([engineers.Id], WorkKind.Dugout, new(60, 30), new(60, 30)));
        Run(simulation, 200);
        var works = simulation.TakeSnapshot(0).Works;
        Assert.Equal(Balance.Default.Works.Engineering[WorkKind.Dugout].Line + 1, works.Count(work => work is { Kind: WorkKind.Dugout, Progress: >= 1 }));
        Assert.All(works, work => Assert.True(Vector2.Distance(new(work.X, work.Z), new(60, 30)) < 6, $"{work.X}, {work.Z}"));
        Assert.All(works.Where(work => work.Kind == WorkKind.Dugout),
            work => Assert.True(simulation.Map.DugAt(work.X, work.Z) >= Balance.Default.Works.TrenchDepth - 0.01f));
    }

    [Fact]
    public void A_roof_goes_over_a_trench_that_is_there()
    {
        var simulation = new Simulation(new GameMap(120, 60), 2);
        Dig(simulation, 0, 26, 34);
        var engineers = simulation.AddSquad(0, SquadType.Engineer, new(50, 30), 0);
        simulation.Submit(0, new FortifyCommand([engineers.Id], WorkKind.Dugout, new(60.5f, 28.5f), new(60.5f, 32.5f)));
        Run(simulation, 200);
        var works = simulation.TakeSnapshot(0).Works;
        Assert.Equal(5, works.Count(work => work is { Kind: WorkKind.Dugout, Progress: >= 1 }));
        Assert.Equal(4, works.Count(work => work.Kind == WorkKind.Trench));
    }

    [Fact]
    public void Under_the_roof_bombs_beside_the_trench_do_no_harm()
    {
        int Hit(bool hasRoof, Explosive explosive)
        {
            var hit = 0;
            for (var seed = 1u; seed <= 40; seed++)
            {
                var simulation = new Simulation(new GameMap(120, 60), seed);
                Dig(simulation, 1, 26, 34, 28, hasRoof ? 32 : 0);
                var squad = simulation.AddSquad(1, SquadType.Rifle, new(60.5f, 30.5f), MathF.PI);
                for (var i = 0; i < squad.Members.Count; i++) squad.Members[i].Position = new(60.5f, 28.5f + i % 5);
                simulation.World.Grenades.Burst(new(62.5f, 30.5f), explosive, 0);
                hit += squad.Members.Count(man => man.Condition.Wound != Wound.None);
            }
            return hit;
        }

        Assert.True(Hit(false, Explosive.MortarBomb) > 20, $"open trench {Hit(false, Explosive.MortarBomb)}");
        Assert.Equal(0, Hit(true, Explosive.MortarBomb));
        Assert.Equal(0, Hit(true, Explosive.Shell));
        Assert.Equal(0, Hit(true, Explosive.DroneCharge));
    }

    [Fact]
    public void A_shell_on_the_roof_breaks_it_and_a_mortar_bomb_does_not()
    {
        var simulation = new Simulation(new GameMap(120, 60), 3);
        Dig(simulation, 1, 26, 34, 28, 32);
        simulation.World.Grenades.Burst(new(60.5f, 30.5f), Explosive.MortarBomb, 0);
        Assert.Equal(5, simulation.World.Works.Count(WorkKind.Dugout, new(60.5f, 30.5f), 6));

        var squad = simulation.AddSquad(1, SquadType.Rifle, new(60.5f, 30.5f), MathF.PI);
        for (var i = 0; i < squad.Members.Count; i++) squad.Members[i].Position = new(60.5f, 28.5f + i % 5);
        simulation.World.Grenades.Burst(new(60.5f, 30.5f), Explosive.Shell, 0);
        Assert.InRange(simulation.World.Works.Count(WorkKind.Dugout, new(60.5f, 30.5f), 6), 1, 3);
        Assert.False(simulation.World.Works.IsDugout(new Vector2(60.5f, 30.5f)));
        Assert.True(simulation.Map.DugAt(60, 30) > 0);
        Assert.Contains(squad.Members, man => man.Condition.Wound != Wound.None);
    }

    [Fact]
    public void A_hand_grenade_in_the_trench_reaches_under_the_roof()
    {
        var hit = 0;
        for (var seed = 1u; seed <= 30; seed++)
        {
            var simulation = new Simulation(new GameMap(120, 60), seed);
            Dig(simulation, 1, 26, 34, 28, 32);
            var squad = simulation.AddSquad(1, SquadType.Rifle, new(60.5f, 30.5f), MathF.PI);
            for (var i = 0; i < squad.Members.Count; i++) squad.Members[i].Position = new(60.5f, 28.5f + i % 5);
            simulation.World.Grenades.Burst(new(60.5f, 27.5f), Explosive.HandGrenade, 0);
            hit += squad.Members.Count(man => man.Condition.Wound != Wound.None);
        }
        Assert.True(hit > 15, $"{hit}");
    }

    [Fact]
    public void Nobody_sees_or_hits_a_man_under_the_roof_from_afar_and_no_drone_does()
    {
        Simulation Watch(bool hasRoof, out Squad watchers, out Squad hidden)
        {
            var simulation = new Simulation(new GameMap(160, 60), 4);
            Dig(simulation, 1, 26, 34, 28, hasRoof ? 32 : 0);
            hidden = simulation.AddSquad(1, SquadType.Rifle, new(60.5f, 30.5f), -MathF.PI / 2);
            for (var i = 0; i < hidden.Members.Count; i++) hidden.Members[i].Position = hidden.Members[i].Destination = new(60.5f, 28.5f + i % 5);
            watchers = simulation.AddSquad(0, SquadType.Rifle, new(20, 30), MathF.PI / 2);
            Run(simulation, 40);
            return simulation;
        }

        Watch(false, out var open, out var inTrench);
        Assert.Contains(open.Members, man => man.Knowledge.Contacts.Count > 0);
        var roofed = Watch(true, out var blind, out var underRoof);
        Assert.All(underRoof.Members, man => Assert.True(IsUnderRoof(roofed, man), $"{man.Position}"));
        Assert.All(blind.Members, man => Assert.Empty(man.Knowledge.Contacts));
        Assert.All(underRoof.Members, man => Assert.Empty(man.Knowledge.Contacts));
        Assert.All(underRoof.Members, man => Assert.Equal(Wound.None, man.Condition.Wound));
        Assert.Equal(0, roofed.World.Drones.Openness(new(60.5f, 30.5f)));
        Assert.True(roofed.World.Drones.Openness(new(60.5f, 26.5f)) > 0.5f);
    }

    [Fact]
    public void Shelled_at_its_place_a_squad_goes_under_the_roof_and_comes_back_when_it_is_quiet()
    {
        var simulation = new Simulation(new GameMap(160, 60), 5);
        Dig(simulation, 0, 22, 38, 26, 34);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(50, 30), MathF.PI / 2);
        var places = squad.Members.ToDictionary(man => man.Id, man => man.Position);
        Run(simulation, 3);
        simulation.World.Grenades.Burst(new(84, 30), Explosive.MortarBomb, 1);
        Run(simulation, 12);
        Assert.Equal(Drill.Shelter, squad.Tactics.Drill);
        // One man keeps watch from the open trench beside the roof, everybody else is under it.
        var up = squad.Fit.Where(man => !IsUnderRoof(simulation, man)).ToList();
        Assert.True(up.Count == 1, string.Join(", ", up.Select(man => $"{man.Position} {man.Destination} {man.Action}")));
        Assert.True(simulation.Map.DugAt((int)up[0].Position.X, (int)up[0].Position.Y) > 0, $"{up[0].Position}");
        Assert.NotEqual(squad.Leader, up[0]);

        // Every further shell keeps them down.
        simulation.World.Grenades.Burst(new(88, 34), Explosive.MortarBomb, 1);
        Run(simulation, 15);
        Assert.Equal(Drill.Shelter, squad.Tactics.Drill);
        Run(simulation, 30);
        Assert.NotEqual(Drill.Shelter, squad.Tactics.Drill);
        Assert.All(squad.Fit, man => Assert.True(Vector2.Distance(man.Position, places[man.Id]) < 8, $"{man.Position} statt {places[man.Id]}"));
        Assert.All(squad.Fit, man => Assert.False(IsUnderRoof(simulation, man)));
    }

    [Fact]
    public void A_squad_holding_a_trench_goes_under_the_roof_beside_it_and_back_into_the_trench()
    {
        var simulation = new Simulation(new GameMap(160, 60), 11);
        Dig(simulation, 0, 8, 34, 26, 34);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(50, 16), MathF.PI / 2);
        simulation.Submit(0, new MoveCommand([squad.Id], new Order(new(60.5f, 16.5f), MathF.PI / 2)));
        Run(simulation, 30);
        var places = squad.Members.ToDictionary(man => man.Id, man => man.Position);
        Assert.All(squad.Members, man => Assert.True(simulation.Map.DugAt((int)man.Position.X, (int)man.Position.Y) > 0, $"{man.Position}"));

        simulation.World.Grenades.Burst(new(90, 16), Explosive.MortarBomb, 1);
        Run(simulation, 15);
        Assert.Equal(Drill.Shelter, squad.Tactics.Drill);
        Assert.Equal(squad.Members.Count - 1, squad.Members.Count(man => IsUnderRoof(simulation, man)));
        Run(simulation, 40);
        Assert.NotEqual(Drill.Shelter, squad.Tactics.Drill);
        // Back in the trench, at the same places, though not every man at his old one.
        Assert.All(squad.Members, man => Assert.False(IsUnderRoof(simulation, man)));
        Assert.All(places.Values, place => Assert.Contains(squad.Members, man => Vector2.Distance(man.Position, place) < 1));
    }

    [Fact]
    public void An_enemy_close_by_brings_the_squad_out_at_once()
    {
        var simulation = new Simulation(new GameMap(160, 60), 6);
        Dig(simulation, 0, 22, 38, 26, 34);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(50, 30), MathF.PI / 2);
        Run(simulation, 3);
        simulation.World.Grenades.Burst(new(84, 30), Explosive.MortarBomb, 1);
        Run(simulation, 10);
        Assert.Equal(Drill.Shelter, squad.Tactics.Drill);
        var enemy = simulation.AddSquad(1, SquadType.Rifle, new(100, 30), -MathF.PI / 2).Leader!;
        squad.Leader!.Knowledge.Learn(enemy.Id, ContactKind.Infantry, enemy.Position, 0, simulation.World.Tick);
        Run(simulation, 2);
        Assert.NotEqual(Drill.Shelter, squad.Tactics.Drill);
    }

    [Fact]
    public void A_squad_on_its_way_and_one_without_a_dugout_carry_on()
    {
        var simulation = new Simulation(new GameMap(200, 60), 7);
        Dig(simulation, 0, 22, 38, 26, 34);
        var marching = simulation.AddSquad(0, SquadType.Rifle, new(50, 30), MathF.PI / 2);
        var far = simulation.AddSquad(0, SquadType.Rifle, new(140, 30), MathF.PI / 2);
        simulation.Submit(0, new MoveCommand([marching.Id], new Order(new(20, 30))));
        Run(simulation, 3);
        simulation.World.Grenades.Burst(new(70, 30), Explosive.Shell, 1);
        simulation.World.Grenades.Burst(new(160, 30), Explosive.Shell, 1);
        Run(simulation, 5);
        Assert.NotEqual(Drill.Shelter, marching.Tactics.Drill);
        Assert.NotEqual(Drill.Shelter, far.Tactics.Drill);
    }

    [Fact]
    public void Sent_into_a_trench_the_squad_spreads_along_it()
    {
        var simulation = new Simulation(new GameMap(160, 60), 8);
        Dig(simulation, 0, 20, 40);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(40, 30), MathF.PI / 2);
        simulation.Submit(0, new MoveCommand([squad.Id], new Order(new(60.5f, 30.5f)) { Facing = MathF.PI / 2 }));
        Run(simulation, 40);
        Assert.All(squad.Members, man => Assert.True(simulation.Map.DugAt((int)man.Position.X, (int)man.Position.Y) > 0, $"{man.Position}"));
        var rows = squad.Members.Select(man => man.Position.Y).Order().ToList();
        Assert.True(rows[^1] - rows[0] >= 10, $"{rows[0]} bis {rows[^1]}");
        for (var i = 1; i < rows.Count; i++) Assert.True(rows[i] - rows[i - 1] >= 0.9f);
    }

    [Fact]
    public void Sent_to_the_dugout_the_squad_goes_under_the_roof()
    {
        var simulation = new Simulation(new GameMap(160, 60), 9);
        Dig(simulation, 0, 20, 40, 26, 34);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(40, 30), MathF.PI / 2);
        simulation.Submit(0, new MoveCommand([squad.Id], new Order(new(60.5f, 30.5f))));
        Run(simulation, 40);
        Assert.All(squad.Members, man => Assert.True(IsUnderRoof(simulation, man), $"{man.Position}"));
    }
}
