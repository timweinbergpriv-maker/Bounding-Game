using System.Numerics;
using Bounding.Sim;

namespace Bounding.Tests;

/// <summary>Small battles whose usual outcome tells whether the numbers still fit together.</summary>
public class BattleTests
{
    private const int Runs = 200;

    private static void Run(Simulation simulation, float seconds, Action? afterEachStep = null)
    {
        for (var i = 0; i < seconds * Simulation.TicksPerSecond; i++)
        {
            simulation.Step();
            afterEachStep?.Invoke();
        }
    }

    private static int FightingMen(Squad squad) => squad.Fit.Count(m => m.Condition.Spirit != Spirit.Broken);

    [Fact]
    public void A_rifle_squad_loses_a_frontal_attack_on_a_machine_gun()
    {
        var losses = 0;
        Parallel.For(1, Runs + 1, seed =>
        {
            var map = new GameMap(160, 60);
            map.Fill(115, 22, 1, 16, Terrain.LowWall);
            var simulation = new Simulation(map, (uint)seed);
            var attackers = simulation.AddSquad(0, SquadType.Rifle, new(20, 30), 0);
            var defenders = simulation.AddSquad(1, SquadType.MachineGun, new(118, 30), MathF.PI);
            // Ordered to keep to the direct way: left to itself the squad would not walk into the gun.
            simulation.Submit(0, new MoveCommand([attackers.Id],
                new Order(new(120, 30), 0, Formation.Line, Approach.Careful, Freedom.Tight)));
            Run(simulation, 180);
            if (FightingMen(defenders) > 0) Interlocked.Increment(ref losses);
        });
        Assert.True(losses >= 0.8 * Runs, $"The attackers lost {losses} of {Runs} battles.");
    }

    [Fact]
    public void Nobody_shoots_at_an_enemy_who_walks_unseen_behind_a_hedge()
    {
        Parallel.For(1, Runs + 1, seed =>
        {
            var map = new GameMap(100, 80);
            map.Fill(0, 40, 100, 1, Terrain.Hedge);
            var simulation = new Simulation(map, (uint)seed);
            simulation.AddSquad(0, SquadType.Rifle, new(50, 12), MathF.PI / 2);
            var walkers = simulation.AddSquad(1, SquadType.Rifle, new(20, 58), 0);
            simulation.Submit(1, new MoveCommand([walkers.Id], new Order(new(80, 46), 0, Formation.Column)));
            Run(simulation, 45, () => Assert.DoesNotContain(simulation.Events, e => e is ShotEvent));
            Assert.All(walkers.Members, m => Assert.True(m.Position.X > 60));
        });
    }

    [Fact]
    public void A_squad_without_contact_stays_in_its_places()
    {
        Parallel.For(1, Runs + 1, seed =>
        {
            var simulation = new Simulation(VillageMatch.CreateMap(), (uint)seed);
            var squad = simulation.AddSquad(0, SquadType.Rifle, new(78, 100), 0);
            var places = squad.Members.Select(m => m.Destination).ToList();
            Run(simulation, 60);
            Assert.Equal(places, squad.Members.Select(m => m.Destination));
        });
    }

    [Theory]
    [InlineData(Stance.Standing, Activity.Walking, Terrain.Grass, 0.8f, 1.2f)]
    [InlineData(Stance.Standing, Activity.Running, Terrain.Grass, 0.4f, 0.6f)]
    [InlineData(Stance.Prone, Activity.Idle, Terrain.Grass, 7, 10)]
    [InlineData(Stance.Prone, Activity.Idle, Terrain.Hedge, float.PositiveInfinity, float.PositiveInfinity)]
    public void Noticing_a_man_at_100_metres_takes_its_time(
        Stance stance, Activity activity, Terrain cover, float shortest, float longest)
    {
        var map = new GameMap(120, 20);
        map.Fill(108, 0, 1, 20, cover);
        var simulation = new Simulation(map, 1);
        var observer = simulation.AddSquad(0, SquadType.Rifle, new(10, 10), 0).Leader!;
        var target = simulation.AddSquad(1, SquadType.Rifle, new(110, 10), MathF.PI).Leader!;
        (target.Stance, target.Activity) = (stance, activity);

        var seconds = 1 / new Perception(new World(map)).NoticeRate(observer, target, 100);

        Assert.InRange(seconds, shortest, longest);
    }

    [Theory]
    [InlineData(WeaponType.Rifle, 1, false, null)]
    [InlineData(WeaponType.Rifle, 4, false, 10f)]
    [InlineData(WeaponType.Rifle, 4, true, 20f)]
    [InlineData(WeaponType.Rifle, 8, false, 5f)]
    [InlineData(WeaponType.MachineGun, 1, false, 1f)]
    public void Only_enough_fire_keeps_a_man_down(WeaponType type, int shooters, bool isCovered, float? latest)
    {
        var weapon = Balance.Default.Weapons[type];
        var condition = new Condition(new RandomStream(5, 0));
        // Every round passes within a metre.
        var perRound = weapon.Suppression / (1 + MathF.Pow(1 / weapon.HalfDistance, Balance.Default.Suppression.Exponent))
            * (isCovered ? Balance.Default.Suppression.BehindCover : 1);
        float? pinnedAfter = null;
        for (var tick = 0; tick < 30 * Simulation.TicksPerSecond && pinnedAfter is null; tick++)
        {
            for (var shooter = 0; shooter < shooters; shooter++)
            {
                var pause = World.Ticks(weapon.SecondsBetweenBursts);
                var inBurst = (tick + shooter * pause / shooters) % pause;
                if (inBurst % World.Ticks(weapon.SecondsPerRound) != 0) continue;
                if (inBurst / World.Ticks(weapon.SecondsPerRound) >= weapon.RoundsPerBurst) continue;
                condition.Suppress(perRound, false);
            }
            if (condition.Pressure >= Pressure.Pinned) pinnedAfter = tick * Simulation.TickSeconds;
            condition.Pass(Simulation.TickSeconds, 0, false, false, false);
        }

        if (latest is null) Assert.Null(pinnedAfter);
        else Assert.True(pinnedAfter <= latest, $"Pinned after {pinnedAfter} s");
    }

    [Fact]
    public void A_player_learns_nothing_about_enemies_his_men_do_not_see()
    {
        var map = new GameMap(100, 80);
        map.Fill(0, 40, 100, 1, Terrain.Hedge);
        var simulation = new Simulation(map, 1);
        simulation.AddSquad(0, SquadType.Rifle, new(50, 12), MathF.PI / 2);
        simulation.AddSquad(1, SquadType.Rifle, new(50, 60), -MathF.PI / 2);
        Run(simulation, 10);

        var snapshot = simulation.TakeSnapshot(0);

        Assert.All(snapshot.Soldiers, s => Assert.Equal(0, s.Player));
        Assert.Empty(snapshot.Suspicions);
        Assert.All(snapshot.Soldiers, s => Assert.NotNull(s.Details));
    }

    [Fact]
    public void A_wounded_man_stops_the_bleeding_himself()
    {
        var simulation = new Simulation(new GameMap(40, 40), 1);
        var man = simulation.AddSquad(0, SquadType.Rifle, new(20, 20), 0).Members[3];
        var random = new RandomStream(1, 0);
        while (man.Condition.Wound != Wound.Severe && man.Condition.IsConscious) man.Condition.Hit(BodyPart.Limbs, random);
        Assert.True(man.Condition.IsBleeding);

        Run(simulation, Balance.Default.Wounds.SelfAidSeconds + 2);

        Assert.False(man.Condition.IsBleeding);
        Assert.Equal(Wound.Severe, man.Condition.Wound);
    }

    [Fact]
    public void Under_fire_men_take_the_cover_that_is_near()
    {
        var map = new GameMap(120, 60);
        map.Fill(26, 20, 1, 20, Terrain.LowWall);
        var simulation = new Simulation(map, 3);
        var squad = simulation.AddSquad(0, SquadType.Rifle, new(20, 30), 0);
        simulation.AddSquad(1, SquadType.Rifle, new(100, 30), MathF.PI);
        // Looked at before the fight is decided: whoever breaks later runs from the wall again.
        Run(simulation, 10);

        var fit = squad.Fit.Where(m => m.Condition.Wound != Wound.Severe).ToList();
        Assert.True(fit.Count(m => m.Position.X is > 23 and < 26) * 2 > fit.Count,
            string.Join(' ', fit.Select(m => m.Position)));
    }
}
